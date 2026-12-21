using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Super.Launcher.Tests;

public sealed class RecordingsTests
{
    private static readonly IReadOnlyList<RecordingEntry> Table = RecordingsGame.Entries(
        ("chop-wood", "tip", "woodcutting", RecordingStatus.Passed),
        ("fell-tree", "tip", "woodcutting", RecordingStatus.NotRun),
        ("fishing", "tip", "water", RecordingStatus.Passed),
        ("intro", "demo", "story", RecordingStatus.Passed),
        ("finale", "demo", "story", RecordingStatus.NotRun),
        ("broken", "demo", "story", RecordingStatus.Failed));

    [AvaloniaFact]
    public void TheTreeHoldsKindsThenGroupsThenRecordingsInOrder()
    {
        using var game = new RecordingsGame();
        var (window, view) = Host(game);
        view.ShowEntries(Table);

        Assert.Equal(["demo (3)", "tip (3)"], Branches(view.Tree));
        var demo = (TreeViewItem)view.Tree.Items[0]!;
        Assert.Equal(["story (3)"], Branches(demo));
        Assert.Equal(["broken", "finale", "intro"], Leaves((TreeViewItem)demo.Items[0]!));
        var tip = (TreeViewItem)view.Tree.Items[1]!;
        Assert.Equal(["water (1)", "woodcutting (2)"], Branches(tip));
        Assert.Equal("6 recordings, 3 passed, 1 failed, 2 not run", view.SummaryText);
        window.Close();
    }

    [AvaloniaFact]
    public void TheStatusFiltersHideRecordingsAndEmptyBranches()
    {
        using var game = new RecordingsGame();
        var (window, view) = Host(game);
        view.ShowEntries(Table);

        Box(view, "Passed").IsChecked = false;
        Box(view, "Not run").IsChecked = false;
        Assert.Equal(["demo (1)"], Branches(view.Tree));
        Assert.Equal(["broken"], AllLeaves(view.Tree));

        Box(view, "Failed").IsChecked = false;
        Assert.Empty(view.Tree.Items);
        Assert.Contains("Nothing matches the filters", view.TreeHintText);
        window.Close();
    }

    [AvaloniaFact]
    public void SearchFindsWordsInTheIdGroupOrKindAndRanksTheIdFirst()
    {
        using var game = new RecordingsGame();
        var (window, view) = Host(game);
        view.ShowEntries(Table);
        var search = Search(view);

        search.Text = "fish";
        Assert.Equal(["fishing"], AllLeaves(view.Tree));
        Assert.Equal("1 of 6 recordings match", view.SummaryText);

        // The group counts too, and every word has to match.
        search.Text = "wood tip";
        Assert.Equal(["chop-wood", "fell-tree"], AllLeaves(view.Tree));
        search.Text = "story fin";
        Assert.Equal(["finale"], AllLeaves(view.Tree));

        search.Text = "zzz";
        Assert.Empty(view.Tree.Items);
        Assert.Contains("Nothing matches \"zzz\"", view.TreeHintText);

        // Best score first inside a group: "in" starts "intro" and sits mid-word in "finale".
        search.Text = "in";
        Assert.Equal(["intro", "finale"], AllLeaves(view.Tree).Where(id => id is "intro" or "finale"));

        search.Text = "";
        Assert.Equal(6, AllLeaves(view.Tree).Count);
        window.Close();
    }

    [AvaloniaFact]
    public void SearchHighlightsTheLettersItMatched()
    {
        using var game = new RecordingsGame();
        var (window, view) = Host(game);
        view.ShowEntries(Table);
        Search(view).Text = "fsh";

        var label = ((StackPanel)view.Tree.Items.Cast<TreeViewItem>().SelectMany(kind => kind.Items.Cast<TreeViewItem>())
            .SelectMany(group => group.Items.Cast<TreeViewItem>()).Single().Header!).Children.OfType<TextBlock>().Single();
        var runs = label.Inlines!.OfType<Run>().ToList();
        Assert.Equal("fishing", string.Concat(runs.Select(run => run.Text)));
        Assert.Equal("fsh", string.Concat(runs.Where(run => run.FontWeight == global::Avalonia.Media.FontWeight.Bold).Select(run => run.Text)));
        window.Close();
    }

