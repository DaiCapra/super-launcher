using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Super.Launcher;

// Shared layout of the form tabs: an optional toolbar, the note, then the fields or a message.
internal abstract class SettingsPage : ISettingsPage
{
    private readonly DockPanel _view = new();
    private readonly ContentControl _body = new();
    private string _query = "";

    protected SettingsPage(SettingsPageContext context)
    {
        Context = context;
        if (context.Tab.Note is { } note)
        {
            var text = new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4), Foreground = Brush("SecondaryTextBrush") };
            DockPanel.SetDock(text, Dock.Top);
            _view.Children.Add(text);
        }

        _view.Children.Add(new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 8, 0), Focusable = false, IsTabStop = false });
    }

    protected SettingsPageContext Context { get; }

    protected SettingsForm? Form { get; private set; }

    public FrameworkElement View => _view;

    public abstract void Shown();

    public void Filter(string query)
    {
        _query = query;
        Form?.Filter(query);
    }

    protected Brush Brush(string key) => Context.Resources.ThemeBrush(key);

    protected void AddToolbar(FrameworkElement toolbar)
    {
        DockPanel.SetDock(toolbar, Dock.Top);
        _view.Children.Insert(0, toolbar);
    }

    protected void ShowForm(SettingsForm form, JsonObject shape)
    {
        form.Expanded = Form?.Expanded ?? form.Expanded;
        Form = form;
        form.Build(shape);
        form.Filter(_query);
        _body.Content = form.Panel;
    }

    protected void ShowMessage(string message, FrameworkElement? action = null)
    {
        Form = null;
        var panel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), Foreground = Brush("WarningBrush") });
        if (action is not null)
        {
            panel.Children.Add(action);
        }

        _body.Content = panel;
    }

    // The file, or null after showing why it can't be opened: missing (with action under the message, when given) or
    // unreadable.
    protected SettingsDocument? Open(string file, string missing, FrameworkElement? action = null)
    {
        try
        {
            return Context.Files.Open(file);
        }
        catch (FileNotFoundException)
        {
            ShowMessage(missing, action);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            // A file that exists but can't be read is never overwritten.
            ShowMessage($"{file} couldn't be read: {e.Message} Fix the file or restore it from git.");
        }

        return null;
    }
}
