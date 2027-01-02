namespace PodcastRecorder.Video;

public enum SceneKind
{
    /// <summary>The title card the video opens with.</summary>
    Opening,

    /// <summary>The words a passage turns on, as connected bubbles.</summary>
    Keywords,

    /// <summary>A short list, as cards.</summary>
    Points,

    /// <summary>Things that follow one another, as a flow.</summary>
    Steps,

    /// <summary>One figure, large; a percentage also gets a ring.</summary>
    Number,

    /// <summary>Figures of the same unit side by side.</summary>
    Chart,

    /// <summary>A sentence worth showing as it was said.</summary>
    Quote,

    /// <summary>A question asked in the recording.</summary>
    Question,
}

/// <summary>One thing shown in a scene.</summary>
/// <param name="At">When it is said (from the start of the recording), so it appears with the voice.</param>
/// <param name="Value">The figure behind a bar, ring or counter.</param>
/// <param name="ValueText">The figure as it is written on screen ("%40", "250 bin dinleyici").</param>
public sealed record SceneItem(string Text, TimeSpan At, double? Value = null, string? ValueText = null, bool IsPercent = false);

/// <summary>What the video shows from <see cref="Start"/> to <see cref="End"/>.</summary>
public sealed record VideoScene(TimeSpan Start, TimeSpan End, SceneKind Kind, string Title, IReadOnlyList<SceneItem> Items);

/// <summary>A sentence of the recording with its time.</summary>
public sealed record Sentence(TimeSpan Start, TimeSpan End, string Text);
