using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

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
    public const string Curves = "curves";

    public static readonly Dictionary<string, Func<SettingsPageContext, ISettingsPage>> Kinds = new()
    {
        [File] = context => new FileSettingsPage(context),
        [Overrides] = context => new OverrideSettingsPage(context),
        [Curves] = context => new CurvesPage(context),
    };

    public static ISettingsPage Create(SettingsPageContext context) =>
        Kinds.TryGetValue(context.Tab.ResolvedKind, out var create)
            ? create(context)
            : new MessagePage(context, $"Unknown settings tab kind \"{context.Tab.ResolvedKind}\".");
}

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
            }, _ => false, Context.Resources) { Tip = Context.Tab.TipFor }, document.Root);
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

    // Each field's and group's reset button, with the fields it resets.
    private readonly List<(Button Button, IReadOnlyList<FieldRow> Rows)> _resets = [];
    private OverrideDocument? _overrides;
    private bool _showing;

    public OverrideSettingsPage(SettingsPageContext context) : base(context)
    {
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 4) };
        toolbar.Children.Add(_enabled);
        toolbar.Children.Add(_resetAll);
        toolbar.Children.Add(_count);
        _count.Foreground = Brush("SecondaryTextBrush");
        AddToolbar(toolbar);
        _enabled.Checked += (_, _) => SetEnabled(true);
        _enabled.Unchecked += (_, _) => SetEnabled(false);
        _resetAll.Click += (_, _) =>
        {
            _overrides?.ResetAll();
            ShowReset(Form?.Rows ?? []);
        };
    }

    public override void Shown()
    {
        string truthFile = Context.Tab.Overrides ?? "";
        var truth = Open(truthFile, $"{truthFile}, the file these override, doesn't exist.");
        var file = truth is null ? null : Open(Context.Tab.File, $"{Context.Tab.File} doesn't exist yet.", CreateButton(truth, truthFile));
        if (truth is null || file is null)
        {
            _overrides = null;
            _count.Text = "";
            ShowToolbar();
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

        ShowToolbar();
        if (rebuild)
        {
            var overrides = _overrides;
            var form = new SettingsForm(Context.Profile, overrides.Overrides.Get, (path, value) =>
            {
                overrides.Set(path, value);
                Context.Files.Edited();
                ShowPins();
            }, OverrideDocument.IsBookkeeping, Context.Resources)
            {
                Tip = Context.Tab.TipFor,
                RowAdded = row => AddReset(row.Trailing, "Back to the truth value", [row]),
                GroupAdded = group => AddReset(group.Trailing, "Every field in this group back to the truth file's value.", group.Rows),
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

    // Writes the override file as a copy of truth, for a tab whose file doesn't exist yet.
    private Button CreateButton(SettingsDocument truth, string truthFile)
    {
        var create = new Button { Content = $"Create from {Path.GetFileName(truthFile)}", HorizontalAlignment = HorizontalAlignment.Left };
        create.Click += (_, _) =>
        {
            Context.Files.Add(OverrideDocument.CreateFrom(truth, Context.Files.FullPath(Context.Tab.File)));
            Context.Files.Flush();
            Shown();
        };
        return create;
    }

    // The toolbar as the overrides are: off without them.
    private void ShowToolbar()
    {
        _showing = true;
        _enabled.IsChecked = _overrides?.Enabled == true;
        _showing = false;
        _enabled.IsEnabled = _overrides is not null;
        _resetAll.IsEnabled = _overrides is not null;
    }

    private void SetEnabled(bool enabled)
    {
        if (!_showing && _overrides is not null)
        {
            _overrides.Enabled = enabled;
            Context.Files.Edited();
        }
    }

    // A reset button for a field or a group: it shows while one of rows is pinned, and resets them.
    private void AddReset(Panel trailing, string toolTip, IReadOnlyList<FieldRow> rows)
    {
        var reset = new Button { Content = "↺", Padding = new Thickness(8, 0, 8, 0), MinWidth = 0, ToolTip = toolTip, Visibility = Visibility.Hidden };
        AutomationProperties.SetName(reset, toolTip);
        reset.Click += (_, _) =>
        {
            foreach (var row in rows)
            {
                _overrides?.Reset(row.Path);
            }

            ShowReset(rows);
        };
        trailing.Children.Add(reset);
        _resets.Add((reset, rows));
    }

    // After rows were reset: written soon, and shown.
    private void ShowReset(IEnumerable<FieldRow> rows)
    {
        Context.Files.Edited();
        Form?.Refresh(rows);
        ShowPins();
    }

    private void ShowPins()
    {
        var pinned = _overrides?.Pinned.ToHashSet() ?? [];
        foreach (var row in Form?.Rows ?? [])
        {
            bool on = pinned.Contains(row.Path);
            row.Label.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
            row.Label.Foreground = Brush(on ? "TextBrush" : "SecondaryTextBrush");
        }

        foreach (var group in Form?.Groups ?? [])
        {
            group.Label.FontWeight = group.Rows.Any(row => pinned.Contains(row.Path)) ? FontWeights.Bold : FontWeights.SemiBold;
        }

        foreach (var (reset, rows) in _resets)
        {
            reset.Visibility = rows.Any(row => pinned.Contains(row.Path)) ? Visibility.Visible : Visibility.Hidden;
        }

        _count.Text = pinned.Count == 1 ? "1 override" : $"{pinned.Count} overrides";
    }
}

internal sealed class MessagePage(SettingsPageContext context, string message) : SettingsPage(context)
{
    public override void Shown() => ShowMessage(message);
}
