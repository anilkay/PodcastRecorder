namespace PodcastRecorder.App.Services;

public sealed class JingleBankSettings
{
    public string Name { get; set; } = "";

    public int Rows { get; set; } = 4;

    public int Columns { get; set; } = 4;

    public List<JingleSlot> Slots { get; set; } = [];
}
