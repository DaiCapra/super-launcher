using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Super.Launcher.Tests;

// The page driving the game's script, here a fake one run with pwsh as the real one is. They skip without pwsh.
public sealed class RecordingsScriptTests
{
    [AvaloniaFact]
    public void TheListComesFromTheScript()
    {
        RecordingsGame.RequirePwsh();
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.Host(game);

        view.Shown();
        Assert.Contains("Reading", view.ActivityText);
        RecordingsPage.WaitForList(view);

        Assert.Equal("7 recordings, 0 passed, 0 failed, 7 not run", view.SummaryText);
        Assert.Equal(7, RecordingsPage.AllLeaves(view.Tree).Count);
        Assert.Equal("", view.ActivityText);

        // The first read is the only one the tab makes by itself.
        Assert.True(view.ListRead);
        Assert.False(File.Exists(game.PathOf("out/recordings/built.txt")));
        window.Close();
    }

    [AvaloniaFact]
    public void RefreshBuildsAndReadsTheListAgain()
    {
        RecordingsGame.RequirePwsh();
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.HostListed(game);

        view.WithText<Button>("Refresh").Press();
        Assert.Contains("Building the game", view.ActivityText);
        Wait.For(() => view.Listing.IsCompleted, what: "the second list");

        Assert.True(File.Exists(game.PathOf("out/recordings/built.txt")), "-Build was passed");
        window.Close();
    }

    [AvaloniaFact]
    public async Task ARecordingShowsItsProgressAndTheResultAfterwards()
    {
        RecordingsGame.RequirePwsh();
        using var game = new RecordingsGame();
        using var pace = new Pace(1500);
        var (window, view) = RecordingsPage.OpenTab(game);

        // Record the woodcutting group: two recordings, one after the other.
        view.Tree.SelectedItem = view.Row(1, 1);
        var recordSelected = view.WithText<Button>("Record selected");
        Assert.True(recordSelected.IsEnabled);
        recordSelected.Press();

        Wait.For(() => view.ActivityText.StartsWith("Recording 1/2: "), what: "the first recording");
        Assert.False(recordSelected.IsEnabled, "nothing else can be recorded meanwhile");
        Assert.False(view.WithText<Button>("Record all").IsEnabled);
        Assert.True(view.WithText<Button>("Cancel").IsEnabled);
        string first = view.ActivityText.Split(' ')[2].TrimEnd(':');
        var rows = view.Row(1, 1).Rows().ToDictionary(RecordingsPage.Header, Glyph);
        Assert.Equal("SpinnerIcon", rows[first]);
        Assert.Equal(["DotsIcon"], rows.Where(row => row.Key != first).Select(row => row.Value));
        WindowShots.Save(window, "recordings-recording");

        // The ring of the recording being made turns.
        var turn = Assert.IsType<RotateTransform>(Icon(view.Leaf(first)).RenderTransform);
        double angle = turn.Angle;
        await Task.Delay(400);
        Assert.NotEqual(angle, turn.Angle);

        await Wait.ForAsync(() => view.Recording.IsCompleted, 60000, "the recording to finish");
        await Wait.ForAsync(() => view.Listing.IsCompleted, what: "the list after it");

        Assert.Equal("7 recordings, 2 passed, 0 failed, 5 not run", view.SummaryText);
        Assert.True(File.Exists(game.PathOf("out/recordings/tips/chop-wood.mp4")));
        Assert.True(File.Exists(game.PathOf("out/recordings/tips/fell-tree.mp4")));
        Assert.True(view.WithText<Button>("Record all").IsEnabled);
        Assert.False(view.WithText<Button>("Cancel").IsEnabled);
        Assert.Equal("", view.ActivityText);
        WindowShots.Save(window, "recordings-recorded");
        window.Close();
    }

