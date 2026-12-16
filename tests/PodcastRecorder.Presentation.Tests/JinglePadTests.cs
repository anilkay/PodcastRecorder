using PodcastRecorder.App.ViewModels;

namespace PodcastRecorder.Presentation.Tests;

public sealed class JinglePadTests
{
    [Theory]
    [InlineData(0, 0, '1')]
    [InlineData(1, 0, 'Q')]
    [InlineData(3, 6, 'M')]
    public void ShortcutFor_maps_the_grid_to_keyboard_keys(int row, int column, char expected)
    {
        Assert.Equal(expected, JinglePadViewModel.ShortcutFor(row, column));
    }

    [Fact]
    public void ShortcutFor_returns_null_outside_the_table()
    {
        Assert.Null(JinglePadViewModel.ShortcutFor(4, 0));
        Assert.Null(JinglePadViewModel.ShortcutFor(0, 8));
    }
}
