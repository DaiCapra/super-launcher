using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;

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
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries(Table);

        Assert.Equal(["demo (3)", "tip (3)"], Headers(view.Tree));
        Assert.Equal(["story (3)"], Headers(view.Row(0)));
        Assert.Equal(["broken", "finale", "intro"], Headers(view.Row(0, 0)));
        Assert.Equal(["water (1)", "woodcutting (2)"], Headers(view.Row(1)));
        Assert.Equal("6 recordings, 3 passed, 1 failed, 2 not run", view.SummaryText);
        window.Close();
    }

    [AvaloniaFact]
    public void TheStatusFiltersHideRecordingsAndEmptyBranches()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries(Table);

        view.WithText<CheckBox>("Passed").IsChecked = false;
        view.WithText<CheckBox>("Not run").IsChecked = false;
        Assert.Equal(["demo (1)"], Headers(view.Tree));
        Assert.Equal(["broken"], RecordingsPage.AllLeaves(view.Tree));

        view.WithText<CheckBox>("Failed").IsChecked = false;
        Assert.Empty(view.Tree.Items);
        Assert.Contains("Nothing matches the filters", view.TreeHintText);
        window.Close();
    }

    [AvaloniaFact]
    public void SearchFindsWordsInTheIdGroupOrKindAndRanksTheIdFirst()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries(Table);
        var search = Search(view);

        search.Text = "fish";
        Assert.Equal(["fishing"], RecordingsPage.AllLeaves(view.Tree));
        Assert.Equal("1 of 6 recordings match", view.SummaryText);

        // The group counts too, and every word has to match.
        search.Text = "wood tip";
        Assert.Equal(["chop-wood", "fell-tree"], RecordingsPage.AllLeaves(view.Tree));
        search.Text = "story fin";
        Assert.Equal(["finale"], RecordingsPage.AllLeaves(view.Tree));

        search.Text = "zzz";
        Assert.Empty(view.Tree.Items);
        Assert.Contains("Nothing matches \"zzz\"", view.TreeHintText);

        // Best score first inside a group: "in" starts "intro" and sits mid-word in "finale".
        search.Text = "in";
        Assert.Equal(["intro", "finale"], RecordingsPage.AllLeaves(view.Tree).Where(id => id is "intro" or "finale"));

        search.Text = "";
        Assert.Equal(6, RecordingsPage.AllLeaves(view.Tree).Count);
        window.Close();
    }

    [AvaloniaFact]
    public void SearchHighlightsTheLettersItMatched()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries(Table);
        Search(view).Text = "fsh";

        var row = RecordingsPage.Leaves(view.Tree).Single();
        var runs = RecordingsPage.Label(row).Inlines!.OfType<Run>().ToList();
        Assert.Equal("fishing", string.Concat(runs.Select(run => run.Text)));
        Assert.Equal("fsh", string.Concat(runs.Where(run => run.FontWeight == FontWeight.Bold).Select(run => run.Text)));
        window.Close();
    }

    [AvaloniaFact]
    public void ThePickedRowAndFoldedBranchesSurviveARefresh()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries(Table);
        view.Row(1, 1).IsExpanded = false;
        view.Tree.SelectedItem = view.Leaf("fishing");
        Assert.Equal("fishing", view.TitleText);

        // The list comes again as new objects, one recording changed.
        view.ShowEntries(RecordingsGame.Entries(
            ("chop-wood", "tip", "woodcutting", RecordingStatus.Failed),
            ("fell-tree", "tip", "woodcutting", RecordingStatus.NotRun),
            ("fishing", "tip", "water", RecordingStatus.Failed),
            ("intro", "demo", "story", RecordingStatus.Passed)));

        var picked = (TreeViewItem)view.Tree.SelectedItem!;
        Assert.Equal("fishing", RecordingsPage.Header(picked));
        Assert.Equal("fishing", view.TitleText);
        Assert.False(view.Row(1, 1).IsExpanded, "the folded group stays folded");
        Assert.True(view.Row(1, 0).IsExpanded);

        // A picked group stays picked too.
        view.Tree.SelectedItem = view.Row(1, 1);
        view.ShowEntries(Table);
        Assert.Equal("woodcutting", view.TitleText);
        Assert.Equal("2 recordings", view.MetaText);
        window.Close();
    }

    [AvaloniaFact]
    public void AFilterThatHidesThePickedRecordingClearsThePick()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries(Table);
        view.Tree.SelectedItem = view.Leaf("fishing");
        Assert.Equal("fishing", view.TitleText);

        view.WithText<CheckBox>("Passed").IsChecked = false;

        Assert.Null(view.Tree.SelectedItem);
        Assert.Equal("Recordings", view.TitleText);
        window.Close();
    }

    [AvaloniaFact]
    public void CtrlFFocusesTheSearchAndEscClearsIt()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries(Table);

        Assert.True(view.Row(0).Focus());
        window.KeyPressQwerty(PhysicalKey.F, WindowShots.CommandKey);
        Assert.True(Search(view).IsFocused);

        Search(view).Text = "fish";
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal("", Search(view).Text);
        Assert.Equal(6, RecordingsPage.AllLeaves(view.Tree).Count);

        // Enter picks the first match.
        Search(view).Text = "fish";
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal("fishing", view.TitleText);
        window.Close();
    }

    [AvaloniaFact]
    public void TheContextMenuFitsWhatIsPicked()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries(Table);
        view.Tree.SelectedItem = view.Row(1, 1);
        WindowShots.Settle();

        var menu = view.Tree.ContextMenu!;
        Request(view);
        Assert.True(menu.Items.Count > 0, $"items={menu.Items.Count} open={menu.IsOpen} picked={view.TitleText}");
        Assert.Contains(menu.Items.OfType<MenuItem>(), item => (string?)item.Header == "Record 2 recordings");
        menu.Close();

        view.Tree.SelectedItem = view.Row(1, 1, 0);
        Request(view);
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
        var (window, view) = RecordingsPage.Host(game);
        var log = view.Descendants<LogPanel>().Single();
        var videoTab = view.Descendants<RadioButton>().Single(tab => tab.Content as string == "Video");
        var logTab = view.Descendants<RadioButton>().Single(tab => tab.Content as string == "Log");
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
        // Opening the tab reads the list through the script; what the shots show is the table.
        var (window, view) = RecordingsPage.OpenTab(game);
        view.ShowEntries(Table);
        WindowShots.Save(window, "recordings-list");

        var broken = view.Leaf("broken");
        view.Tree.SelectedItem = broken;
        WindowShots.Save(window, "recordings-failed-pick");

        // The tree focused: the picked row takes the accent.
        broken.Focus();
        WindowShots.Save(window, "recordings-focused-pick");

        Search(view).Text = "fsh";
        WindowShots.Save(window, "recordings-search");
        Search(view).Text = "";

        view.Tree.SelectedItem = view.Leaf("fishing");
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

    private static TextBox Search(RecordingsView view) => view.Descendants<TextBox>().First(box => box.PlaceholderText == "Search recordings");

    private static List<string> Headers(ItemsControl parent) => [.. parent.Rows().Select(RecordingsPage.Header)];
}
