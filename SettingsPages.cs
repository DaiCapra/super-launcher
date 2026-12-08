using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Super.Launcher;

// A tab of the Settings view. A new kind of tab is a class implementing this, added to SettingsPages.Kinds; a game
// picks it with "kind" in launcher.json.
internal interface ISettingsPage
{
    FrameworkElement View { get; }

    // The tab was opened: show what's on disk now, if something else changed it.
    void Shown();

    void Filter(string query);
}

internal sealed record SettingsPageContext(SettingsTabProfile Tab, SettingsProfile Profile, SettingsFiles Files, FrameworkElement Resources);

internal static class SettingsPages
{
    public const string File = "file";
    public const string Overrides = "overrides";

    public static readonly Dictionary<string, Func<SettingsPageContext, ISettingsPage>> Kinds = new()
    {
        [File] = context => new FileSettingsPage(context),
        [Overrides] = context => new OverrideSettingsPage(context),
    };

    public static ISettingsPage Create(SettingsPageContext context) =>
        Kinds.TryGetValue(context.Tab.ResolvedKind, out var create)
            ? create(context)
            : new MessagePage(context, $"Unknown settings tab kind \"{context.Tab.ResolvedKind}\".");
}

// The open settings files, shared by the tabs so one tab sees another's edits. Edits are written once they've been
// idle for a moment, like Sparrow's settings window.
internal sealed class SettingsFiles
{
    private readonly string _root;
    private readonly Dictionary<string, SettingsDocument> _open = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _save;

    public SettingsFiles(string root, Dispatcher dispatcher)
    {
        _root = root;
        _save = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, (_, _) => Flush(), dispatcher);
        _save.Stop();
    }

    // A file couldn't be written, with the message.
    public event Action<string>? Failed;

    public string FullPath(string file) => Path.GetFullPath(Path.Combine(_root, file));

    // The open document for file, read again when it changed on disk with no edits pending. Throws when it can't be
    // read; a missing file is FileNotFoundException.
    public SettingsDocument Open(string file)
    {
        string path = FullPath(file);
        if (_open.TryGetValue(path, out var open) && !(open.ChangedOnDisk && !open.Dirty))
        {
            return open;
        }

        if (!System.IO.File.Exists(path))
        {
            throw new FileNotFoundException($"{file} doesn't exist.", path);
        }

        var document = SettingsDocument.Load(path);
        _open[path] = document;
        return document;
    }

    public void Add(SettingsDocument document)
    {
        _open[document.Path] = document;
        Edited();
    }

    public void Edited()
    {
        _save.Stop();
        _save.Start();
    }

    public void Flush()
    {
        _save.Stop();
        foreach (var document in _open.Values.Where(document => document.Dirty))
        {
            try
            {
                document.Save();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Failed?.Invoke($"Couldn't save {document.Path}: {e.Message}");
            }
        }
    }
}

// Shared layout: an optional toolbar, the note, then the fields or a message.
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
            var text = new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4),
                Foreground = (Brush)context.Resources.FindResource("SecondaryTextBrush") };
            DockPanel.SetDock(text, Dock.Top);
            _view.Children.Add(text);
        }

        _view.Children.Add(new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 8, 0) });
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
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
            Foreground = (Brush)Context.Resources.FindResource("WarningBrush") });
        if (action is not null)
        {
            panel.Children.Add(action);
        }

        _body.Content = panel;
    }

    // The file, or null after showing why it can't be opened.
    protected SettingsDocument? TryOpen(string file)
    {
        try
        {
            return Context.Files.Open(file);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            // A file that exists but can't be read is never overwritten.
            ShowMessage($"{file} couldn't be read: {e.Message} Fix the file or restore it from git.");
            throw new SettingsPageStopped();
        }
    }

    protected sealed class SettingsPageStopped : Exception;
}

// A whole file as a form.
internal sealed class FileSettingsPage(SettingsPageContext context) : SettingsPage(context)
{
    private SettingsDocument? _document;

    public override void Shown()
    {
        try
        {
            var document = TryOpen(Context.Tab.File);
            if (document is null)
            {
                _document = null;
                ShowMessage($"{Context.Tab.File} doesn't exist.");
                return;
            }

            if (document == _document && Form is not null)
            {
                Form.Refresh();
                return;
            }

            _document = document;
            ShowForm(new SettingsForm(Context.Profile, document.Get, (path, value) =>
            {
                if (document.Set(path, value))
                {
                    Context.Files.Edited();
                }
            }, _ => false, Context.Resources), document.Root);
        }
        catch (SettingsPageStopped)
        {
            _document = null;
        }
    }
}

// Sparrow's Dev tab: overrides on top of a truth file. A field set unlike truth is pinned (bold, with a reset button);
// only pinned fields reach the game. A group with a pinned field is bold too, and its reset button resets them all.
internal sealed class OverrideSettingsPage : SettingsPage
{
    private readonly CheckBox _enabled = new() { Content = "Enabled", Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center,
        ToolTip = "Off, the game ignores every override." };
    private readonly Button _resetAll = new() { Content = "Reset all", ToolTip = "Every field back to the truth file's value." };
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
    private readonly Dictionary<string, Button> _resets = [];
    private OverrideDocument? _overrides;
    private bool _showing;

