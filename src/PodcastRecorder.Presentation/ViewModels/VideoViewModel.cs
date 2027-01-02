using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.App.Services;
using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Speech;
using PodcastRecorder.Video;

namespace PodcastRecorder.App.ViewModels;

/// <summary>The transcription choices of the AI tab, read when a video starts.</summary>
public sealed record VideoViewModelSources(Func<string> TranscriptionProvider, Func<string> Language, Func<SpeechCredentials> Credentials);

/// <summary>
/// "Kayıttan video": listens to a recording, works out what it talks about and draws it as a video
/// with shapes, charts and captions, next to the recording.
/// </summary>
public sealed partial class VideoViewModel : ObservableObject, IDisposable
{
    private readonly VideoViewModelSources _sources;
    private readonly IFileDialogs _dialogs;
    private readonly IShellService _shell;
    private CancellationTokenSource? _work;
    private Task _export = Task.CompletedTask;

    public VideoViewModel(VideoSettings settings, VideoViewModelSources sources, IFileDialogs dialogs, IShellService shell)
    {
        _sources = sources;
        _dialogs = dialogs;
        _shell = shell;
        OpenAiModel = settings.OpenAiModel;
        AzureOpenAiDeployment = settings.AzureOpenAiDeployment;
        Planner = VideoPlannerOption.All.Any(p => p.Id == settings.Planner) ? settings.Planner : VideoPlannerOption.Local;
        Shape = VideoShapeOption.All.Any(s => s.Id == settings.Shape) ? settings.Shape : VideoShapeOption.All[0].Id;
        Captions = settings.Captions;
    }

    public static IReadOnlyList<VideoPlannerOption> Planners => VideoPlannerOption.All;

