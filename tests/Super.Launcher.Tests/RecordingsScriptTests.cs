using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;

namespace Super.Launcher.Tests;

// The page driving the game's script, here a fake one run with pwsh as the real one is. They skip without pwsh.
public sealed class RecordingsScriptTests
{
    [AvaloniaFact]
    public void TheListComesFromTheScript()
    {
        RequirePwsh();
        using var game = new RecordingsGame();
        var (window, view) = RecordingsTests.Host(game);

        view.Shown();
        Assert.Contains("Reading", view.ActivityText);
        RecordingsTests.WaitFor(() => view.Listing.IsCompleted, what: "the list");

        Assert.Equal("7 recordings, 0 passed, 0 failed, 7 not run", view.SummaryText);
        Assert.Equal(7, RecordingsTests.AllLeaves(view.Tree).Count);
        Assert.Equal("", view.ActivityText);

        // The first read is the only one the tab makes by itself.
        Assert.True(view.ListRead);
        Assert.False(File.Exists(Path.Combine(game.Root, "out", "recordings", "built.txt")));
        window.Close();
    }

    [AvaloniaFact]
    public void RefreshBuildsAndReadsTheListAgain()
    {
        RequirePwsh();
        using var game = new RecordingsGame();
        var (window, view) = RecordingsTests.Host(game);
        view.Shown();
        RecordingsTests.WaitFor(() => view.Listing.IsCompleted, what: "the list");

        RecordingsTests.ButtonNamed(view, "Refresh").RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Contains("Building the game", view.ActivityText);
        RecordingsTests.WaitFor(() => view.Listing.IsCompleted, what: "the second list");

        Assert.True(File.Exists(Path.Combine(game.Root, "out", "recordings", "built.txt")), "-Build was passed");
        window.Close();
    }

    [AvaloniaFact]
    public async Task ARecordingShowsItsProgressAndTheResultAfterwards()
    {
        RequirePwsh();
        using var game = new RecordingsGame();
        using var pace = new Pace(1500);
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window, 1100, 680);
        window.RecordingsTab.IsVisible = true;
        window.RecordingsTab.IsChecked = true;
        var view = window.RecordingsView;
        view.Load(game.Paths, game.Profile);
        RecordingsTests.WaitFor(() => view.Listing.IsCompleted, what: "the list");

        // Record the woodcutting group: two recordings, one after the other.
        var tip = (TreeViewItem)view.Tree.Items[1]!;
        var wood = (TreeViewItem)tip.Items[1]!;
        view.Tree.SelectedItem = wood;
        var recordSelected = RecordingsTests.ButtonNamed(view, "Record selected");
        Assert.True(recordSelected.IsEnabled);
        recordSelected.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        RecordingsTests.WaitFor(() => view.ActivityText.StartsWith("Recording 1/2: "), what: "the first recording");
        Assert.False(recordSelected.IsEnabled, "nothing else can be recorded meanwhile");
        Assert.False(RecordingsTests.ButtonNamed(view, "Record all").IsEnabled);
        Assert.True(RecordingsTests.ButtonNamed(view, "Cancel").IsEnabled);
        wood = (TreeViewItem)((TreeViewItem)view.Tree.Items[1]!).Items[1]!;
        string first = view.ActivityText.Split(' ')[2].TrimEnd(':');
        var rows = wood.Items.Cast<TreeViewItem>().ToDictionary(row => RowText(row), row => Glyph(row));
        Assert.Equal("SpinnerIcon", rows[first]);
        Assert.Equal(["DotsIcon"], rows.Where(row => row.Key != first).Select(row => row.Value));
        WindowShots.Save(window, "recordings-recording");

        // The ring of the recording being made turns.
        var ring = ((StackPanel)wood.Items.Cast<TreeViewItem>().Single(row => RowText(row) == first).Header!).GetVisualDescendants()
            .OfType<global::Avalonia.Controls.Shapes.Path>().Single();
        var turn = Assert.IsType<global::Avalonia.Media.RotateTransform>(ring.RenderTransform);
        double angle = turn.Angle;
        await Task.Delay(400);
        Assert.NotEqual(angle, turn.Angle);