    [AvaloniaFact]
    public void ThePickedRowAndFoldedBranchesSurviveARefresh()
    {
        using var game = new RecordingsGame();
        var (window, view) = Host(game);
        view.ShowEntries(Table);
        var tip = (TreeViewItem)view.Tree.Items[1]!;
        var water = (TreeViewItem)tip.Items[0]!;
        var wood = (TreeViewItem)tip.Items[1]!;
        wood.IsExpanded = false;
        var fishing = (TreeViewItem)water.Items[0]!;
        view.Tree.SelectedItem = fishing;
        Assert.Equal("fishing", view.TitleText);

        // The list comes again as new objects, one recording changed.
        view.ShowEntries(RecordingsGame.Entries(
            ("chop-wood", "tip", "woodcutting", RecordingStatus.Failed),
            ("fell-tree", "tip", "woodcutting", RecordingStatus.NotRun),
            ("fishing", "tip", "water", RecordingStatus.Failed),
            ("intro", "demo", "story", RecordingStatus.Passed)));

        var picked = (TreeViewItem)view.Tree.SelectedItem!;
        Assert.Equal("fishing", Header(picked));
        Assert.Equal("fishing", view.TitleText);
        var newTip = (TreeViewItem)view.Tree.Items[1]!;
        Assert.False(((TreeViewItem)newTip.Items[1]!).IsExpanded, "the folded group stays folded");
        Assert.True(((TreeViewItem)newTip.Items[0]!).IsExpanded);

        // A picked group stays picked too.
        view.Tree.SelectedItem = ((TreeViewItem)newTip.Items[1]!);
        view.ShowEntries(Table);
        Assert.Equal("woodcutting", view.TitleText);
        Assert.Equal("2 recordings", view.MetaText);
        window.Close();
    }

    [AvaloniaFact]
    public void AFilterThatHidesThePickedRecordingClearsThePick()
    {
        using var game = new RecordingsGame();
        var (window, view) = Host(game);
        view.ShowEntries(Table);
        var tip = (TreeViewItem)view.Tree.Items[1]!;
        view.Tree.SelectedItem = ((TreeViewItem)((TreeViewItem)tip.Items[0]!).Items[0]!);
        Assert.Equal("fishing", view.TitleText);

        Box(view, "Passed").IsChecked = false;

        Assert.Null(view.Tree.SelectedItem);
        Assert.Equal("Recordings", view.TitleText);
        window.Close();
    }

    [AvaloniaFact]
    public void CtrlFFocusesTheSearchAndEscClearsIt()
    {
        using var game = new RecordingsGame();
        var (window, view) = Host(game);
        view.ShowEntries(Table);

        Assert.True(((TreeViewItem)view.Tree.Items[0]!).Focus());
        window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, "f");
        Assert.True(Search(view).IsFocused);

        Search(view).Text = "fish";
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.Equal("", Search(view).Text);
        Assert.Equal(6, AllLeaves(view.Tree).Count);

