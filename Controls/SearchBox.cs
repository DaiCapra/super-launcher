using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Super.Launcher;

// A text box with a × at its end that shows while there is text, clears it and gives the box the focus back.
internal sealed class SearchBox : Grid
{
    // name is what a screen reader calls the box.
    public SearchBox(string name)
    {
        AutomationProperties.SetName(Box, name);
        ToolTip.SetTip(Clear, "Clear search");
        AutomationProperties.SetName(Clear, "Clear search");
        Clear.Click += (_, _) =>
        {
            Box.Focus();
            Box.Clear();
        };
        Box.WhenTextChanges(() =>
        {
            Clear.IsVisible = Text.Length != 0;
            Changed?.Invoke();
        });
        Children.Add(Box);
        Children.Add(Clear);
    }

    // The text changed, typed or set.
    public event Action? Changed;

    // The right padding keeps the text clear of the ×.
    public TextBox Box { get; } = new() { Padding = new Thickness(6, 5, 31, 5) };

    public Button Clear { get; } = new()
    {
        Content = "×",
        Width = 24,
        Height = 24,
        Padding = new Thickness(0),
        Background = Brushes.Transparent,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 2, 0),
        IsVisible = false,
    };

    public string Text => Box.Text ?? "";
}
