using Avalonia.Controls;
using Avalonia.Controls.Documents;

namespace Super.Launcher.Tests;

// Opening a RecordingsView, and finding things in its tree.
internal static class RecordingsPage
{
    // The view alone in a window, loaded for the game.
    public static (Window Window, RecordingsView View) Host(RecordingsGame game)
    {
        var view = new RecordingsView();
        var window = Ui.Show(view, 1000, 640);
        view.Load(game.Paths, game.Profile);
        WindowShots.Settle();
        return (window, view);
    }

    // The same, with the list read from the game's script.
    public static (Window Window, RecordingsView View) HostListed(RecordingsGame game)
    {
        var (window, view) = Host(game);
        view.Shown();
        WaitForList(view);
        return (window, view);
    }

    // The Recordings tab of the main window. Opening it reads the list through the script, which this waits for.
    public static (MainWindow Window, RecordingsView View) OpenTab(RecordingsGame game)
    {
        var window = game.OpenWindow(1100, 680);
        window.RecordingsTab.IsVisible = true;
        window.RecordingsTab.IsChecked = true;
        var view = window.RecordingsView;
        view.Load(game.Paths, game.Profile);
        WaitForList(view);
        return (window, view);
    }

    public static void WaitForList(RecordingsView view) => Wait.For(() => view.Listing.IsCompleted, what: "the list");

    // Waits for a recording to finish and for the list that is read after it.
    public static void WaitForRecording(RecordingsView view)
    {
        Wait.For(() => view.Recording.IsCompleted, 60000, "the recording to finish");
        WaitForList(view);
    }

    // The row at a place in the tree: a kind, then a group in it, then a recording in that.
    public static TreeViewItem Row(this RecordingsView view, int kind, params int[] below)
    {
        var row = (TreeViewItem)view.Tree.Items[kind]!;
        foreach (int index in below)
        {
            row = (TreeViewItem)row.Items[index]!;
        }

        return row;
    }

    // The row of a recording.
    public static TreeViewItem Leaf(this RecordingsView view, string id) => Leaves(view.Tree).Single(row => Header(row) == id);

    public static IEnumerable<TreeViewItem> Rows(this ItemsControl parent) => parent.Items.Cast<TreeViewItem>();

    public static IEnumerable<TreeViewItem> Leaves(TreeView tree) => tree.Rows().SelectMany(kind => kind.Rows()).SelectMany(group => group.Rows());

    public static List<string> AllLeaves(TreeView tree) => [.. Leaves(tree).Select(Header)];

    public static TextBlock Label(TreeViewItem row) => ((StackPanel)row.Header!).Children.OfType<TextBlock>().Single();

    // A row's text, which a search splits into runs.
    public static string Header(TreeViewItem row)
    {
        var label = Label(row);
        return label.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Run>().Select(run => run.Text)) : label.Text ?? "";
    }
}
