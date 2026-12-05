namespace PodcastRecorder.Audio.Editing;

public enum CutKind
{
    /// <summary>A long pause, shortened to the kept gap.</summary>
    Silence,

    /// <summary>A filler sound such as "ııı", "eee" or "hmm".</summary>
    Filler,

    /// <summary>A first attempt at a word or phrase that was then said again.</summary>
    Repeat,

    /// <summary>A breath between words: turned down (see <see cref="CutRegion.GainDb"/>) or cut out.</summary>
    Breath,
}

/// <summary>
/// A stretch of a recording to remove, timed from its start. <see cref="Label"/> is what was heard
/// (the filler as transcribed, or the level of a silence); <see cref="Confidence"/> runs from 0 to 1.
/// <see cref="Pause"/> is room tone put in where the cut joins, for a cut that leaves no pause of
/// its own between the words on either side of it. A negative <see cref="GainDb"/> keeps the
/// stretch and only turns it down by that much (a breath made quieter instead of cut).
/// </summary>
public sealed record CutRegion(
    TimeSpan Start, TimeSpan End, CutKind Kind, string Label = "", double Confidence = 1, bool Enabled = true,
    TimeSpan Pause = default, double GainDb = 0)
{
    public TimeSpan Duration => End - Start;

    /// <summary>The stretch stays in the recording, only quieter.</summary>
    public bool IsReduction => GainDb < 0;
}

/// <summary>A stretch of time from <see cref="Start"/> to <see cref="End"/> turned down by <see cref="GainDb"/> (negative).</summary>
public readonly record struct GainRange(TimeSpan Start, TimeSpan End, double GainDb)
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
