using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.VisualTree;
using System.Text.Json.Nodes;

namespace Super.Launcher.Tests;

// Differences from the WPF launcher found by drawing both side by side, and the small behaviours checked against it.
public sealed class CompareFixesTests
{
    private static (LogPanel Panel, Window Window) LogWindow()
    {
        var panel = new LogPanel();
        var window = new Window { Content = panel, Width = 600, Height = 300 };
        window.Show();
        WindowShots.Settle();
        return (panel, window);
    }

    [AvaloniaFact]
    public void TheLogEndsAtItsLastLineWithNoRoomBelow()
    {
        var (panel, window) = LogWindow();
        for (int i = 0; i < 200; i++)
        {
            panel.Log.Add($"line {i}");
        }

        panel.Log.Flush();
        WindowShots.Settle();

        var box = panel.Box;
        Assert.False(box.Options.AllowScrollBelowDocument);
        Assert.True(box.VerticalOffset > 0);
        // The editor let the last line scroll up to the top: that left the view one line tall.
        Assert.True(box.ExtentHeight - (box.VerticalOffset + box.ViewportHeight) < 1);
        Assert.True(box.TextArea.TextView.VisualLines.Count > 5);
        Assert.Equal(200, box.TextArea.TextView.VisualLines[^1].FirstDocumentLine.LineNumber);
        window.Close();
    }

    [AvaloniaFact]
    public void WrappedLinesEndWithTheLastLineFullyVisible()
    {
        var (panel, window) = LogWindow();
        string wide = string.Concat(Enumerable.Repeat("wrapping words ", 30));
        for (int round = 0; round < 6; round++)
        {
            for (int i = 0; i < 100; i++)
            {
                panel.Log.Add($"{round}/{i} {wide}");
            }

            panel.Log.Flush();
            WindowShots.Settle();
            var box = panel.Box;
            var last = box.TextArea.TextView.VisualLines[^1];
            Assert.True(last.Height > 20, "The lines should wrap.");
            Assert.True(box.ExtentHeight - (box.VerticalOffset + box.ViewportHeight) < 1);
            Assert.True(last.VisualTop + last.Height <= box.VerticalOffset + box.ViewportHeight + 1);
            Assert.Equal(box.Document.LineCount, last.FirstDocumentLine.LineNumber);
        }

        window.Close();
    }

    [AvaloniaFact]
    public void FollowingStopsWhenTheUserScrollsUpAndResumesAtTheEnd()
    {
        var (panel, window) = LogWindow();
        for (int i = 0; i < 300; i++)
        {
            panel.Log.Add("line " + i);
        }

        panel.Log.Flush();
        WindowShots.Settle();
        Assert.True(panel.IsAtEnd());

        var point = new Point(300, 150);
        window.MouseWheel(point, new Vector(0, 5));
        WindowShots.Settle();
        double offset = panel.VerticalOffset;
        Assert.False(panel.IsAtEnd());
        for (int i = 0; i < 50; i++)
        {
            panel.Log.Add("more " + i);
        }

        panel.Log.Flush();
        WindowShots.Settle();
        Assert.Equal(offset, panel.VerticalOffset, 1);

        window.MouseWheel(point, new Vector(0, -1000));
        WindowShots.Settle();
        Assert.True(panel.IsAtEnd());
        for (int i = 0; i < 50; i++)
        {
            panel.Log.Add("again " + i);
        }

        panel.Log.Flush();
        WindowShots.Settle();
        Assert.True(panel.Box.ExtentHeight - (panel.Box.VerticalOffset + panel.Box.ViewportHeight) < 1);
        window.Close();
    }

    [AvaloniaFact]
    public void MonoTextIsDrawnLightAndStepLinesHeavier()
    {
        var (panel, window) = LogWindow();
        panel.Log.Add("a step", LogKind.Step);
        panel.Log.Flush();
        WindowShots.Settle();

        // Skia draws light text on dark heavier than WPF did (see Theme.MonoWeight), so the log's own weight is the lighter one.
        Assert.Equal(Super.Launcher.Theme.MonoWeight, panel.Box.FontWeight);
        Assert.True((int)Super.Launcher.Theme.MonoStepWeight > (int)Super.Launcher.Theme.MonoWeight);
        window.Close();
    }

    [AvaloniaFact]
    public void TheTreeKeepsWpfsRowHeightAndIndent()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsTests.Host(game);
        view.ShowEntries(RecordingsGame.Entries(("a", "tip", "w", RecordingStatus.Passed), ("b", "tip", "w", RecordingStatus.NotRun)));
        WindowShots.Settle();

