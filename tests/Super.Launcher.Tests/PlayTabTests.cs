using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace Super.Launcher.Tests;

// The Play tab's parts: the launch form, its combo search, the log and the spinners.
public sealed class PlayTabTests(ITestOutputHelper output)
{
    private static GameProfile Profile() => new()
    {
        Name = "Test",
        GameProject = "src/Test.csproj",
        GraphicsProfiles = ["low", "high"],
        Renderers = [new LaunchSwitch { Name = "vulkan", Description = "Vulkan", Arguments = ["--renderer", "vk"] }],
        Configurations =
        [
            new LaunchConfiguration { Name = "Forest", Description = "Trees and fog" },
            new LaunchConfiguration { Name = "Desert", Description = "Sand" },
            new LaunchConfiguration { Name = "Harbour test", Description = "Boats" },
        ],
        Switches = [new LaunchSwitch { Name = "cheats" }, new LaunchSwitch { Name = "fast" }],
    };

    private static (Window Window, LaunchForm Form) Form(bool embedSupported = true)
    {
        var form = new LaunchForm { EmbedSupported = embedSupported };
        form.Load(Profile());
        var window = new Window { Content = form, Width = 420, Height = 700 };
        window.Show();
        WindowShots.Settle();
        return (window, form);
    }

    private static LogPanel Panel(out Window window)
    {
        var panel = new LogPanel();
        window = new Window { Content = panel, Width = 600, Height = 300 };
        window.Show();
        WindowShots.Settle();
        return panel;
    }

    [AvaloniaFact]
    public void TheFormShowsAndReadsEveryField()
    {
        var (window, form) = Form();
        var settings = new LaunchSettings
        {
            Mode = LaunchMode.HotReload, Release = true, ForceFullBuild = true, TieredJit = false, GpuCrashDumps = true,
            EmbedGame = true, Seed = "42", Graphics = "high", Renderer = "vulkan", DebugChannels = "ai,net",
            ExtraArgs = "--foo \"a b\"", ConfigurationName = "Desert", Switches = ["fast"],
        };
        form.Show(settings);
        var read = form.Read();

        Assert.Equal(LaunchMode.HotReload, read.Mode);
        Assert.True(read.Release);
        Assert.True(read.ForceFullBuild);
        Assert.False(read.TieredJit);
        Assert.True(read.GpuCrashDumps);
        Assert.True(read.EmbedGame);
        Assert.Equal("42", read.Seed);
        Assert.Equal("high", read.Graphics);
        Assert.Equal("vulkan", read.Renderer);
        Assert.Equal("ai,net", read.DebugChannels);
        Assert.Equal("--foo \"a b\"", read.ExtraArgs);
        Assert.Equal("Desert", read.ConfigurationName);
        Assert.Equal(["fast"], read.Switches);
        form.ClearForceFullBuild();
        Assert.False(form.Read().ForceFullBuild);
        window.Close();
    }

    [AvaloniaFact]
    public void AnUnknownNameShowsAsTheDefault()
    {
        var (window, form) = Form();
        form.Show(new LaunchSettings { Graphics = "nope", Renderer = "nope", ConfigurationName = "nope" });
        var read = form.Read();

        Assert.Equal("", read.Graphics);
        Assert.Equal("", read.Renderer);
        Assert.Equal("", read.ConfigurationName);
        window.Close();
    }

    [AvaloniaFact]
    public void ReleaseIsOnlyForRunAndModeChangesAreReported()
    {
        var (window, form) = Form();
        int changes = 0;
        form.ModeChanged += () => changes++;

        form.Show(new LaunchSettings { Mode = LaunchMode.Run });
        Assert.True(form.ReleaseBox.IsEnabled);
        form.Show(new LaunchSettings { Mode = LaunchMode.HotReload });
        Assert.False(form.ReleaseBox.IsEnabled);
        Assert.Equal(LaunchMode.HotReload, form.Mode);
        form.Show(new LaunchSettings { Mode = LaunchMode.LoadSave });
        Assert.False(form.ReleaseBox.IsEnabled);
        Assert.Equal(LaunchMode.LoadSave, form.Mode);

        changes = 0;
        form.RunMode.IsChecked = true;
        Assert.Equal(1, changes);
        Assert.True(form.ReleaseBox.IsEnabled);
        Assert.Equal(LaunchMode.Run, form.Mode);
        window.Close();
    }

