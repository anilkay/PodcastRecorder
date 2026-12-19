using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.App.ViewModels;

public partial class EditViewModel
{
    private CancellationTokenSource? _previewWork;
    private int _previewRequest;

    /// <summary>Plays a few seconds around <paramref name="item"/> on the headphones, with or without the cut.</summary>
    internal async Task PreviewAsync(CutItemViewModel item, bool withCut)
    {
        if (AnalyzedPath is not { } path) return;
        if (!_isOutputRunning())
        {
            Status = Loc.T("Edit_NeedOutput");
            return;
        }

        var (request, work) = StartPreview();
        try
        {
            var region = ForExport(item.Region);
            var cut = new TimeRange(region.Start, region.End, region.Pause);
            bool change = withCut && region.Enabled;
            var clip = await Task.Run(
                () => EditPreview.Render(path, cut, change, gainDb: region.GainDb, cancellationToken: work.Token), work.Token);
            if (!IsCurrentPreview(request, work)) return;
            _preview.Play(clip);
            IsPreviewing = true;
            SetWaveformCursor(item.Region.Start);
        }
        catch (OperationCanceledException)
        {
            // A newer preview replaced this one.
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

    /// <summary>Starts a newer preview request; a still rendering or playing earlier one is dropped.</summary>
    private (int Request, CancellationTokenSource Work) StartPreview()
    {
        _previewWork?.Cancel();
        _previewRequest++;
        var work = new CancellationTokenSource();
        _previewWork = work;
        _preview.Stop();
        IsPreviewing = false;
        return (_previewRequest, work);
    }

    private bool IsCurrentPreview(int request, CancellationTokenSource work) =>
        request == _previewRequest && ReferenceEquals(_previewWork, work);

    private void FinishPreview(CancellationTokenSource work)
    {
        if (ReferenceEquals(_previewWork, work)) _previewWork = null;
        work.Dispose();
    }

    /// <summary>Drops any preview still rendering; the caller stops the player too.</summary>
    private void CancelPreview()
    {
        _previewWork?.Cancel();
        _previewWork = null;
        _previewRequest++;
    }

    [RelayCommand(CanExecute = nameof(IsPreviewing))]
    private void StopPreview()
    {
        CancelPreview();
        _preview.Stop();
        IsPreviewing = false;
    }
}
