using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using System.Text.Json.Nodes;

namespace Super.Launcher.Tests;

// Differences from the WPF launcher found by drawing both side by side, and the small behaviours checked against it.
public sealed class CompareFixesTests
{
    [AvaloniaFact]
    public void TheLogEndsAtItsLastLineWithNoRoomBelow()
    {
        var (window, panel) = LogPage.Host();
        panel.Log.AddLines("line", 200);
        panel.Log.Settle();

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
        var (window, panel) = LogPage.Host();
        string wide = string.Concat(Enumerable.Repeat("wrapping words ", 30));
        for (int round = 0; round < 6; round++)
        {
            for (int i = 0; i < 100; i++)
            {
                panel.Log.Add($"{round}/{i} {wide}");
            }

            panel.Log.Settle();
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
        var (window, panel) = LogPage.Host();
        panel.Log.AddLines("line", 300);
        panel.Log.Settle();
        Assert.True(panel.IsAtEnd());

        var point = new Point(300, 150);
        window.MouseWheel(point, new Vector(0, 5));
        WindowShots.Settle();
        double offset = panel.VerticalOffset;
        Assert.False(panel.IsAtEnd());
        panel.Log.AddLines("more", 50);
        panel.Log.Settle();
        Assert.Equal(offset, panel.VerticalOffset, 1);

        window.MouseWheel(point, new Vector(0, -1000));
        WindowShots.Settle();
        Assert.True(panel.IsAtEnd());
        panel.Log.AddLines("again", 50);
        panel.Log.Settle();
        Assert.True(panel.Box.ExtentHeight - (panel.Box.VerticalOffset + panel.Box.ViewportHeight) < 1);
        window.Close();
    }

    [AvaloniaFact]
    public void MonoTextIsDrawnLightAndStepLinesHeavier()
    {
        var (window, panel) = LogPage.Host();
        panel.Log.Add("a step", LogKind.Step);
        panel.Log.Settle();

        // Skia draws light text on dark heavier than WPF did (see Theme.MonoWeight), so the log's own weight is the lighter one.
        Assert.Equal(Super.Launcher.Theme.MonoWeight, panel.Box.FontWeight);
        Assert.True((int)Super.Launcher.Theme.MonoStepWeight > (int)Super.Launcher.Theme.MonoWeight);
        window.Close();
    }

    [AvaloniaFact]
    public void TheTreeKeepsWpfsRowHeightAndIndent()
    {
        using var game = new RecordingsGame();
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries(RecordingsGame.Entries(("a", "tip", "w", RecordingStatus.Passed), ("b", "tip", "w", RecordingStatus.NotRun)));
        WindowShots.Settle();

        var kind = (TreeViewItem)view.Tree.Items[0]!;
        var group = (TreeViewItem)kind.Items[0]!;
        var leaf = (TreeViewItem)group.Items[0]!;
        double Row(TreeViewItem item) => item.Descendants<Border>().First(border => border.Name == "PART_LayoutRoot").Bounds.Height;
        Assert.Equal(16, Row(kind), 1);
        Assert.Equal(16, Row(leaf), 1);
        double Icon(TreeViewItem item) => item.Descendants<ContentPresenter>().First(presenter => presenter.Name == "PART_HeaderPresenter")
            .TranslatePoint(default, view.Tree)!.Value.X;
        Assert.Equal(19, Icon(group) - Icon(kind), 1);
        Assert.Equal(19, Icon(leaf) - Icon(group), 1);
        window.Close();
    }

    [AvaloniaFact]
    public void TheRecorderComboBoxesFillTheirColumnLikeWpfs()
    {
        using var game = new TestGameFolder("""{ "name": "Test", "gameProject": "src/Test.csproj", "gameRecordFolder": "recordings" }""");
        var window = game.OpenWindow();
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
        foreach (var slider in picker.Popup.Child!.Descendants<Slider>())
        {
            Assert.Equal(18, slider.Bounds.Height, 1);
            Assert.True(slider.Focusable);
        }

        Assert.Equal(4, picker.Popup.Child!.Descendants<Slider>().Count());
        window.Close();
    }

    [AvaloniaFact]
    public void TheSwitchSegmentsShowTheirTooltipsWhileDisabled()
    {
        using var game = new TestGameFolder();
        var window = game.OpenWindow();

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
        var window = game.OpenWindow(background: true);
        Assert.True(window.PlayButton.IsEnabled);

        window.LaunchForm.SeedBox.Focus();
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        WindowShots.Settle();

        // Play was pressed: the launcher is busy (a missing project ends the run soon after).
        Assert.False(window.PlayButton.IsEnabled);
        await Wait.ForAsync(() => window.PlayButton.IsEnabled, 60000, "the run to end");
        window.Close();
    }

    [AvaloniaFact]
    public void EnterInAMultiLineFieldDoesNotPressPlay()
    {
        using var game = new TestGameFolder();
        var window = game.OpenWindow(background: true);

        window.LaunchForm.SeedBox.AcceptsReturn = true;
        window.LaunchForm.SeedBox.Focus();
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        WindowShots.Settle();

        Assert.True(window.PlayButton.IsEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public async Task TheLogCopiesItsSelectionToTheClipboard()
    {
        var (window, panel) = LogPage.Host();
        panel.Log.Add("one");
        panel.Log.Add("two", LogKind.Error);
        panel.Log.Settle();

        panel.Box.TextArea.Focus();
        window.KeyPressQwerty(PhysicalKey.A, WindowShots.CommandKey);
        window.KeyPressQwerty(PhysicalKey.C, WindowShots.CommandKey);
        WindowShots.Settle();

        string? copied = await window.Clipboard!.TryGetTextAsync();
        Assert.Equal("one" + Environment.NewLine + "two", copied?.Replace("\r\n", "\n").Replace("\n", Environment.NewLine));
        window.Close();
    }
}