    [AvaloniaFact]
    public void RendererAndSetupRowsShowOnlyWhenTheGameHasThem()
    {
        var form = new LaunchForm();
        form.Load(new GameProfile());
        Assert.False(form.RendererBox.IsVisible);
        Assert.False(form.ConfigurationBox.IsVisible);
        form.Load(Profile());
        Assert.True(form.RendererBox.IsVisible);
        Assert.True(form.ConfigurationBox.IsVisible);
        Assert.Equal(2, form.SwitchPanel.Children.Count);
    }

    [AvaloniaFact]
    public void PlayInLauncherIsHiddenOffWindowsButTheSettingSurvives()
    {
        var (window, form) = Form(embedSupported: false);
        form.Show(new LaunchSettings { EmbedGame = true });

        Assert.False(form.EmbedBox.IsVisible);
        Assert.False(form.EmbedsGame);
        Assert.True(form.Read().EmbedGame);

        form.Show(new LaunchSettings { EmbedGame = false });
        Assert.False(form.Read().EmbedGame);

        form.EmbedSupported = true;
        form.Show(new LaunchSettings { EmbedGame = true });
        Assert.True(form.EmbedBox.IsVisible);
        Assert.True(form.EmbedsGame);
        window.Close();
    }

    [AvaloniaFact]
    public void PickingASetupByHandIsReportedAndShowingOneIsNot()
    {
        var (window, form) = Form();
        var picked = new List<string>();
        form.ConfigurationPicked += configuration => picked.Add(configuration.Name);

        form.Show(new LaunchSettings { ConfigurationName = "Forest" });
        Assert.Empty(picked);

        form.ConfigurationBox.SelectedItem = "Desert";
        Assert.Equal(["Desert"], picked);
        Assert.Equal("Desert", form.Read().ConfigurationName);
        window.Close();
    }

    [AvaloniaFact]
    public void TheSetupSearchNarrowsTheListAndEnterPicksTheFirst()
    {
        var (window, form) = Form();
        var picked = new List<string>();
        form.ConfigurationPicked += configuration => picked.Add(configuration.Name);
        form.Show(new LaunchSettings { ConfigurationName = "Forest" });

        form.ConfigurationBox.IsDropDownOpen = true;
        WindowShots.Settle();
        var search = form.ConfigurationSearch.SearchBox;
        Assert.True(search.IsEffectivelyVisible);

        // By name, then by description.
        search.Text = "harb";
        WindowShots.Settle();
        Assert.Equal(["Harbour test"], form.ConfigurationBox.Items.Cast<string>().ToList());
        Assert.Empty(picked);
        Assert.True(form.ConfigurationSearch.Filtering == false);

        search.Text = "sand";
        WindowShots.Settle();
        Assert.Equal(["Desert"], form.ConfigurationBox.Items.Cast<string>().ToList());

        search.Text = "";
        WindowShots.Settle();
        Assert.Equal(4, form.ConfigurationBox.Items.Count);

        search.Text = "des";
        WindowShots.Settle();
        search.Focus();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        WindowShots.Settle();

        Assert.False(form.ConfigurationBox.IsDropDownOpen);
        Assert.Equal(["Desert"], picked);
        Assert.Equal(4, form.ConfigurationBox.Items.Count);
        Assert.Equal("Desert", form.Read().ConfigurationName);
        window.Close();
    }

    [AvaloniaFact]
    public void ClosingTheSetupListWithoutAPickKeepsTheSetup()
    {
        var (window, form) = Form();
        var picked = new List<string>();
        form.ConfigurationPicked += configuration => picked.Add(configuration.Name);
        form.Show(new LaunchSettings { ConfigurationName = "Forest" });

        form.ConfigurationBox.IsDropDownOpen = true;
        WindowShots.Settle();
        form.ConfigurationSearch.SearchBox.Text = "harb";
        WindowShots.Settle();
        form.ConfigurationBox.IsDropDownOpen = false;
        WindowShots.Settle();

        Assert.Equal("Forest", form.Read().ConfigurationName);
        Assert.Equal(4, form.ConfigurationBox.Items.Count);
        Assert.Empty(picked);
        window.Close();
    }

    [AvaloniaFact]
    public void TheFormLooksRight()
    {
        var (window, form) = Form();
        form.Show(new LaunchSettings { Mode = LaunchMode.HotReload, Seed = "7", ConfigurationName = "Forest" });
        form.ConfigurationBox.IsDropDownOpen = true;
        WindowShots.Settle();
        WindowShots.Save(window, "play-form");
        form.ConfigurationBox.IsDropDownOpen = false;
        window.Close();
    }

    private static void Settle(LauncherLog log)
    {
        log.Flush();
        WindowShots.Settle();
    }

