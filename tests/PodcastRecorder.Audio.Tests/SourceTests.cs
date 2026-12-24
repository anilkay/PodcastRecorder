using NAudio.Wave;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.Audio.Tests;

public class SourceTests
{
    private static WaveStream OpenWav(string path) => new WaveFileReader(path);

    [Fact]
    public void Mono_44k_is_converted_to_stereo_48k()
    {
        var mono = WaveFormat.CreateIeeeFloatWaveFormat(44100, 1);

        var converted = FormatConversion.ToMixFormat(new ConstantSource(0.5f, mono));

        Assert.True(AudioFormat.IsMixFormat(converted.WaveFormat));
    }

    [Fact]
    public void Deck_plays_a_file_to_the_end_and_reports_it()
    {
        using var wav = TempWav.Create(TimeSpan.FromMilliseconds(100));
        using var deck = new PlaybackDeck(OpenWav);
        string? ended = null;
        deck.PlaybackEnded += (_, path) => ended = path;
        deck.Play(wav.Path);

        var buffer = new float[9600];
        int read = deck.Read(buffer, 0, buffer.Length);
        Assert.Equal(buffer.Length, read);
        Assert.Equal(0.5f, buffer[100], 2);

        deck.Read(buffer, 0, buffer.Length);

        Assert.Equal(wav.Path, ended);
        Assert.False(deck.IsPlaying);
        Assert.Equal(buffer.Length, deck.Read(buffer, 0, buffer.Length));
        Assert.All(buffer, s => Assert.Equal(0f, s));
    }

    [Fact]
    public void Jingles_sound_together_and_stop_independently()
    {
        using var first = TempWav.Create(TimeSpan.FromSeconds(1), 0.25f);
        using var second = TempWav.Create(TimeSpan.FromSeconds(1), 0.25f);
        using var jingles = new JinglePlayer(OpenWav);
        jingles.Play("a", first.Path);
        jingles.Play("b", second.Path);
        var buffer = new float[960];

        jingles.Read(buffer, 0, buffer.Length);
        Assert.Equal(0.5f, buffer[500], 2);

        jingles.Stop("a");
        jingles.Read(buffer, 0, buffer.Length);
        Assert.Equal(0.25f, buffer[500], 2);
        Assert.False(jingles.IsPlaying("a"));
        Assert.True(jingles.IsPlaying("b"));

        // Release the file so the temporary WAV can be deleted (Windows keeps open files locked).
        jingles.StopAll();
    }

    [Fact]
    public void Jingle_end_is_reported_with_its_key()
    {
        using var wav = TempWav.Create(TimeSpan.FromMilliseconds(10));
        using var jingles = new JinglePlayer(OpenWav);
        string? ended = null;
        jingles.JingleEnded += (_, key) => ended = key;
        jingles.Play("pad-3", wav.Path);

        jingles.Read(new float[9600], 0, 9600);

        Assert.Equal("pad-3", ended);
        Assert.False(jingles.IsPlaying("pad-3"));
    }

