using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.App.ViewModels;

public partial class EditViewModel
{
    /// <summary>Plays a few seconds around <paramref name="item"/> on the headphones, with or without the cut.</summary>
    internal async Task PreviewAsync(CutItemViewModel item, bool withCut)
    {
        if (AnalyzedPath is not { } path) return;
        if (!_isOutputRunning())
        {
            Status = Loc.T("Edit_NeedOutput");
            return;
        }

        try
        {
            var region = ForExport(item.Region);
            var cut = new TimeRange(region.Start, region.End, region.Pause);
            bool change = withCut && region.Enabled;
            var clip = await Task.Run(() => EditPreview.Render(path, cut, change, gainDb: region.GainDb), CancellationToken.None);
            _preview.Play(clip);
            IsPreviewing = true;
            SetWaveformCursor(item.Region.Start);
        }
        catch (Exception ex)
        {
            Status = Loc.F("Edit_PreviewFailed", ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(IsPreviewing))]
    private void StopPreview()
    {
        _preview.Stop();
        IsPreviewing = false;
    }
}
