namespace PodcastRecorder.Audio.Editing;

public enum CutKind
{
    /// <summary>A long pause, shortened to the kept gap.</summary>
    Silence,

    /// <summary>A filler sound such as "ııı", "eee" or "hmm".</summary>
    Filler,

    /// <summary>A first attempt at a word or phrase that was then said again.</summary>
    Repeat,
}

/// <summary>
/// A stretch of a recording to remove, timed from its start. <see cref="Label"/> is what was heard
/// (the filler as transcribed, or the level of a silence); <see cref="Confidence"/> runs from 0 to 1.
/// <see cref="Pause"/> is room tone put in where the cut joins, for a cut that leaves no pause of
/// its own between the words on either side of it.
/// </summary>
public sealed record CutRegion(
    TimeSpan Start, TimeSpan End, CutKind Kind, string Label = "", double Confidence = 1, bool Enabled = true, TimeSpan Pause = default)
{
    public TimeSpan Duration => End - Start;
}

/// <summary>
/// A stretch of time from <see cref="Start"/> up to (not including) <see cref="End"/>. As a cut,
/// <see cref="Pause"/> of room tone goes in where it is joined.
/// </summary>
public readonly record struct TimeRange(TimeSpan Start, TimeSpan End, TimeSpan Pause = default)
{
    public TimeSpan Duration => End - Start;

    /// <summary>How much shorter the recording gets for this cut.</summary>
    public TimeSpan Removed => Duration - Pause;
}
