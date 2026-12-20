using System.Globalization;
using PodcastRecorder.App.ViewModels;
using PodcastRecorder.Audio.Mixing;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.Presentation.Tests;

public sealed class StudioInteractionTests
{
    [Fact]
    public void Meter_displays_the_louder_held_peak_in_decibels()
    {
        var meter = new PeakMeter();
        var levels = new LevelMeterViewModel(meter);
        Assert.Equal("– dBFS", levels.PeakText);
        meter.Process([0.1f, -0.5f], 2);
        levels.Refresh();
        levels.Refresh();
        Assert.Equal($"{-6.0:0.0} dBFS", levels.PeakText);
    }

    [Fact]
    public void Undo_restores_the_last_removal_without_discarding_new_tracks()
    {
        using var deck = new PlaybackDeck();
        var playlist = new PlaylistViewModel(deck, new FakeFileDialogs(), new SynchronizationContext());
        playlist.AddFiles(["First.wav", "Second.wav", "Third.wav"]);
        playlist.SelectedItem = playlist.Items[1];
        playlist.RemoveCommand.Execute(null);
        Assert.True(playlist.UndoRemovalCommand.CanExecute(null));
        playlist.UndoRemovalCommand.Execute(null);
        Assert.Equal("Second", playlist.Items[1].Title);
        Assert.False(playlist.CanUndoRemoval);

        playlist.ClearCommand.Execute(null);
        playlist.AddFiles(["New.wav"]);
        playlist.UndoRemovalCommand.Execute(null);
        Assert.Equal(["First", "Second", "Third", "New"], playlist.Items.Select(i => i.Title));
        Assert.False(playlist.UndoRemovalCommand.CanExecute(null));
        Assert.Null(playlist.CurrentItem);
    }

    [Theory]
    [InlineData("int", "Intro.wav")]
    [InlineData("iz", "İzmir.wav")]
    [InlineData("ış", "Işık.wav")]
    public void Turkish_search_matches_local_and_English_filenames(string query, string filename)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            var browser = new FolderBrowserViewModel(new FakeFileDialogs(), _ => { });
            browser.Entries.Add(new BrowserEntry(filename, filename, false));
            browser.SearchText = query;
            Assert.Equal(filename, Assert.Single(browser.VisibleEntries).Name);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Search_matches_files_and_folders_without_opening_a_hidden_selection()
    {
        var added = new List<string>();
        var browser = new FolderBrowserViewModel(new FakeFileDialogs(), added.Add);
        browser.Entries.Add(new BrowserEntry("Guest takes", "takes", true));
        browser.Entries.Add(new BrowserEntry("Guest.wav", "guest.wav", false));
        browser.Entries.Add(new BrowserEntry("Outro.mp3", "outro.mp3", false));
        browser.SelectedEntry = browser.Entries[2];

        browser.SearchText = "  gUeSt  ";
        Assert.Equal(browser.Entries.Take(2), browser.VisibleEntries);
        browser.OpenCommand.Execute(null);
        Assert.Empty(added);

        browser.SelectedEntry = browser.VisibleEntries[1];
        browser.OpenCommand.Execute(null);
        Assert.Equal("guest.wav", Assert.Single(added));
        browser.SearchText = "missing";
        Assert.Empty(browser.VisibleEntries);
        browser.ClearSearchCommand.Execute(null);
        Assert.Same(browser.Entries, browser.VisibleEntries);
        browser.SearchText = "outro";
        browser.Navigate(null);
        Assert.False(browser.HasSearch);
        Assert.Empty(browser.VisibleEntries);
    }

    [Fact]
    public void Empty_pad_click_assigns_audio_but_the_keyboard_shortcut_does_not()
    {
        using var player = new JinglePlayer();
        var dialogs = new FakeFileDialogs { AudioFiles = ["Intro.wav"] };
        var pad = new JinglePadViewModel(player, dialogs, new SynchronizationContext());
        var bank = pad.AddBank("Studio");
        var cell = bank.Cells[0];
        Assert.Same(cell, pad.CellForShortcut('1'));
        cell.ToggleCommand.Execute(null);
        Assert.False(cell.HasFile);
        cell.ActivateCommand.Execute(null);
        Assert.Equal("Intro.wav", cell.FilePath);
        Assert.Equal("Intro", cell.Title);
        Assert.False(cell.IsPlaying);

        cell.ClearCommand.Execute(null);
        dialogs.AudioFiles = [];
        cell.ActivateCommand.Execute(null);
        Assert.False(cell.HasFile);
    }

    [Fact]
    public void Playlist_actions_follow_selection_order_and_playback()
    {
        using var deck = new PlaybackDeck();
        var playlist = new PlaylistViewModel(deck, new FakeFileDialogs(), new SynchronizationContext());
        Assert.False(playlist.PlayCommand.CanExecute(null));
        Assert.False(playlist.ClearCommand.CanExecute(null));
        Assert.False(playlist.NextCommand.CanExecute(null));
        playlist.AddFiles(["First.wav", "Last.wav"]);
        Assert.True(playlist.PlayCommand.CanExecute(null));
        Assert.True(playlist.ClearCommand.CanExecute(null));
        Assert.True(playlist.NextCommand.CanExecute(null));
        Assert.False(playlist.StopCommand.CanExecute(null));

        playlist.SelectedItem = playlist.Items[0];
        Assert.False(playlist.MoveUpCommand.CanExecute(null));
        Assert.True(playlist.MoveDownCommand.CanExecute(null));
        playlist.MoveDownCommand.Execute(null);
        Assert.True(playlist.MoveUpCommand.CanExecute(null));
        Assert.False(playlist.MoveDownCommand.CanExecute(null));
        playlist.CurrentItem = playlist.SelectedItem;
        Assert.True(playlist.StopCommand.CanExecute(null));
        playlist.ClearCommand.Execute(null);
        Assert.False(playlist.StopCommand.CanExecute(null));
        Assert.False(playlist.PlayCommand.CanExecute(null));
        Assert.False(playlist.MoveUpCommand.CanExecute(null));
        Assert.False(playlist.MoveDownCommand.CanExecute(null));
    }
}
