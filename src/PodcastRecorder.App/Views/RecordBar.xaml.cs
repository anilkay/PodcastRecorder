using System.Windows;
using System.Windows.Controls;

namespace PodcastRecorder.App.Views;

public partial class RecordBar : UserControl
{
    public RecordBar()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            var labels = e.NewSize.Width < 1100 ? Visibility.Collapsed : Visibility.Visible;
            PauseLabel.Visibility = labels;
            StopLabel.Visibility = labels;
        };
        // Reserve room for the numeric peak and the clip warning on narrow screens.
        MeterHeader.SizeChanged += (_, e) =>
            MasterCaption.Visibility = e.NewSize.Width < 142 ? Visibility.Collapsed : Visibility.Visible;
    }
}
