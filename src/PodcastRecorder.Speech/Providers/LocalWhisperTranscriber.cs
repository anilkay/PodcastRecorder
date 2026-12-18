using System.Collections.Concurrent;
using PodcastRecorder.Speech.Audio;
using Whisper.net;
using Whisper.net.Ggml;

namespace PodcastRecorder.Speech.Providers;

/// <summary>
/// OpenAI Whisper running on this computer through whisper.cpp: free and offline, but slower
/// than the online services on a CPU. The model is downloaded once from Hugging Face.
/// </summary>
public sealed class LocalWhisperTranscriber(string modelFolder, string modelSize) : ISpeechToText, IDisposable
{
    public static IReadOnlyList<WhisperModelOption> Models { get; } =
    [
        new("tiny", "Whisper_Tiny", GgmlType.Tiny, 75),
        new("base", "Whisper_Base", GgmlType.Base, 142),
        new("small", "Whisper_Small", GgmlType.Small, 466),
        new("medium", "Whisper_Medium", GgmlType.Medium, 1530),
        new("large-v3-turbo", "Whisper_LargeV3Turbo", GgmlType.LargeV3Turbo, 1620),
    ];

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> ModelDownloads =
        new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    private WhisperFactory? _factory;
    private WhisperProcessor? _processor;
    private WhisperProcessor? _wordProcessor;

    private WhisperModelOption Model =>
        Models.FirstOrDefault(m => m.Id == modelSize) ?? throw new SpeechException($"Bilinmeyen Whisper modeli: {modelSize}");

    public string ModelPath => Path.Combine(modelFolder, $"ggml-{Model.Id}.bin");

    public async Task PrepareAsync(IProgress<TranscriptionProgress>? progress, CancellationToken cancellationToken)
    {
        await EnsureModelAsync(
            ModelPath,
            Model,
            ct => WhisperGgmlDownloader.Default.GetGgmlModelAsync(Model.Type, cancellationToken: ct),
            progress,
            cancellationToken).ConfigureAwait(false);

        progress?.Report(new TranscriptionProgress(Texts.Get("Stage_LoadingModel"), 0));
        _factory ??= WhisperFactory.FromPath(ModelPath);
    }

    public async Task<IReadOnlyList<TranscriptSegment>> TranscribeChunkAsync(AudioChunk chunk, string? language, CancellationToken cancellationToken)
    {
        if (_factory is null)
        {
            throw new InvalidOperationException("PrepareAsync must run first.");
        }

        _processor ??= string.IsNullOrWhiteSpace(language)
            ? _factory.CreateBuilder().WithLanguageDetection().Build()
            : _factory.CreateBuilder().WithLanguage(language).Build();

        var segments = new List<TranscriptSegment>();
        using var wav = new MemoryStream(chunk.Wav, writable: false);
        await foreach (var segment in _processor.ProcessAsync(wav, cancellationToken))
        {
            segments.Add(new TranscriptSegment(segment.Start, segment.End, segment.Text));
        }

        return segments;
    }

    /// <summary>
    /// Transcribes one piece word by word, each word timed from the start of the chunk. Uses
    /// whisper.cpp's token timestamps with one word per segment; they are approximate (tens of
    /// milliseconds), good enough to find a filler sound but not to cut at the exact sample.
    /// </summary>
    /// <param name="prompt">
    /// Text the model takes as what came before. Whisper leaves out "eee" and "ııı" unless the
    /// prompt shows them, so a prompt full of fillers makes it write them down.
    /// </param>
    public async Task<IReadOnlyList<TimedWord>> TranscribeWordsAsync(AudioChunk chunk, string? language, string? prompt, CancellationToken cancellationToken)
    {
        if (_factory is null)
        {
            throw new InvalidOperationException("PrepareAsync must run first.");
        }

        if (_wordProcessor is null)
        {
            var builder = _factory.CreateBuilder()
                .WithTokenTimestamps()
                .SplitOnWord()
                .WithMaxSegmentLength(1)
                .WithCarryInitialPrompt(true);
            builder = string.IsNullOrWhiteSpace(language) ? builder.WithLanguageDetection() : builder.WithLanguage(language);
            if (!string.IsNullOrWhiteSpace(prompt)) builder = builder.WithPrompt(prompt);
            _wordProcessor = builder.Build();
        }

        var words = new List<TimedWord>();
        using var wav = new MemoryStream(chunk.Wav, writable: false);
        await foreach (var segment in _wordProcessor.ProcessAsync(wav, cancellationToken))
        {
            var text = segment.Text.Trim();
            if (text.Length == 0) continue;
            // The segment's own probability is not filled in this mode; average its text tokens'.
            var tokens = segment.Tokens.Where(t => t.Text is { Length: > 0 } token && !token.StartsWith("[_", StringComparison.Ordinal)).ToList();
            words.Add(new TimedWord(segment.Start, segment.End, text, tokens.Count > 0 ? tokens.Average(t => t.Probability) : segment.Probability));
        }

        return words;
    }

    internal static async Task EnsureModelAsync(
        string modelPath,
        WhisperModelOption model,
        Func<CancellationToken, Task<Stream>> openDownload,
        IProgress<TranscriptionProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (File.Exists(modelPath)) return;

        var gate = ModelDownloads.GetOrAdd(Path.GetFullPath(modelPath), _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var temp = $"{modelPath}.{Guid.NewGuid():N}.part";
        try
        {
            if (File.Exists(modelPath)) return;

            var folder = Path.GetDirectoryName(modelPath);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

            await using (var source = await openDownload(cancellationToken).ConfigureAwait(false))
            await using (var file = File.Create(temp))
            {
                var buffer = new byte[1 << 20];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    total += read;
                    progress?.Report(new TranscriptionProgress(
                        Texts.Format("Stage_DownloadingModel", total / 1_000_000, model.ApproximateMegabytes),
                        Math.Min(total / (model.ApproximateMegabytes * 1_000_000.0), 1)));
                }
            }

            try
            {
                File.Move(temp, modelPath, overwrite: false);
            }
            catch (IOException) when (File.Exists(modelPath))
            {
                // Another process downloaded the model first; use that file.
            }
        }
        catch (HttpRequestException ex)
        {
            throw new SpeechException(Texts.Format("Whisper_DownloadFailed", ex.Message), ex);
        }
        finally
        {
            try
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The temporary download is best effort to remove.
            }

            gate.Release();
        }
    }

    public void Dispose()
    {
        _processor?.Dispose();
        _wordProcessor?.Dispose();
        _factory?.Dispose();
    }
}

/// <summary>A Whisper model size; <see cref="DisplayName"/> is in the UI language.</summary>
public sealed record WhisperModelOption(string Id, string DisplayNameKey, GgmlType Type, int ApproximateMegabytes)
{
    public string DisplayName => Texts.Get(DisplayNameKey);
}
