using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Super.Launcher.Tests;

// Draws the theme's controls in each state, to PNGs (see WindowShots), and checks what the states set.
public sealed class StateShotTests
{
    [AvaloniaFact]
    public void DrawsControlsInTheirStates()
    {
        var sheet = new Sheet();
        sheet.Window.Show();
        WindowShots.Save(sheet.Window, "states-rest");

        WindowShots.Hover(sheet.Window, sheet.Normal);
        WindowShots.Save(sheet.Window, "states-hover-button");
        Assert.Equal(Color.Parse("#FF464A51"), ((ISolidColorBrush)Face(sheet.Normal).Background!).Color);

        WindowShots.Hover(sheet.Window, sheet.Accent);
        Assert.Equal(Color.Parse("#FF5A80B6"), ((ISolidColorBrush)Face(sheet.Accent).Background!).Color);
        WindowShots.Save(sheet.Window, "states-hover-accent");

        var point = WindowShots.Hover(sheet.Window, sheet.Accent);
        sheet.Window.MouseDown(point, MouseButton.Left);
        WindowShots.Settle();
        Assert.Equal(Color.Parse("#FF3E5F8F"), ((ISolidColorBrush)Face(sheet.Accent).Background!).Color);
        WindowShots.Save(sheet.Window, "states-pressed-accent");
        sheet.Window.MouseUp(point, MouseButton.Left);

        WindowShots.Hover(sheet.Window, sheet.Tab2);
        WindowShots.Save(sheet.Window, "states-hover-tab");
        WindowShots.Hover(sheet.Window, sheet.TextBox);
        Assert.Equal(Color.Parse("#FFB5B8C0"), ((ISolidColorBrush)Part<Border>(sheet.TextBox, "Bd").BorderBrush!).Color);
        WindowShots.Hover(sheet.Window, sheet.Check);
        Assert.Equal(Color.Parse("#FFB5B8C0"), ((ISolidColorBrush)Part<Border>(sheet.Check, "Box").BorderBrush!).Color);
        sheet.Combo.IsDropDownOpen = true;
        WindowShots.Settle();
        WindowShots.Save(sheet.Window, "states-combo-open");
        sheet.Combo.IsDropDownOpen = false;

        sheet.Menu.Open(sheet.MenuHost);
        WindowShots.Settle();
        WindowShots.Save(sheet.Window, "states-menu-open");
        var open = (MenuItem)sheet.Menu.Items[0]!;
        WindowShots.Hover(sheet.Window, open);
        Assert.Equal(Color.Parse("#FF464A51"), ((ISolidColorBrush)Part<Border>(open, "Bd").Background!).Color);
        WindowShots.Save(sheet.Window, "states-menu-hover");
        sheet.Menu.Close();

        sheet.Window.Close();
    }

