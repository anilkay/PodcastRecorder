using Avalonia.Controls;

namespace PodcastRecorder.App.Views;

public partial class RecordBar : UserControl
{
    public RecordBar()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Brand.IsVisible = e.NewSize.Width >= 1100;
        MeterHeader.SizeChanged += (_, e) => MasterCaption.IsVisible = e.NewSize.Width >= 142;
    }
}