        // Enter picks the first match.
        Search(view).Text = "fish";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Assert.Equal("fishing", view.TitleText);
        window.Close();
    }

    [AvaloniaFact]
    public void TheContextMenuFitsWhatIsPicked()
    {
        using var game = new RecordingsGame();
        var (window, view) = Host(game);
        view.ShowEntries(Table);
        var tip = (TreeViewItem)view.Tree.Items[1]!;
        var group = (TreeViewItem)tip.Items[1]!;
        view.Tree.SelectedItem = group;
        WindowShots.Settle();

        var menu = view.Tree.ContextMenu!;
        Request(view);
        WindowShots.Settle();
        Assert.True(menu.Items.Count > 0, $"items={menu.Items.Count} open={menu.IsOpen} picked={view.TitleText}");
        Assert.Contains(menu.Items.OfType<MenuItem>(), item => (string?)item.Header == "Record 2 recordings");
        menu.Close();

        view.Tree.SelectedItem = ((TreeViewItem)group.Items[0]!);
        Request(view);
        WindowShots.Settle();
        var headers = menu.Items.OfType<MenuItem>().Select(item => (string?)item.Header).ToList();
        Assert.Contains("Play", headers);
        Assert.Contains("Record", headers);
        Assert.Contains("Open code", headers);
        // No video yet: Play and Open are off, Record is on.
        Assert.False(menu.Items.OfType<MenuItem>().First(item => (string?)item.Header == "Play").IsEnabled);
        Assert.True(menu.Items.OfType<MenuItem>().First(item => (string?)item.Header == "Record").IsEnabled);
        menu.Close();
        window.Close();
    }

    [AvaloniaFact]
    public void TheVideoAndLogTabsSwitchThePane()
    {
        using var game = new RecordingsGame();
        var (window, view) = Host(game);
        var log = view.GetVisualDescendants().OfType<LogPanel>().Single();
        var videoTab = view.GetVisualDescendants().OfType<RadioButton>().Single(tab => tab.Content as string == "Video");
        var logTab = view.GetVisualDescendants().OfType<RadioButton>().Single(tab => tab.Content as string == "Log");
        Assert.False(log.IsVisible);

        logTab.IsChecked = true;
        Assert.True(log.IsVisible);
        Assert.False(view.Player.IsEffectivelyVisible);

        videoTab.IsChecked = true;
        Assert.False(log.IsVisible);
        Assert.True(view.Player.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void DrawsTheListAndItsStates()
    {
        using var game = new RecordingsGame();
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window, 1100, 680);
        window.RecordingsTab.IsVisible = true;
        window.RecordingsTab.IsChecked = true;
        var view = window.RecordingsView;
        view.Load(game.Paths, game.Profile);
        // Opening the tab reads the list through the script; what the shots show is the table, so let that finish first.
        WaitFor(() => view.Listing.IsCompleted, what: "the list");
        view.ShowEntries(Table);
        WindowShots.Save(window, "recordings-list");

        var broken = (TreeViewItem)((TreeViewItem)((TreeViewItem)view.Tree.Items[0]!).Items[0]!).Items[0]!;
        view.Tree.SelectedItem = broken;
        WindowShots.Save(window, "recordings-failed-pick");

        // The tree focused: the picked row takes the accent.
        broken.Focus();
        WindowShots.Save(window, "recordings-focused-pick");

        Search(view).Text = "fsh";
        WindowShots.Save(window, "recordings-search");
        Search(view).Text = "";

        view.Tree.SelectedItem = ((TreeViewItem)((TreeViewItem)((TreeViewItem)view.Tree.Items[1]!).Items[0]!).Items[0]!);
        Request(view);
        WindowShots.Save(window, "recordings-menu");
        view.Tree.ContextMenu!.Close();
        window.Close();
    }

    // Asks for the context menu as the menu key does, which opens it for what is picked.
    private static void Request(RecordingsView view)
    {
        view.Tree.RaiseEvent(new ContextRequestedEventArgs { RoutedEvent = Control.ContextRequestedEvent });
        WindowShots.Settle();
    }

    // The view alone in a window, loaded for the game.
    internal static (Window Window, RecordingsView View) Host(RecordingsGame game)
    {
        var view = new RecordingsView();
        var window = new Window { Content = view, Width = 1000, Height = 640 };
        window.Show();
        view.Load(game.Paths, game.Profile);
        WindowShots.Settle();
        return (window, view);
    }

    internal static void WaitFor(Func<bool> condition, int milliseconds = 15000, string? what = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.ElapsedMilliseconds < milliseconds, "Timed out waiting for " + (what ?? "the condition"));
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
    }

    // The same, yielding to the UI thread's loop so its timers run too (DispatcherTimer needs that).
    internal static async Task WaitForAsync(Func<bool> condition, int milliseconds = 15000, string? what = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.ElapsedMilliseconds < milliseconds, "Timed out waiting for " + (what ?? "the condition"));
            await Task.Delay(10);
        }
    }

    internal static TextBox Search(RecordingsView view) => view.GetVisualDescendants().OfType<TextBox>().First(box => box.PlaceholderText == "Search recordings");

    internal static Button ButtonNamed(RecordingsView view, string text) =>
        view.GetVisualDescendants().OfType<Button>().First(button => button.Content as string == text);

    internal static CheckBox Box(RecordingsView view, string text) =>
        view.GetVisualDescendants().OfType<CheckBox>().First(box => box.Content as string == text);

    internal static string LabelText(TextBlock text) =>
        text.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Run>().Select(run => run.Text)) : text.Text ?? "";

    private static List<string> Branches(ItemsControl parent) =>
        [.. parent.Items.Cast<TreeViewItem>().Select(item => Header(item))];

    private static List<string> Leaves(TreeViewItem group) => [.. group.Items.Cast<TreeViewItem>().Select(item => Header(item))];

    internal static List<string> AllLeaves(TreeView tree) => [.. tree.Items.Cast<TreeViewItem>().SelectMany(kind => kind.Items.Cast<TreeViewItem>())
        .SelectMany(group => group.Items.Cast<TreeViewItem>()).Select(item => Header(item))];

    private static string Header(TreeViewItem item) => LabelText(((StackPanel)item.Header!).Children.OfType<TextBlock>().Single());
}
