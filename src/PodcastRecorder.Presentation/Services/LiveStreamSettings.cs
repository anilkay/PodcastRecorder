using PodcastRecorder.App.Localization;

namespace PodcastRecorder.App.Services;

/// <summary>The Icecast server to stream to. The password is kept encrypted for the Windows user.</summary>
public sealed class LiveStreamSettings
{
    public string Host { get; set; } = "";

    public int Port { get; set; } = 8000;

    public string Mount { get; set; } = Loc.T("Default_Mount");

    public string User { get; set; } = "source";

    /// <summary>DPAPI-protected password (see <see cref="Secrets"/>); never stored as plain text.</summary>
    public string? ProtectedPassword { get; set; }

    public int BitrateKbps { get; set; } = 128;

    public string StreamName { get; set; } = "";

    public bool PanelExpanded { get; set; } = true;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && ProtectedPassword is not null;
}
