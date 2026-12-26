namespace Super.Launcher;

// A page that only says something, such as why the tab has no editor.
internal sealed class MessagePage(SettingsPageContext context, string message) : SettingsPage(context)
{
    public override void Shown() => ShowMessage(message);
}
