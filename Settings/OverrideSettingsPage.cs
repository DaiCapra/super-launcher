using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Super.Launcher;

// Sparrow's Dev tab: overrides on top of a truth file. A field set unlike truth is pinned (bold, with a reset button);
// only pinned fields reach the game. A group with a pinned field is bold too, and its reset button resets them all.
internal sealed class OverrideSettingsPage : SettingsPage
{
    private readonly CheckBox _enabled = new() { Content = "Enabled", Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _resetAll = new() { Content = "Reset all" };
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };

    // Each field's and group's reset button, with the fields it resets.
    private readonly List<(Button Button, IReadOnlyList<FieldRow> Rows)> _resets = [];
    private OverrideDocument? _overrides;
    private bool _showing;

    public OverrideSettingsPage(SettingsPageContext context) : base(context)
    {
        ToolTip.SetTip(_enabled, "Off, the game ignores every override.");
        ToolTip.SetTip(_resetAll, "Every field back to the truth file's value.");
        _count.Foreground = context.Resources.ThemeBrush("SecondaryTextBrush");
        AddToolbar(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 4), Children = { _enabled, _resetAll, _count } });
        _enabled.IsCheckedChanged += (_, _) => SetEnabled(_enabled.IsChecked == true);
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
            }, Context.Resources)
            {
                Ignored = OverrideDocument.IsBookkeeping,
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
        // Hidden but keeping its space, so the rows don't shift when a field is pinned.
        var reset = new Button { Content = "↺", Padding = new Thickness(8, 0, 8, 0), MinWidth = 0, Opacity = 0, IsHitTestVisible = false };
        ToolTip.SetTip(reset, toolTip);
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
        bool AnyPinned(IEnumerable<FieldRow> rows) => rows.Any(row => pinned.Contains(row.Path));
        var text = Context.Resources.ThemeBrush("TextBrush");
        var secondary = Context.Resources.ThemeBrush("SecondaryTextBrush");
        foreach (var row in Form?.Rows ?? [])
        {
            bool on = pinned.Contains(row.Path);
            row.Label.FontWeight = on ? FontWeight.Bold : FontWeight.Normal;
            row.Label.Foreground = on ? text : secondary;
        }

        foreach (var group in Form?.Groups ?? [])
        {
            group.Label.FontWeight = AnyPinned(group.Rows) ? FontWeight.Bold : FontWeight.SemiBold;
        }

        foreach (var (reset, rows) in _resets)
        {
            bool show = AnyPinned(rows);
            reset.Opacity = show ? 1 : 0;
            reset.IsHitTestVisible = show;
        }

        _count.Text = pinned.Count == 1 ? "1 override" : $"{pinned.Count} overrides";
    }
}