    [Fact]
    public void A_voice_reads_exactly_the_file_whatever_the_read_ahead_does()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"podcastrecorder-{Guid.NewGuid():N}.wav");
        try
        {
            var format = WaveFormat.CreateIeeeFloatWaveFormat(AudioFormat.SampleRate, 2);
            var written = new float[AudioFormat.SampleRate * 2 * 3];
            for (int i = 0; i < written.Length; i++) written[i] = (float)Math.Sin(i * 0.001) * 0.5f;
            using (var writer = new WaveFileWriter(path, format)) writer.WriteSamples(written, 0, written.Length);

            using var voice = new AudioFileVoice(path, OpenWav(path));
            var heard = new List<float>();
            var buffer = new float[4096];
            int[] sizes = [2, 480, 4096, 960, 64];
            for (int n = 0; !voice.IsFinished; n++)
            {
                int read = voice.Read(buffer, 0, sizes[n % sizes.Length]);
                heard.AddRange(buffer.AsSpan(0, read));
                if (n % 7 == 0) Thread.Sleep(1);
            }

            Assert.Equal(written, heard);
            Assert.Equal(TimeSpan.FromSeconds(3), voice.Position);
            Assert.Equal(0, voice.Read(buffer, 0, buffer.Length));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_voice_position_is_what_was_played_not_what_was_read_ahead()
    {
        using var wav = TempWav.Create(TimeSpan.FromSeconds(2), sampleRate: AudioFormat.SampleRate);
        using var voice = new AudioFileVoice(wav.Path, OpenWav(wav.Path));
        Thread.Sleep(50);

        voice.Read(new float[AudioFormat.SampleRate], 0, AudioFormat.SampleRate);

        Assert.Equal(TimeSpan.FromSeconds(0.5), voice.Position);
    }

    [Fact]
    public void Closing_a_voice_does_not_wait_for_a_slow_read_ahead()
    {
        using var stream = new ScriptedStream(AudioFormat.SampleRate * 2 * 10) { BlockOnRead = 2 };
        var voice = new AudioFileVoice("slow", stream);
        Assert.True(stream.Blocked.Wait(TimeSpan.FromSeconds(5)), "the read-ahead never reached the slow read");

        var watch = System.Diagnostics.Stopwatch.StartNew();
        voice.Dispose();
        watch.Stop();

        Assert.True(watch.ElapsedMilliseconds < 100, $"Dispose waited {watch.ElapsedMilliseconds} ms");
        Assert.False(stream.IsDisposed);
        stream.Release.Set();
        Assert.True(SpinWait.SpinUntil(() => stream.IsDisposed, TimeSpan.FromSeconds(5)), "the file was never closed");
    }

    [Fact]
    public void A_read_error_met_ahead_is_thrown_after_the_samples_before_it()
    {
        const int good = 9600;
        using var stream = new ScriptedStream(good) { ThrowOnceAtEnd = true };
        using var voice = new AudioFileVoice("broken", stream);
        Thread.Sleep(50);

        var buffer = new float[960];
        int heard = 0;
        Exception? error = null;
        while (!voice.IsFinished)
        {
            try
            {
                heard += voice.Read(buffer, 0, buffer.Length);
            }
            catch (IOException ex)
            {
                error = ex;
                break;
            }
        }

        Assert.NotNull(error);
        Assert.Equal(good, heard);
        Assert.False(voice.IsFinished);
        Assert.Equal(0, voice.Read(buffer, 0, buffer.Length));
        Assert.True(voice.IsFinished);
    }

    [Fact]
    public void The_same_file_without_the_error_simply_ends()
    {
        const int good = 9600;
        using var stream = new ScriptedStream(good);
        using var voice = new AudioFileVoice("fine", stream);
        Thread.Sleep(50);

        var buffer = new float[960];
        int heard = 0;
        while (!voice.IsFinished) heard += voice.Read(buffer, 0, buffer.Length);

        Assert.Equal(good, heard);
    }

    /// <summary>
    /// Mix-format samples of 0.5 in any read sizes: optionally blocks in one read until released,
    /// or throws once where the samples run out (then reports the end, as a reader that recovers).
    /// </summary>
    private sealed class ScriptedStream(int samples) : WaveStream
    {
        private long _position;
        private int _reads;
        private bool _thrown;

        public int BlockOnRead { get; init; }

        public bool ThrowOnceAtEnd { get; init; }

        public ManualResetEventSlim Blocked { get; } = new();

        public ManualResetEventSlim Release { get; } = new();

        public bool IsDisposed { get; private set; }

        public override WaveFormat WaveFormat { get; } =
            WaveFormat.CreateIeeeFloatWaveFormat(AudioFormat.SampleRate, AudioFormat.Channels);

        public override long Length => samples * 4L;

        public override long Position { get => _position; set => _position = value; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (++_reads == BlockOnRead)
            {
                Blocked.Set();
                Release.Wait();
            }

            int bytes = (int)Math.Min(count / 4 * 4, Length - _position);
            if (bytes == 0 && ThrowOnceAtEnd && !_thrown)
            {
                _thrown = true;
                throw new IOException("disk went away");
            }

            for (int i = 0; i < bytes; i += 4) BitConverter.TryWriteBytes(buffer.AsSpan(offset + i), 0.5f);
            _position += bytes;
            return bytes;
        }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