        var kind = (TreeViewItem)view.Tree.Items[0]!;
        var group = (TreeViewItem)kind.Items[0]!;
        var leaf = (TreeViewItem)group.Items[0]!;
        double Row(TreeViewItem item) => item.GetVisualDescendants().OfType<Border>().First(border => border.Name == "PART_LayoutRoot").Bounds.Height;
        Assert.Equal(16, Row(kind), 1);
        Assert.Equal(16, Row(leaf), 1);
        double Icon(TreeViewItem item) => item.GetVisualDescendants().OfType<ContentPresenter>().First(presenter => presenter.Name == "PART_HeaderPresenter")
            .TranslatePoint(default, view.Tree)!.Value.X;
        Assert.Equal(19, Icon(group) - Icon(kind), 1);
        Assert.Equal(19, Icon(leaf) - Icon(group), 1);
        window.Close();
    }

    [AvaloniaFact]
    public void TheRecorderComboBoxesFillTheirColumnLikeWpfs()
    {
        using var game = new TestGameFolder("""{ "name": "Test", "gameProject": "src/Test.csproj", "gameRecordFolder": "recordings" }""");
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);
        window.RecorderTab.IsChecked = true;
        WindowShots.Settle();

        Assert.Equal(140, window.RecordHeightBox.Bounds.Width, 1);
        Assert.Equal(140, window.RecordFpsBox.Bounds.Width, 1);
        window.Close();
    }

    [AvaloniaFact]
    public void TheColourPickersSlidersAreAsTallAsWpfs()
    {
        var window = new Window { Width = 400, Height = 300 };
        var host = new Border { Width = 300, Height = 100 };
        window.Content = host;
        var picker = new ColorPicker(window);
        host.Child = picker.Popup;
        window.Show();
        picker.Open(host, JsonNode.Parse("""{"r":0.8,"g":0.5,"b":0.2,"a":1}""")!.AsObject(), _ => { });
        WindowShots.Settle();

        // WPF's rows are 21 px: a slider of 18 and 2 px margins above and below.
        foreach (var slider in picker.Popup.Child!.GetVisualDescendants().OfType<Slider>())
        {
            Assert.Equal(18, slider.Bounds.Height, 1);
            Assert.True(slider.Focusable);
        }

        Assert.Equal(4, picker.Popup.Child!.GetVisualDescendants().OfType<Slider>().Count());
        window.Close();
    }

    [AvaloniaFact]
    public void TheSwitchSegmentsShowTheirTooltipsWhileDisabled()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);

        Assert.False(window.GameStopButton.IsEnabled);
        Assert.True(ToolTip.GetShowOnDisabled(window.GameStopButton));
        Assert.True(ToolTip.GetShowOnDisabled(window.GamePlayButton));
        // As in WPF: a hand while a segment works, an arrow once it is disabled.
        Assert.Equal(new Cursor(StandardCursorType.Arrow).ToString(), window.GameStopButton.Cursor?.ToString());
        Assert.Equal(new Cursor(StandardCursorType.Hand).ToString(), window.GamePlayButton.Cursor?.ToString());
        window.Close();
    }

    [AvaloniaFact]
    public async Task EnterInASingleLineFieldPressesPlayAsInWpf()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths, background: true);
        WindowShots.ShowNormal(window);
        Assert.True(window.PlayButton.IsEnabled);

        window.LaunchForm.SeedBox.Focus();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        WindowShots.Settle();

        // Play was pressed: the launcher is busy (a missing project ends the run soon after).
        Assert.False(window.PlayButton.IsEnabled);
        await RecordingsTests.WaitForAsync(() => window.PlayButton.IsEnabled, 60000, "the run to end");
        window.Close();
    }

    [AvaloniaFact]
    public void EnterInAMultiLineFieldDoesNotPressPlay()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths, background: true);
        WindowShots.ShowNormal(window);

        window.LaunchForm.SeedBox.AcceptsReturn = true;
        window.LaunchForm.SeedBox.Focus();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        WindowShots.Settle();

        Assert.True(window.PlayButton.IsEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public async Task TheLogCopiesItsSelectionToTheClipboard()
    {
        var (panel, window) = LogWindow();
        panel.Log.Add("one");
        panel.Log.Add("two", LogKind.Error);
        panel.Log.Flush();
        WindowShots.Settle();

        panel.Box.TextArea.Focus();
        window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
        window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
        WindowShots.Settle();

        string? copied = await window.Clipboard!.TryGetTextAsync();
        Assert.Equal("one" + Environment.NewLine + "two", copied?.Replace("\r\n", "\n").Replace("\n", Environment.NewLine));
        window.Close();
    }
}