        await RecordingsTests.WaitForAsync(() => view.Recording.IsCompleted, 60000, "the recording to finish");
        await RecordingsTests.WaitForAsync(() => view.Listing.IsCompleted, what: "the list after it");

        Assert.Equal("7 recordings, 2 passed, 0 failed, 5 not run", view.SummaryText);
        Assert.True(File.Exists(Path.Combine(game.Root, "out", "recordings", "tips", "chop-wood.mp4")));
        Assert.True(File.Exists(Path.Combine(game.Root, "out", "recordings", "tips", "fell-tree.mp4")));
        Assert.True(RecordingsTests.ButtonNamed(view, "Record all").IsEnabled);
        Assert.False(RecordingsTests.ButtonNamed(view, "Cancel").IsEnabled);
        Assert.Equal("", view.ActivityText);
        WindowShots.Save(window, "recordings-recorded");
        window.Close();
    }

    [AvaloniaFact]
    public void AFailedRecordingShowsItsMessage()
    {
        RequirePwsh();
        using var game = new RecordingsGame();
        var (window, view) = RecordingsTests.Host(game);
        view.Shown();
        RecordingsTests.WaitFor(() => view.Listing.IsCompleted, what: "the list");
        var story = (TreeViewItem)((TreeViewItem)view.Tree.Items[0]!).Items[0]!;
        view.Tree.SelectedItem = story.Items.Cast<TreeViewItem>().Single(row => RowText(row) == "broken");

        RecordingsTests.ButtonNamed(view, "Record selected").RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        RecordingsTests.WaitFor(() => view.Recording.IsCompleted, 60000, "the recording to finish");
        RecordingsTests.WaitFor(() => view.Listing.IsCompleted, what: "the list after it");

        Assert.Equal("7 recordings, 0 passed, 1 failed, 6 not run", view.SummaryText);
        // The pick stays, and says what went wrong.
        Assert.Equal("broken", view.TitleText);
        Assert.Contains("Failed", view.MetaText);
        Assert.Contains("The last try failed and left no video.", view.HintText);
        window.Close();
    }

    [AvaloniaFact]
    public void CancelStopsTheScriptAndEverythingItStarted()
    {
        RequirePwsh();
        using var game = new RecordingsGame();
        var (window, view) = RecordingsTests.Host(game);
        view.Shown();
        RecordingsTests.WaitFor(() => view.Listing.IsCompleted, what: "the list");
        var story = (TreeViewItem)((TreeViewItem)view.Tree.Items[0]!).Items[0]!;
        view.Tree.SelectedItem = story.Items.Cast<TreeViewItem>().Single(row => RowText(row) == "slow");

        RecordingsTests.ButtonNamed(view, "Record selected").RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        string pids = Path.Combine(game.Root, "out", "recordings", "slow.pid");
        RecordingsTests.WaitFor(() => File.Exists(pids) && File.ReadAllText(pids).Trim().Split(' ').Length == 2, 30000, "the script's child");
        int[] ids = [.. File.ReadAllText(pids).Trim().Split(' ').Select(int.Parse)];
        Assert.All(ids, id => Assert.False(Process.GetProcessById(id).HasExited));

        RecordingsTests.ButtonNamed(view, "Cancel").RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        RecordingsTests.WaitFor(() => view.Recording.IsCompleted, 30000, "the run to end");

        // Both the script and the process it started are gone.
        foreach (int id in ids)
        {
            RecordingsTests.WaitFor(() => !IsRunning(id), 10000, $"process {id} to end");
        }

        Assert.True(RecordingsTests.ButtonNamed(view, "Record all").IsEnabled);
        Assert.False(RecordingsTests.ButtonNamed(view, "Cancel").IsEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public void ARecordingRewritesTheVideoThePageWasPlaying()
    {
        RequirePwsh();
        if (VideoLibrary.LoadAsync().GetAwaiter().GetResult() is null)
        {
            Assert.Skip($"No LibVLC on this machine: {VideoLibrary.Error}");
        }

        using var game = new RecordingsGame();
        string video = TestClip.WriteTo(Path.Combine(game.Root, "out", "recordings", "tips", "chop-wood.mp4"));
        var (window, view) = RecordingsTests.Host(game);
        view.ShowEntries([new RecordingEntry("chop-wood", "tip", "woodcutting", RecordingStatus.Passed, "", DateTimeOffset.Now, 2, "out/recordings/tips/chop-wood.mp4")]);
        var leaf = (TreeViewItem)((TreeViewItem)((TreeViewItem)view.Tree.Items[0]!).Items[0]!).Items[0]!;
        view.Tree.SelectedItem = leaf;
        RecordingsTests.WaitFor(() => view.SeekBar.IsEnabled && view.Player.FramesDisplayed > 2, what: "the video playing");

        RecordingsTests.ButtonNamed(view, "Record selected").RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        RecordingsTests.WaitFor(() => view.Recording.IsCompleted, 60000, "the recording to finish");
        RecordingsTests.WaitFor(() => view.Listing.IsCompleted, what: "the list after it");

        // The script's copy over the playing file worked, so it had been let go of; and the new one shows.
        Assert.Equal("7 recordings, 1 passed, 0 failed, 6 not run", view.SummaryText);
        Assert.True(File.Exists(video));
        RecordingsTests.WaitFor(() => view.SeekBar.IsEnabled, what: "the new video");
        window.Close();
    }

    [AvaloniaFact]
    public async Task AResultsFileChangedElsewhereRefreshesTheList()
    {
        RequirePwsh();
        using var game = new RecordingsGame();
        var (window, view) = RecordingsTests.Host(game);
        view.Shown();
        RecordingsTests.WaitFor(() => view.Listing.IsCompleted, what: "the list");
        Assert.StartsWith("7 recordings, 0 passed", view.SummaryText);

        Directory.CreateDirectory(Path.GetDirectoryName(game.ResultsFile)!);
        File.WriteAllText(game.ResultsFile, """{ "fishing": { "status": "passed", "message": "", "finished": "2026-01-02T03:04:05+00:00", "seconds": 4.5, "path": null } }""");

        await RecordingsTests.WaitForAsync(() => view.SummaryText.StartsWith("7 recordings, 1 passed"), 20000, "the watched file to refresh the list");
        window.Close();
    }

    [AvaloniaFact]
    public void ACodeLiteralOfTheIdIsFoundInTheSources()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsTests.Host(game);

        var found = view.FindCode("fishing");
        Assert.NotNull(found);
        Assert.EndsWith("Tips.cs", found.Value.File);
        Assert.Equal(4, found.Value.Line);
        Assert.Null(view.FindCode("no-such-id"));
        window.Close();
    }

    private static void RequirePwsh() => Assert.SkipUnless(RecordingsGame.PwshAvailable, "pwsh isn't installed: the real script runs with it, so the fake one does too.");

    private static bool IsRunning(int id)
    {
        try
        {
            return !Process.GetProcessById(id).HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string RowText(TreeViewItem row) => RecordingsTests.LabelText(((StackPanel)row.Header!).Children.OfType<TextBlock>().Single());

    // The key of the icon a row shows, from the geometry its path has.
    private static string Glyph(TreeViewItem row)
    {
        var data = ((StackPanel)row.Header!).GetVisualDescendants().OfType<global::Avalonia.Controls.Shapes.Path>().Single().Data;
        foreach (string key in new[] { "SpinnerIcon", "DotsIcon", "CheckIcon", "CrossIcon", "CircleIcon" })
        {
            if (global::Avalonia.Application.Current!.TryFindResource(key, out var value) && ReferenceEquals(value, data))
            {
                return key;
            }
        }

        return "?";
    }

    // How long the fake script takes for each recording, set in its environment.
    private sealed class Pace : IDisposable
    {
        public Pace(int milliseconds) => Environment.SetEnvironmentVariable("RECORDINGS_PACE", milliseconds.ToString());

        public void Dispose() => Environment.SetEnvironmentVariable("RECORDINGS_PACE", null);
    }
}