    public OverrideSettingsPage(SettingsPageContext context) : base(context)
    {
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 4) };
        toolbar.Children.Add(_enabled);
        toolbar.Children.Add(_resetAll);
        toolbar.Children.Add(_count);
        _count.Foreground = (Brush)context.Resources.FindResource("SecondaryTextBrush");
        AddToolbar(toolbar);
        _enabled.Checked += (_, _) => SetEnabled(true);
        _enabled.Unchecked += (_, _) => SetEnabled(false);
        _resetAll.Click += (_, _) =>
        {
            _overrides?.ResetAll();
            Edited();
            Form?.Refresh();
            ShowPins();
        };
    }

    public override void Shown()
    {
        string truthFile = Context.Tab.Overrides ?? "";
        try
        {
            var truth = TryOpen(truthFile);
            if (truth is null)
            {
                Show(null, $"{truthFile}, the file these override, doesn't exist.");
                return;
            }

            var file = TryOpen(Context.Tab.File);
            if (file is null)
            {
                var create = new Button { Content = $"Create from {Path.GetFileName(truthFile)}", HorizontalAlignment = HorizontalAlignment.Left };
                create.Click += (_, _) =>
                {
                    Context.Files.Add(OverrideDocument.CreateFrom(truth, Context.Files.FullPath(Context.Tab.File)));
                    Context.Files.Flush();
                    Shown();
                };
                Show(null, $"{Context.Tab.File} doesn't exist yet.", create);
                return;
            }

            bool rebuild = _overrides is null || _overrides.Overrides != file || _overrides.Truth != truth || Form is null;
            if (rebuild)
            {
                _overrides = new OverrideDocument(file, truth, Context.Profile.IsHidden);
            }

            // Truth may have changed since this tab last showed, on its own tab or on disk.
            if (_overrides!.SyncUnpinned())
            {
                Context.Files.Edited();
            }

            Show(_overrides, null);
            if (rebuild)
            {
                var overrides = _overrides;
                var form = new SettingsForm(Context.Profile, overrides.Overrides.Get, (path, value) =>
                {
                    overrides.Set(path, value);
                    Edited();
                    ShowPins();
                }, OverrideDocument.IsBookkeeping, Context.Resources)
                {
                    RowAdded = row => AddReset(row.Path, row.Trailing, "Back to the truth value", () => [row]),
                    GroupAdded = group => AddReset(group.Path, group.Trailing, "Every field in this group back to the truth file's value.", () => group.Rows),
                };
                _resets.Clear();
                ShowForm(form, truth.Root);
            }
            else
            {
                Form!.Refresh();
            }

            ShowPins();
        }
        catch (SettingsPageStopped)
        {
            Show(null, null);
        }
    }

    private void Show(OverrideDocument? overrides, string? message, FrameworkElement? action = null)
    {
        _showing = true;
        _enabled.IsChecked = overrides?.Enabled == true;
        _showing = false;
        _enabled.IsEnabled = overrides is not null;
        _resetAll.IsEnabled = overrides is not null;
        if (overrides is null)
        {
            _overrides = null;
            _count.Text = "";
        }

        if (message is not null)
        {
            ShowMessage(message, action);
        }
    }

    private void SetEnabled(bool enabled)
    {
        if (!_showing && _overrides is not null)
        {
            _overrides.Enabled = enabled;
            Edited();
        }
    }

    // A reset button for a field (path) or a group: it shows while one of rows is pinned, and resets them.
    private void AddReset(string path, Panel trailing, string toolTip, Func<IReadOnlyList<FieldRow>> rows)
    {
        var reset = new Button { Content = "↺", Padding = new Thickness(8, 0, 8, 0), MinWidth = 0, ToolTip = toolTip, Visibility = Visibility.Hidden };
        reset.Click += (_, _) =>
        {
            foreach (var row in rows())
            {
                _overrides?.Reset(row.Path);
            }

            Edited();
            Form?.Refresh(rows());
            ShowPins();
        };
        trailing.Children.Add(reset);
        _resets[path] = reset;
    }

    private void ShowPins()
    {
        var pinned = _overrides?.Pinned.ToHashSet() ?? [];
        foreach (var row in Form?.Rows ?? [])
        {
            bool on = pinned.Contains(row.Path);
            row.Label.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
            row.Label.Foreground = (Brush)Context.Resources.FindResource(on ? "TextBrush" : "SecondaryTextBrush");
            ShowReset(row.Path, on);
        }

        foreach (var group in Form?.Groups ?? [])
        {
            bool on = group.Rows.Any(row => pinned.Contains(row.Path));
            group.Label.FontWeight = on ? FontWeights.Bold : FontWeights.SemiBold;
            ShowReset(group.Path, on);
        }

        _count.Text = pinned.Count == 1 ? "1 override" : $"{pinned.Count} overrides";
    }

    private void ShowReset(string path, bool pinned)
    {
        if (_resets.TryGetValue(path, out var reset))
        {
            reset.Visibility = pinned ? Visibility.Visible : Visibility.Hidden;
        }
    }

    private void Edited() => Context.Files.Edited();
}

internal sealed class MessagePage : SettingsPage
{
    private readonly string _message;

    public MessagePage(SettingsPageContext context, string message) : base(context) => _message = message;

    public override void Shown() => ShowMessage(_message);
}
