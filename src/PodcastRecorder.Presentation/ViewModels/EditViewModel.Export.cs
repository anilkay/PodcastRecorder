using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.App.Services;
using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Audio.Recording;

namespace PodcastRecorder.App.ViewModels;

public partial class EditViewModel
{
    /// <summary>Needs cuts to make, or noise reduction or masking on (which work without analysing first).</summary>
    private bool CanExport() => !IsBusy && SelectedEncoder is not null
        && ((AnalyzedPath is not null && Cuts.Any(c => c.IsEnabled)) || ((ReduceNoise || Mask.Style is not null) && SourcePath is not null));

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task Export()
    {
        if (SelectedEncoder is not { } format) return;
        // Cuts belong to the analysed file; a clean-only export works on whatever file is picked.
        bool withCuts = AnalyzedPath is not null && AnalyzedPath == SourcePath && Cuts.Any(c => c.IsEnabled);
        if ((withCuts ? AnalyzedPath : SourcePath) is not { } path) return;
        bool reduceNoise = ReduceNoise && IsNoiseReductionAvailable;

        StopPreview();
        IsExporting = true;
        Progress = 0;
        Status = Loc.T("Edit_Exporting");
        _work = new CancellationTokenSource();
        var token = _work.Token;
        var progress = new Progress<double>(p =>
        {
            Progress = p;
            Status = Loc.F("Edit_ExportProgress", p * 100);
        });

        var sources = IncludeStems ? [path, .. Stems] : new List<string> { path };
        var tracks = sources.Select(source =>
        {
            var encoder = format.Create();
            return new EditTrack(source, new RecordingTarget(EditExporter.EditedPath(source, encoder.FileExtension), encoder), reduceNoise, Mask.Style);
        }).ToList();

        try
        {
            var written = await EditExporter.ExportAsync(tracks, withCuts ? Regions() : [], progress: progress, cancellationToken: token);
            LastExportPath = written[0];
            Status = written.Count > 1
                ? Loc.F("Edit_ExportedWithStems", written[0], written.Count - 1)
                : Loc.F("Edit_Exported", written[0]);
        }
        catch (OperationCanceledException)
        {
            Status = Loc.T("Edit_ExportCanceled");
        }
        catch (Exception ex)
        {
            Status = Loc.F("Edit_ExportFailed", ex.Message);
        }
        finally
        {
            // Tracks the export never reached still hold an unopened encoder.
            foreach (var track in tracks) track.Output.Encoder.Dispose();
            _work.Dispose();
            _work = null;
            IsExporting = false;
            Progress = 0;
        }
    }

    private bool HasExport() => LastExportPath is not null;

    [RelayCommand(CanExecute = nameof(HasExport))]
    private void RevealExport()
    {
        if (LastExportPath is { } path) _shell.RevealInFolder(Path.GetDirectoryName(path) ?? "", path);
    }
}
