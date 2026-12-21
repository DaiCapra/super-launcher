using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.VisualTree;

namespace Super.Launcher.Tests;

// Finding things in a RecordingsView, for the tests that look at its tree and buttons.
internal static class RecordingsPage
{
    // The view alone in a window, loaded for the game.
    public static (Window Window, RecordingsView View) Host(RecordingsGame game)
    {
        var view = new RecordingsView();
        var window = new Window { Content = view, Width = 1000, Height = 640 };
        window.Show();
        view.Load(game.Paths, game.Profile);
        WindowShots.Settle();
        return (window, view);
    }

    public static Button ButtonNamed(RecordingsView view, string text) =>
        view.GetVisualDescendants().OfType<Button>().First(button => button.Content as string == text);

    public static string LabelText(TextBlock text) =>
        text.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Run>().Select(run => run.Text)) : text.Text ?? "";

    public static string Header(TreeViewItem item) => LabelText(((StackPanel)item.Header!).Children.OfType<TextBlock>().Single());

    public static List<string> AllLeaves(TreeView tree) => [.. tree.Items.Cast<TreeViewItem>().SelectMany(kind => kind.Items.Cast<TreeViewItem>())
        .SelectMany(group => group.Items.Cast<TreeViewItem>()).Select(item => Header(item))];
}
