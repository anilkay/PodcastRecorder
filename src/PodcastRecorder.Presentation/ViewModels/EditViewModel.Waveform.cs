using System.IO;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.App.ViewModels;

public partial class EditViewModel
{
    private CancellationTokenSource? _waveformWork;
    private IReadOnlyList<float> _waveformPeaks = [];
    private TimeSpan _waveformLength;
    private double _waveformCursor;
    private bool _isWaveformLoading;
    private bool _isWaveformFailed;
    private int _waveformRevision;

    /// <summary>Peak envelope from 0 to 1 for the source recording.</summary>
    public IReadOnlyList<float> WaveformPeaks
    {
        get => _waveformPeaks;
        private set
        {
            _waveformPeaks = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasWaveform));
            OnPropertyChanged(nameof(IsWaveformEmpty));
        }
    }

    public TimeSpan WaveformLength
    {
        get => _waveformLength;
        private set
        {
            if (_waveformLength == value) return;
            _waveformLength = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasWaveform));
            OnPropertyChanged(nameof(IsWaveformEmpty));
            OnPropertyChanged(nameof(WaveformPositionText));
        }
    }

    /// <summary>Where the last preview played, 0 to 1 of the recording.</summary>
    public double WaveformCursor
    {
        get => _waveformCursor;
        private set
        {
            if (Math.Abs(_waveformCursor - value) < 1e-9) return;
            _waveformCursor = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(WaveformPositionText));
        }
    }

    public bool IsWaveformLoading
    {
        get => _isWaveformLoading;
        private set
        {
            if (_isWaveformLoading == value) return;
            _isWaveformLoading = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsWaveformEmpty));
        }
    }

    /// <summary>The selected recording's waveform could not be read.</summary>
    public bool IsWaveformFailed
    {
        get => _isWaveformFailed;
        private set
        {
            if (_isWaveformFailed == value) return;
            _isWaveformFailed = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsWaveformEmpty));
        }
    }

    public bool HasWaveform => WaveformPeaks.Count > 0 && WaveformLength > TimeSpan.Zero;

    public bool IsWaveformEmpty => !IsWaveformLoading && !IsWaveformFailed && !HasWaveform;

    /// <summary>Bumped whenever the cut regions change so the waveform redraws.</summary>
    public int WaveformRevision
    {
        get => _waveformRevision;
        private set
        {
            _waveformRevision = value;
            OnPropertyChanged();
        }
    }

    public string WaveformPositionText
    {
        get
        {
            if (WaveformLength <= TimeSpan.Zero) return "";
            var position = TimeSpan.FromTicks((long)(WaveformLength.Ticks * Math.Clamp(WaveformCursor, 0, 1)));
            return $"{FormatTime(position)} / {FormatTime(WaveformLength)}";
        }
    }

    internal void InvalidateWaveform() => WaveformRevision++;

    private void ResetWaveform(string? path)
    {
        _waveformWork?.Cancel();
        _waveformWork = null;
        IsWaveformLoading = false;
        IsWaveformFailed = false;
        WaveformPeaks = [];
        WaveformLength = TimeSpan.Zero;
        WaveformCursor = 0;
        InvalidateWaveform();
        if (path is null) return;
        if (!File.Exists(path))
        {
            IsWaveformFailed = true;
            return;
        }

        IsWaveformLoading = true;
        _ = LoadWaveformAsync(path);
    }

    private async Task LoadWaveformAsync(string path)
    {
        var work = new CancellationTokenSource();
        _waveformWork = work;
        try
        {
            var waveform = await WaveformReader.LoadAsync(path, cancellationToken: work.Token);
            if (work.IsCancellationRequested || !ReferenceEquals(_waveformWork, work)) return;
            WaveformLength = waveform.Length;
            WaveformPeaks = waveform.Peaks;
            if (!HasWaveform) IsWaveformFailed = true;
            InvalidateWaveform();
        }
        catch (OperationCanceledException)
        {
            // The source changed while the waveform was being read.
        }
        catch (Exception)
        {
            // No waveform for an unreadable file; the edit list still works.
            if (work.IsCancellationRequested || !ReferenceEquals(_waveformWork, work)) return;
            IsWaveformFailed = true;
        }
        finally
        {
            if (ReferenceEquals(_waveformWork, work))
            {
                _waveformWork = null;
                IsWaveformLoading = false;
            }

            work.Dispose();
        }
    }

    internal void SetWaveformCursor(TimeSpan position)
    {
        var length = WaveformLength > TimeSpan.Zero ? WaveformLength : _length;
        if (length <= TimeSpan.Zero) return;
        WaveformCursor = Math.Clamp(position.TotalSeconds / length.TotalSeconds, 0, 1);
    }

    [RelayCommand]
    private Task PreviewAt(TimeSpan position) => PreviewAtAsync(position);

    internal async Task PreviewAtAsync(TimeSpan position)
    {
        if (SourcePath is not { } path) return;
        if (!_isOutputRunning())
        {
            Status = Loc.T("Edit_NeedOutput");
            return;
        }

        var length = WaveformLength > TimeSpan.Zero ? WaveformLength : _length;
        if (length > TimeSpan.Zero)
        {
            if (position < TimeSpan.Zero) position = TimeSpan.Zero;
            if (position > length) position = length;
            SetWaveformCursor(position);
        }

        var (request, work) = StartPreview();
        try
        {
            var clip = await Task.Run(
                () => EditPreview.Render(path, new TimeRange(position, position), withCut: false, cancellationToken: work.Token), work.Token);
            if (!IsCurrentPreview(request, work)) return;
            _preview.Play(clip);
            IsPreviewing = true;
        }
        catch (OperationCanceledException)
        {
            // A newer click replaced this preview.
        }
        catch (Exception ex)
        {
            if (IsCurrentPreview(request, work)) Status = Loc.F("Edit_PreviewFailed", ex.Message);
        }
        finally
        {
            FinishPreview(work);
        }
    }
}
