namespace Super.Launcher;

// A whole file as a form.
internal sealed class FileSettingsPage(SettingsPageContext context) : SettingsPage(context)
{
    private SettingsDocument? _document;

    public override void Shown()
    {
        var document = Open(Context.Tab.File, $"{Context.Tab.File} doesn't exist.");
        if (document is not null && document == _document && Form is not null)
        {
            Form.Refresh();
            return;
        }

        _document = document;
        if (document is not null)
        {
            ShowForm(new SettingsForm(Context.Profile, document.Get, (path, value) =>
            {
                if (document.Set(path, value))
                {
                    Context.Files.Edited();
                }
            }, Context.Resources) { Tip = Context.Tab.TipFor }, document.Root);
        }
    }
}
