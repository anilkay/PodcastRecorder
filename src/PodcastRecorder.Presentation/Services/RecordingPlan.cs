using System.IO;

namespace PodcastRecorder.App.Services;

internal sealed record RecordingPlan(
    string Name,
    string FinalPath,
    string MixPath,
    bool NormalizeOnStop,
    string? StemsFolder)
{
    public static RecordingPlan Create(string folder, DateTime now, string extension, bool normalizeOnStop, bool recordStems, string stemsFolderSuffix)
    {
        var name = $"podcast-{now:yyyy-MM-dd_HH-mm-ss}";
        var finalPath = Path.Combine(folder, name + extension);
        return new RecordingPlan(
            name,
            finalPath,
            normalizeOnStop ? Path.Combine(folder, name + ".tmp.wav") : finalPath,
            normalizeOnStop,
            recordStems ? Path.Combine(folder, name + " " + stemsFolderSuffix) : null);
    }
}