    [AvaloniaFact]
    public void AFailedRecordingShowsItsMessage()
    {
        RecordingsGame.RequirePwsh();
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.HostListed(game);
        view.Tree.SelectedItem = view.Leaf("broken");

        view.WithText<Button>("Record selected").Press();
        RecordingsPage.WaitForRecording(view);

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
        RecordingsGame.RequirePwsh();
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.HostListed(game);
        view.Tree.SelectedItem = view.Leaf("slow");

        view.WithText<Button>("Record selected").Press();
        int[] ids = [];
        Wait.For(() => (ids = ReadIds(game.PathOf("out/recordings/slow.pid"))).Length == 2, 30000, "the script's child");
        Assert.All(ids, id => Assert.False(Process.GetProcessById(id).HasExited));

        view.WithText<Button>("Cancel").Press();
        Wait.For(() => view.Recording.IsCompleted, 30000, "the run to end");

        // Both the script and the process it started are gone.
        foreach (int id in ids)
        {
            Wait.For(() => !IsRunning(id), 10000, $"process {id} to end");
        }

        Assert.True(view.WithText<Button>("Record all").IsEnabled);
        Assert.False(view.WithText<Button>("Cancel").IsEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public void ARecordingRewritesTheVideoThePageWasPlaying()
    {
        RecordingsGame.RequirePwsh();
        TestClip.RequireLibrary();
        using var game = new RecordingsGame();
        var chopWood = game.RecordedTip("chop-wood", "woodcutting");
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries([chopWood]);
        view.Tree.SelectedItem = view.Leaf("chop-wood");
        Wait.For(() => view.SeekBar.IsEnabled && view.Player.FramesDisplayed > 2, what: "the video playing");

        view.WithText<Button>("Record selected").Press();
        RecordingsPage.WaitForRecording(view);

        // The script's copy over the playing file worked, so it had been let go of; and the new one shows.
        Assert.Equal("7 recordings, 1 passed, 0 failed, 6 not run", view.SummaryText);
        Assert.True(File.Exists(game.PathOf(chopWood.Path!)));
        Wait.For(() => view.SeekBar.IsEnabled, what: "the new video");
        window.Close();
    }

    [AvaloniaFact]
    public async Task AResultsFileChangedElsewhereRefreshesTheList()
    {
        RecordingsGame.RequirePwsh();
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.HostListed(game);
        Assert.StartsWith("7 recordings, 0 passed", view.SummaryText);

        game.Write("out/recordings/results.json", """{ "fishing": { "status": "passed", "message": "", "finished": "2026-01-02T03:04:05+00:00", "seconds": 4.5, "path": null } }""");

        await Wait.ForAsync(() => view.SummaryText.StartsWith("7 recordings, 1 passed"), 20000, "the watched file to refresh the list");
        window.Close();
    }

    [AvaloniaFact]
    public void ACodeLiteralOfTheIdIsFoundInTheSources()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.Host(game);

        var found = view.FindCode("fishing");
        Assert.NotNull(found);
        Assert.EndsWith("Tips.cs", found.Value.File);
        Assert.Equal(4, found.Value.Line);
        Assert.Null(view.FindCode("no-such-id"));
        window.Close();
    }

    // The process ids in a file, or none while the script is still making or writing it. The line break comes last.
    private static int[] ReadIds(string file)
    {
        try
        {
            string text = File.ReadAllText(file);
            return text.EndsWith('\n') ? [.. text.Trim().Split(' ').Select(int.Parse)] : [];
        }
        catch (IOException)
        {
            return [];
        }
    }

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

    private static ShapePath Icon(TreeViewItem row) => ((StackPanel)row.Header!).Descendants<ShapePath>().Single();

    // The key of the icon a row shows, from the geometry its path has.
    private static string Glyph(TreeViewItem row)
    {
        var data = Icon(row).Data;
        foreach (string key in new[] { "SpinnerIcon", "DotsIcon", "CheckIcon", "CrossIcon", "CircleIcon" })
        {
            if (Application.Current!.TryFindResource(key, out var value) && ReferenceEquals(value, data))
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