    public static IReadOnlyList<VideoShapeOption> Shapes => VideoShapeOption.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceName))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial string? SourcePath { get; set; }

    public string SourceName => SourcePath is null ? Loc.T("Edit_NoRecording") : Path.GetFileName(SourcePath);

    /// <summary>Shown on the opening and above every scene.</summary>
    [ObservableProperty]
    public partial string Title { get; set; } = "";

    /// <summary>A <see cref="VideoPlannerOption"/> id.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnline), nameof(Model))]
    public partial string Planner { get; set; }

    partial void OnPlannerChanged(string oldValue, string newValue)
    {
        // A combo box clears its selection while the window is rebuilt (a language switch).
        if ((object?)newValue is null) Planner = oldValue ?? VideoPlannerOption.Local;
    }

    /// <summary>The transcript goes to a service, which needs a model to be named.</summary>
    public bool IsOnline => Planner != VideoPlannerOption.Local;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Model))]
    public partial string OpenAiModel { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Model))]
    public partial string AzureOpenAiDeployment { get; set; }

    /// <summary>The model (or Azure deployment) of the service picked.</summary>
    public string Model
    {
        get => Planner == SpeechProviders.AzureOpenAi ? AzureOpenAiDeployment : OpenAiModel;
        set
        {
            if (Planner == SpeechProviders.AzureOpenAi) AzureOpenAiDeployment = value;
            else OpenAiModel = value;
        }
    }

    /// <summary>A <see cref="VideoShapeOption"/> id.</summary>
    [ObservableProperty]
    public partial string Shape { get; set; }

    partial void OnShapeChanged(string oldValue, string newValue)
    {
        if ((object?)newValue is null) Shape = oldValue ?? VideoShapeOption.All[0].Id;
    }

    [ObservableProperty]
    public partial bool Captions { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand), nameof(CancelCommand), nameof(ChooseFileCommand))]
    public partial bool IsBusy { get; set; }

    public bool IsIdle => !IsBusy;

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial string? Status { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(RevealCommand))]
    public partial string? LastVideoPath { get; set; }

    partial void OnSourcePathChanged(string? value) =>
        Title = value is null || !File.Exists(value) ? "" : VideoSource.Describe(value).Title;

    /// <summary>The newest recording is the likely one; a file picked by hand is replaced only by a new recording.</summary>
    public void UseRecording(string? path)
    {
        if (path is not null && File.Exists(path) && !IsBusy) SourcePath = path;
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ChooseFile()
    {
        if (_dialogs.PickAudioFiles(multiple: false) is [var path]) SourcePath = path;
    }

    private bool CanCreate() => SourcePath is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task Create()
    {
        if (SourcePath is not { } path) return;
        if (!File.Exists(path))
        {
            Status = Loc.F("Edit_FileMissing", path);
            return;
        }

        IsBusy = true;
        Progress = 0;
        Status = Loc.T("Video_Starting");
        _work = new CancellationTokenSource();
        var token = _work.Token;
        try
        {
            // Without ffmpeg nothing can be written: say so before listening for minutes.
            await Task.Run(VideoExporter.FindEncoder, token);
            var (length, cover) = await Task.Run(() => (VideoSource.Length(path), VideoSource.Describe(path).Cover), token);
            var title = string.IsNullOrWhiteSpace(Title) ? Path.GetFileNameWithoutExtension(path) : Title.Trim();
            var transcript = await TranscribeAsync(path, token);
            var sentences = Sentences.Split(transcript);
            var planned = await PlanAsync(sentences, title, length, token);
            var scenes = planned.Scenes;

            var shape = VideoShapeOption.All.First(s => s.Id == Shape);
            var output = EditExporter.EditedPath(path, ".mp4", VideoExporter.Suffix);
            var plan = new VideoPlan(title, length, scenes, Captions ? Sentences.Captions(transcript) : [], cover);
            var export = VideoExporter.ExportAsync(plan, path, output, shape.Width, shape.Height, Report("Video_Drawing"), token);
            _export = export;
            await export;

            LastVideoPath = output;
            var done = Loc.F("Video_Done", output, scenes.Count);
            if (sentences.Count == 0) done += " " + Loc.T("Video_NoSpeech");
            if (planned.Problem is { } problem) done += " " + Loc.F(planned.IsPartial ? "Video_PlannedPartly" : "Video_PlannedHere", problem);
            Finish(done);
        }
        catch (Exception ex)
        {
            Finish(FailureText(ex, token.IsCancellationRequested));
        }
        finally
        {
            _work?.Dispose();
            _work = null;
        }
    }

    /// <summary>A service that takes too long throws the same exception as the cancel button, but the user did not press it.</summary>
    internal static string FailureText(Exception ex, bool canceled) => ex switch
    {
        OperationCanceledException when canceled => Loc.T("Video_Canceled"),
        OperationCanceledException => Loc.F("Video_Failed", Loc.T("Video_Timeout")),
        _ => Loc.F("Video_Failed", ex.Message),
    };

    private void Finish(string status)
    {
        IsBusy = false;
        Progress = 0;
        Status = status;
    }

    /// <summary>Progress&lt;T&gt; posts its reports, so one can still arrive after the work is over.</summary>
    private Progress<double> Report(string key) => new(p =>
    {
        if (!IsBusy) return;
        Progress = p;
        Status = Loc.F(key, p * 100);
    });

    private async Task<Transcript> TranscribeAsync(string path, CancellationToken token)
    {
        if (await Task.Run(() => VideoSource.SavedTranscript(path), token) is { } saved) return saved;

        var language = _sources.Language();
        var progress = new Progress<TranscriptionProgress>(p =>
        {
            if (!IsBusy) return;
            Progress = p.Fraction;
            Status = Loc.F("Ai_Progress", p.Stage, p.Fraction * 100);
        });
        var service = SpeechProviders.CreateTranscriber(_sources.TranscriptionProvider(), _sources.Credentials());
        try
        {
            var transcript = await Task.Run(() => Transcriber.TranscribeFileAsync(
                service, path, string.IsNullOrWhiteSpace(language) ? null : language.Trim(), progress, token), token);
            await VideoSource.KeepAsync(transcript, path, token);
            return transcript;
        }
        finally
        {
            (service as IDisposable)?.Dispose();
        }
    }

    /// <summary>A service that fails (no key, no internet) does not cost the video: the scenes are then planned here.</summary>
    private async Task<ScenePlan> PlanAsync(
        IReadOnlyList<Sentence> sentences, string title, TimeSpan length, CancellationToken token)
    {
        string? problem = null;
        if (IsOnline && sentences.Count > 0)
        {
            try
            {
                var planner = SpeechProviders.CreateScenePlanner(Planner, Model, _sources.Credentials());
                return await planner.PlanAsync(sentences, title, length, Report("Video_Planning"), token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                problem = ex.Message;
            }
        }

        return new ScenePlan(await Task.Run(() => ScenePlanner.Plan(sentences, title, length), token), problem);
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel() => _work?.Cancel();

    private bool HasVideo() => LastVideoPath is not null;

    [RelayCommand(CanExecute = nameof(HasVideo))]
    private void Open()
    {
        if (LastVideoPath is { } path && File.Exists(path)) _shell.OpenFile(path);
    }

    [RelayCommand(CanExecute = nameof(HasVideo))]
    private void Reveal()
    {
        if (LastVideoPath is { } path) _shell.RevealInFolder(Path.GetDirectoryName(path) ?? "", path);
    }

    public void SaveTo(VideoSettings settings)
    {
        settings.Planner = Planner;
        settings.OpenAiModel = OpenAiModel;
        settings.AzureOpenAiDeployment = AzureOpenAiDeployment;
        settings.Shape = Shape;
        settings.Captions = Captions;
    }

    public void Dispose()
    {
        _work?.Cancel();
        try
        {
            // Closing the app: let the export stop ffmpeg and delete its unfinished file.
            _export.Wait(TimeSpan.FromSeconds(3), CancellationToken.None);
        }
        catch (AggregateException)
        {
            // Cancelled, as asked.
        }
    }
}