    [AvaloniaFact]
    public void TheCloseButtonTurnsRedOnHover()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);

        WindowShots.Hover(window, window.CloseWindowButton);
        Assert.Equal(Color.Parse("#FFE81123"), ((ISolidColorBrush)Part<Border>(window.CloseWindowButton, "CaptionBd").Background!).Color);
        WindowShots.Save(window, "states-hover-close");
        WindowShots.Hover(window, window.MinimizeButton);
        Assert.Equal(Color.Parse("#FF3F4249"), ((ISolidColorBrush)Part<Border>(window.MinimizeButton, "CaptionBd").Background!).Color);
        WindowShots.Hover(window, window.OptionsTab);
        Assert.Equal(Color.Parse("#FFEEEEF2"), ((ISolidColorBrush)window.OptionsTab.Foreground!).Color);
        window.Close();
    }

    [AvaloniaFact]
    public void TheFilledSwitchSegmentsUseTheirColours()
    {
        var sheet = new Sheet();
        sheet.Window.Show();
        WindowShots.Settle();

        Assert.Equal(Color.Parse("#FF7FC28A"), ((ISolidColorBrush)Part<Border>(sheet.PlaySegment, "SegmentBd").Background!).Color);
        Assert.Equal(Color.Parse("#FF3A3D43"), ((ISolidColorBrush)Part<Border>(sheet.StopSegment, "SegmentBd").Background!).Color);
        sheet.PlaySegment.Tag = false;
        sheet.StopSegment.Tag = false;
        WindowShots.Settle();
        Assert.Equal(Colors.Transparent, ((ISolidColorBrush)Part<Border>(sheet.PlaySegment, "SegmentBd").Background!).Color);
        sheet.Window.Close();
    }

    private static Border Face(Button button) => Part<Border>(button, "Bd");

    private static T Part<T>(Control control, string name) where T : Control =>
        control.GetVisualDescendants().OfType<T>().First(child => child.Name == name);

    private sealed class Sheet
    {
        public Window Window { get; } = new() { Width = 760, Height = 560 };
        public Button Normal { get; } = new() { Content = "Normal" };
        public Button Accent { get; } = new() { Content = "Accent" };
        public RadioButton Tab2 { get; } = new() { Content = "Hover tab", GroupName = "T" };
        public TextBox TextBox { get; } = new() { Text = "Some text", Width = 160 };
        public CheckBox Check { get; } = new() { Content = "Unchecked" };
        public Button Close { get; } = new() { Width = 46, Height = 32, Content = null };
        public ComboBox Combo { get; } = new() { Width = 160, ItemsSource = new[] { "One", "Two", "Three" }, SelectedIndex = 1 };
        public ContextMenu Menu { get; }
        public Border MenuHost { get; }
        public Button PlaySegment { get; } = new() { Tag = true };
        public Button StopSegment { get; } = new() { Tag = true };

        public Sheet()
        {
            Accent.Classes.Add("AccentButton");
            Tab2.Classes.Add("TabButton");
            Close.Classes.Add("CaptionButton");
            Close.Classes.Add("CloseButton");
            PlaySegment.Classes.Add("PlaySegment");
            StopSegment.Classes.Add("StopSegment");
            var app = Application.Current!;
            PlaySegment.Content = app.FindResource("PlayIcon");
            StopSegment.Content = app.FindResource("StopIcon");
            Close.Content = app.FindResource("CloseIcon");
            var icon = new Button { Content = app.FindResource("TrashIcon") };
            icon.Classes.Add("IconButton");
            var disabled = new Button { Content = "Disabled", IsEnabled = false };

            var filterOn = new ToggleButton { Content = "Filter on" };
            filterOn.Classes.Add("LogFilterButton");
            var filterOff = new ToggleButton { Content = "Filter off" };
            filterOff.Classes.Add("LogFilterButton");
            filterOff.IsChecked = false;
            var mute = new ToggleButton { Content = app.FindResource("MuteIcon"), IsChecked = true, Foreground = (IBrush)app.FindResource("AccentBrush")! };

            var tri = new CheckBox { Content = "Indeterminate", IsThreeState = true, IsChecked = null };
            var off = new CheckBox { Content = "Checked", IsChecked = true };
            var dis = new CheckBox { Content = "Disabled", IsChecked = true, IsEnabled = false };
            var radioOn = new RadioButton { Content = "Radio on", GroupName = "R", IsChecked = true };
            var radioOff = new RadioButton { Content = "Radio off", GroupName = "R" };
            var disabledBox = new TextBox { Text = "Disabled field", Width = 160, IsEnabled = false };
            var empty = new TextBox { Width = 160, PlaceholderText = "Placeholder" };

            var seek = new Slider { Minimum = 0, Maximum = 100, Value = 40, Width = 200 };
            seek.Classes.Add("SeekSlider");
            var bar = new ProgressBar { Value = 50, Width = 200 };
            var sweep = new ProgressBar { IsIndeterminate = true, Width = 200 };
            var scroll = new ScrollViewer
            {
                Width = 200, Height = 70, Content = new TextBlock { Text = string.Join("\n", Enumerable.Range(1, 12).Select(i => "Line " + i)) },
            };
            Menu = new ContextMenu { ItemsSource = new object[] { new MenuItem { Header = "Open" }, new Separator(), new MenuItem { Header = "Disabled", IsEnabled = false } } };
            MenuHost = new Border { Width = 200, Height = 28, Background = Brushes.Transparent, ContextMenu = Menu, Child = new TextBlock { Text = "(context menu host)" } };
            var header = new TextBlock { Text = "SECTION HEADER" };
            header.Classes.Add("SectionHeader");
            var label = new TextBlock { Text = "Field label" };
            label.Classes.Add("FieldLabel");

            var segments = new Border
            {
                Padding = new Thickness(1), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left,
                Background = (IBrush)app.FindResource("TrackBrush")!, BorderBrush = (IBrush)app.FindResource("FieldBorderBrush")!,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { PlaySegment, StopSegment } },
            };

            Window.Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 8,
                Children =
                {
                    header, label,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Normal, Accent, icon, disabled, Close } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { filterOn, filterOff, mute, segments, Tab2 } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { Check, off, tri, dis } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { radioOn, radioOff } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { TextBox, disabledBox, empty, Combo } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { seek, bar, sweep } },
                    scroll, MenuHost,
                },
            };
        }
    }
}
