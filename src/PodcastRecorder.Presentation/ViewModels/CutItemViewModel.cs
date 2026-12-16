using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.App.ViewModels;

/// <summary>One found cut in the "Düzenle" list.</summary>
public partial class CutItemViewModel(CutRegion region, EditViewModel owner) : ObservableObject
{
    public CutRegion Region { get; } = region;

    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = region.Enabled;

    partial void OnIsEnabledChanged(bool value) => owner.CutsChanged();

    public bool IsSilence => Region.Kind == CutKind.Silence;

    public bool IsFiller => Region.Kind == CutKind.Filler;

    public bool IsRepeat => Region.Kind == CutKind.Repeat;

    public bool IsBreath => Region.Kind == CutKind.Breath;

    public string StartText => EditViewModel.FormatTime(Region.Start);

    public string DurationText => Loc.F("Edit_SecondsShort", Region.Duration.TotalSeconds);

    public string KindName => Loc.T(Region.Kind switch
    {
        CutKind.Silence => "Edit_KindSilence",
        CutKind.Repeat => "Edit_KindRepeat",
        CutKind.Breath => "Edit_KindBreath",
        _ => "Edit_KindFiller",
    });

    /// <summary>What was heard: the filler as Whisper wrote it, or the level of the pause or breath.</summary>
    public string Label => Region.Label;

    /// <summary>How sure the finding is (Whisper's confidence for a filler); empty for a silence.</summary>
    public string ConfidenceText => IsSilence ? "" : Loc.F("Edit_Confidence", Region.Confidence * 100);

    [RelayCommand]
    private Task PlayOriginal() => owner.PreviewAsync(this, withCut: false);

    [RelayCommand]
    private Task PlayEdited() => owner.PreviewAsync(this, withCut: true);
}
