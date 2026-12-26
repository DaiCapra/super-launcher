using Avalonia.Controls;

namespace Super.Launcher;

// A tab of the Settings view. A new kind of tab is a class implementing this, added to SettingsPages.Kinds; a game
// picks it with "kind" in launcher.json.
internal interface ISettingsPage
{
    Control View { get; }

    // The tab was opened: show what's on disk now, if something else changed it.
    void Shown();

    void Filter(string query);

    // Writes what the page holds back itself (pages saving through SettingsFiles have nothing to add).
    void Flush() { }
}