    [AvaloniaFact]
    public void TheLogShowsLinesWithTheirCountsAndFilters()
    {
        var panel = Panel(out var window);
        var log = panel.Log;
        log.Add("plain");
        log.Add("careful", LogKind.Warning);
        log.Add("broken", LogKind.Error);
        log.Add("step", LogKind.Step);
        log.Add("done", LogKind.Success);
        Settle(log);

        Assert.Equal("plain\ncareful\nbroken\nstep\ndone", panel.Box.Text);
        Assert.Equal("3", panel.InfoCount.Text);
        Assert.Equal("1", panel.WarningsCount.Text);
        Assert.Equal("1", panel.ErrorsCount.Text);

        panel.WarningsFilter.IsChecked = false;
        WindowShots.Settle();
        Assert.Equal("plain\nbroken\nstep\ndone", panel.Box.Text);
        // A hidden kind is still counted.
        Assert.Equal("1", panel.WarningsCount.Text);

        panel.InfoFilter.IsChecked = false;
        WindowShots.Settle();
        Assert.Equal("broken", panel.Box.Text);

        log.Add("later warning", LogKind.Warning);
        log.Add("later error", LogKind.Error);
        Settle(log);
        Assert.Equal("broken\nlater error", panel.Box.Text);
        Assert.Equal("2", panel.WarningsCount.Text);

        panel.WarningsFilter.IsChecked = true;
        panel.InfoFilter.IsChecked = true;
        WindowShots.Settle();
        Assert.Equal("plain\ncareful\nbroken\nstep\ndone\nlater warning\nlater error", panel.Box.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void TheLogColoursEachKindOfLine()
    {
        var panel = Panel(out var window);
        var log = panel.Log;
        log.Add("plain");
        log.Add("careful", LogKind.Warning);
        log.Add("broken", LogKind.Error);
        log.Add("step", LogKind.Step);
        log.Add("done", LogKind.Success);
        Settle(log);

        Assert.Equal([LogKind.Output, LogKind.Warning, LogKind.Error, LogKind.Step, LogKind.Success], log.ShownKinds);
        Assert.Null(log.BrushFor(LogKind.Output));
        Assert.Same(panel.Box.ThemeBrush("ErrorBrush"), log.BrushFor(LogKind.Error));
        Assert.Same(panel.Box.ThemeBrush("WarningBrush"), log.BrushFor(LogKind.Warning));
        Assert.Same(panel.Box.ThemeBrush("SecondaryTextBrush"), log.BrushFor(LogKind.Step));
        Assert.Same(panel.Box.ThemeBrush("SuccessBrush"), log.BrushFor(LogKind.Success));

        // Drawn: the visual lines carry the colours.
        var lines = panel.Box.TextArea.TextView.VisualLines;
        Assert.Equal(5, lines.Count);
        Assert.Equal(((ISolidColorBrush)panel.Box.ThemeBrush("ErrorBrush")).Color, ForegroundOf(lines[2]));
        Assert.Equal(((ISolidColorBrush)panel.Box.ThemeBrush("WarningBrush")).Color, ForegroundOf(lines[1]));
        Assert.Equal(((ISolidColorBrush)panel.Box.ThemeBrush("SuccessBrush")).Color, ForegroundOf(lines[4]));
        Assert.Equal(((ISolidColorBrush)panel.Box.ThemeBrush("TextBrush")).Color, ForegroundOf(lines[0]));
        WindowShots.Save(window, "play-log");
        window.Close();
    }

    private static Color ForegroundOf(AvaloniaEdit.Rendering.VisualLine line)
    {
        var run = line.TextLines[0].TextRuns.OfType<global::Avalonia.Media.TextFormatting.ShapedTextRun>().First();
        return ((ISolidColorBrush)run.Properties!.ForegroundBrush!).Color;
    }

    [AvaloniaFact]
    public void TheLogKeepsTheNewestLinesOnly()
    {
        var panel = Panel(out var window);
        var log = panel.Log;
        for (int i = 0; i < 3500; i++)
        {
            log.Add("line " + i, i % 10 == 0 ? LogKind.Warning : LogKind.Output);
        }

        while (panel.Box.Document.LineCount < 3000)
        {
            log.Flush();
        }

        Settle(log);
        Assert.Equal(3000, panel.Box.Document.LineCount);
        Assert.Equal(3000, log.ShownKinds.Count);
        Assert.Equal("line 500", panel.Box.Document.GetText(panel.Box.Document.Lines[0]));
        Assert.Equal("line 3499", panel.Box.Document.GetText(panel.Box.Document.Lines[^1]));
        // Counts follow the trimmed history: warnings are every tenth line from 500 on.
        Assert.Equal("300", panel.WarningsCount.Text);
        Assert.Equal("2700", panel.InfoCount.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void ALongLineIsCutAndALineBreakInsideOneStaysOneLine()
    {
        var panel = Panel(out var window);
        panel.Log.Add(new string('x', 5000));
        panel.Log.Add("a\r\nb\nc");
        Settle(panel.Log);

        Assert.Equal(2, panel.Box.Document.LineCount);
        Assert.Equal(4001, panel.Box.Document.GetText(panel.Box.Document.Lines[0]).Length);
        Assert.EndsWith("…", panel.Box.Document.GetText(panel.Box.Document.Lines[0]));
        Assert.Equal("a b c", panel.Box.Document.GetText(panel.Box.Document.Lines[1]));
        window.Close();
    }

    [AvaloniaFact]
    public void TheLogFollowsTheEndOnlyWhenAlreadyThere()
    {
        var panel = Panel(out var window);
        var log = panel.Log;
        for (int i = 0; i < 200; i++)
        {
            log.Add("line " + i);
        }

        Settle(log);
        Assert.True(panel.IsAtEnd());
        Assert.True(panel.Box.VerticalOffset > 0);

        // At the end: new lines keep it there.
        for (int i = 0; i < 50; i++)
        {
            log.Add("more " + i);
        }

        Settle(log);
        Assert.True(panel.IsAtEnd());

        // Scrolled up: new lines leave the view where it is.
        panel.ScrollToOffset(100);
        WindowShots.Settle();
        Assert.False(panel.IsAtEnd());
        double offset = panel.VerticalOffset;
        for (int i = 0; i < 50; i++)
        {
            log.Add("again " + i);
        }

        Settle(log);
        Assert.False(panel.IsAtEnd());
        Assert.Equal(offset, panel.VerticalOffset, 1);

        // A filter change keeps the place too, and ShowErrors goes to the end.
        panel.WarningsFilter.IsChecked = false;
        WindowShots.Settle();
        Assert.Equal(offset, panel.VerticalOffset, 1);
        log.ShowErrors();
        WindowShots.Settle();
        Assert.True(panel.IsAtEnd());
        window.Close();
    }

    [AvaloniaFact]
    public void ShowErrorsTurnsTheErrorFilterOn()
    {
        var panel = Panel(out var window);
        panel.ErrorsFilter.IsChecked = false;
        panel.Log.Add("broken", LogKind.Error);
        Settle(panel.Log);
        Assert.Equal("", panel.Box.Text);
        Assert.Equal("1", panel.ErrorsCount.Text);

        panel.Log.ShowErrors();
        WindowShots.Settle();
        Assert.True(panel.ShowErrors);
        Assert.Equal("broken", panel.Box.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void ClearAndRestartEmptyTheLogAndRestartShowsTheLockHintAgain()
    {
        var panel = Panel(out var window);
        var log = panel.Log;
        log.AddOutput("x.cs: warning MSB3021: cannot copy");
        log.AddOutput("again MSB3027");
        Settle(log);
        // The line, its warning kind and one hint, once.
        Assert.Equal(3, panel.Box.Document.LineCount);

        log.Restart();
        log.AddOutput("MSB3021 once more");
        Settle(log);
        Assert.Equal(2, panel.Box.Document.LineCount);
        Assert.Equal("1", panel.WarningsCount.Text);

        log.Clear();
        Settle(log);
        Assert.Equal("", panel.Box.Text);
        Assert.Equal("0", panel.InfoCount.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void EchoSeesEveryLineAndTheConsoleGetsThemWhenAsked()
    {
        var panel = Panel(out var window);
        var echoed = new List<string>();
        panel.Log.Echo = echoed.Add;
        var original = Console.Out;
        var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            panel.Log.Add("quiet");
            panel.Log.ToConsole = true;
            panel.Log.Add("loud");
        }
        finally
        {
            Console.SetOut(original);
        }

        Assert.Equal(["quiet", "loud"], echoed);
        Assert.Equal("loud" + Environment.NewLine, captured.ToString());
        window.Close();
    }

    [AvaloniaFact]
    public void TheLogSelectsAcrossLinesAndCopiesWithCtrlA()
    {
        var panel = Panel(out var window);
        panel.Log.Add("one");
        panel.Log.Add("two", LogKind.Error);
        Settle(panel.Log);

        Assert.Equal(TextWrapping.Wrap, TextWrappingOf(panel));
        Assert.True(panel.Box.IsReadOnly);
        panel.Box.TextArea.Focus();
        window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
        WindowShots.Settle();
        Assert.Equal("one" + Environment.NewLine + "two", panel.Box.SelectedText.Replace("\n", Environment.NewLine));
        Assert.Equal(Colors.Transparent, ((ISolidColorBrush)panel.Box.TextArea.Caret.CaretBrush!).Color);
        window.Close();
    }

    private static TextWrapping TextWrappingOf(LogPanel panel) => panel.Box.WordWrap ? TextWrapping.Wrap : TextWrapping.NoWrap;

    [AvaloniaFact]
    public void TwentyThousandLinesStayResponsiveAndAppendingDoesNotSlowDown()
    {
        var panel = Panel(out var window);
        var log = panel.Log;
        var write = Stopwatch.StartNew();
        for (int i = 0; i < 20_000; i++)
        {
            log.Add($"[{i}] some build output that is long enough to look like a real line of compiler chatter", i % 50 == 0 ? LogKind.Warning : LogKind.Output);
        }

        write.Stop();

        // As the timer would: 400 lines a flush, with a layout and render pass between (which runs the timer's own flushes too,
        // so only the flushes made here are timed).
        var flushes = new List<double>();
        var ui = new List<double>();
        while (!log.PendingIsEmpty)
        {
            var one = Stopwatch.StartNew();
            log.Flush();
            one.Stop();
            flushes.Add(one.Elapsed.TotalMilliseconds);
            var pass = Stopwatch.StartNew();
            WindowShots.Settle();
            pass.Stop();
            ui.Add(pass.Elapsed.TotalMilliseconds);
        }

        WindowShots.Settle();

        int n = Math.Min(10, flushes.Count);
        double first = flushes.Take(n).Average();
        double last = flushes.TakeLast(n).Average();
        output.WriteLine($"Add 20000 lines (any thread safe queue): {write.Elapsed.TotalMilliseconds:F1} ms");
        output.WriteLine($"{flushes.Count} flushes of 400 lines: first 10 average {first:F2} ms, last 10 average {last:F2} ms, worst {flushes.Max():F2} ms");
        output.WriteLine($"Layout and render after a flush: first 10 average {ui.Take(10).Average():F2} ms, last 10 average {ui.TakeLast(10).Average():F2} ms, worst {ui.Max():F2} ms");
        output.WriteLine($"Whole run: {flushes.Sum() + ui.Sum():F0} ms");

        Assert.Equal(3000, panel.Box.Document.LineCount);
        Assert.Equal("[19999] some build output that is long enough to look like a real line of compiler chatter",
            panel.Box.Document.GetText(panel.Box.Document.Lines[^1]));
        Assert.True(panel.IsAtEnd());
        Assert.True(last < Math.Max(first * 3, 20), $"Flushing slowed down: {first:F2} ms then {last:F2} ms.");
        Assert.True(flushes.Max() < 250, $"A flush took {flushes.Max():F0} ms.");
        window.Close();
    }

    [AvaloniaFact]
    public void TheStepSpinnerRunsOnlyWhileShown()
    {
        var spinner = new StepSpinner();
        var host = new StackPanel { Children = { spinner } };
        var window = new Window { Content = host, Width = 300, Height = 100 };

        Assert.False(spinner.Running);
        window.Show();
        WindowShots.Settle();
        Assert.True(spinner.Running);
        // Starts with the first cell lit and its trail behind it.
        Assert.Equal(1, spinner.Opacities[0]);

        host.IsVisible = false;
        WindowShots.Settle();
        Assert.False(spinner.Running);

        host.IsVisible = true;
        spinner.IsVisible = false;
        WindowShots.Settle();
        Assert.False(spinner.Running);

        spinner.IsVisible = true;
        WindowShots.Settle();
        Assert.True(spinner.Running);
        WindowShots.Save(window, "play-step-spinner");
        window.Close();
        Assert.False(spinner.Running);
    }

    [AvaloniaFact]
    public void TheLoadingSpinnerCountsSecondsAndStopsItsTimerWhenHidden()
    {
        var spinner = new StepSpinner();
        var time = new TextBlock();
        var host = new StackPanel { Children = { spinner, time } };
        var window = new Window { Content = host, Width = 300, Height = 100 };
        window.Show();
        var loading = new LoadingSpinner(spinner, time);

        loading.Show(true);
        WindowShots.Settle();
        Assert.True(spinner.IsVisible);
        Assert.Equal("0 s", time.Text);
        Assert.True(loading.Ticking);

        host.IsVisible = false;
        WindowShots.Settle();
        Assert.False(loading.Ticking);
        host.IsVisible = true;
        WindowShots.Settle();
        Assert.True(loading.Ticking);

        loading.Show(false);
        Assert.False(spinner.IsVisible);
        Assert.False(loading.Ticking);
        window.Close();
    }
}
