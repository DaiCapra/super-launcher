using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Super.Launcher;

// What a page is made from: its tab, the game's settings profile, the open files and where to look up brushes.
internal sealed record SettingsPageContext(SettingsTabProfile Tab, SettingsProfile Profile, SettingsFiles Files, Control Resources)
{
    // Puts the tab's note, if it has one, at the top of its page.
    public void AddNote(DockPanel view)
    {
        if (Tab.Note is { } note)
        {
            var text = Message(note, "SecondaryTextBrush", new Thickness(0, 8, 0, 4));
            DockPanel.SetDock(text, Dock.Top);
            view.Children.Add(text);
        }
    }

    // A line of text for the user, as long as it needs to be, in the theme's brush.
    public TextBlock Message(string text, string brush, Thickness margin) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = margin, Foreground = Resources.ThemeBrush(brush) };
}
