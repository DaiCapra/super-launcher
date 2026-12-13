using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Super.Launcher;

// The Play tab's log. Lines arrive from any thread, output from pool threads among them; they're added to the box in
// batches so a chatty build doesn't flood the UI. Each kind of line has a filter button showing how many there are.
internal sealed class LauncherLog
{
    private const int MaxLines = 3000;
    private const int MaxLinesPerFlush = 400;
    private const int MaxLineLength = 4000;

    private readonly RichTextBox _box;
    private readonly ToggleButton _infoFilter;
    private readonly ToggleButton _warningsFilter;
    private readonly ToggleButton _errorsFilter;
    private readonly TextBlock _infoCount;
    private readonly TextBlock _warningsCount;
    private readonly TextBlock _errorsCount;
    private readonly bool _toConsole;
    private readonly ConcurrentQueue<LogLine> _pending = new();
    private readonly Queue<(LogKind Kind, Paragraph Block)> _history = new();

    // How many of the log's lines are warnings and errors. The rest are info.
    private int _warningLines;
    private int _errorLines;
    private bool _lockHintShown;

    // toConsole: the log also goes to standard output, for the test driving a background launcher.
    public LauncherLog(RichTextBox box, (ToggleButton Filter, TextBlock Count) info, (ToggleButton Filter, TextBlock Count) warnings,
        (ToggleButton Filter, TextBlock Count) errors, bool toConsole)
    {
        _box = box;
        (_infoFilter, _infoCount) = info;
        (_warningsFilter, _warningsCount) = warnings;
        (_errorsFilter, _errorsCount) = errors;
        _toConsole = toConsole;
        foreach (var filter in new[] { _infoFilter, _warningsFilter, _errorsFilter })
        {
            filter.Click += (_, _) => Refilter();
        }

        new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => Flush(), box.Dispatcher).Start();
    }

    // Where the log also goes while a Play or Build sent from outside runs (see RemoteControl).
    public Action<string>? Echo { get; set; }

    public void Add(string text, LogKind kind = LogKind.Output) => Write(new LogLine(text, kind));

    // A line of a process's output, classified by what it says. Returns its kind.
    public LogKind AddOutput(string text, string prefix = "")
    {
        var kind = LogLine.Classify(text);
        Write(new LogLine(prefix + text, kind));
        if (!_lockHintShown && LogLine.IsLockedFile(text))
        {
            _lockHintShown = true;
            Add("A running Super.Cook.Tool may be holding DLLs in super\\tools\\Super.Cook.Tool\\bin. Close it and build again.",
                LogKind.Warning);
        }
        return kind;
    }

    public void Clear()
    {
        _pending.Clear();
        _history.Clear();
        _warningLines = 0;
        _errorLines = 0;
        ShowCounts();
        _box.Document.Blocks.Clear();
    }

    // A fresh log for a new run, which may show the locked DLL hint again.
    public void Restart()
    {
        Clear();
        _lockHintShown = false;
    }

    // Turns the errors filter on if it's off and scrolls to the end, where the error is.
    public void ShowErrors()
    {
        if (_errorsFilter.IsChecked != true)
        {
            _errorsFilter.IsChecked = true;
            Refilter();
        }
        _box.Dispatcher.InvokeAsync(_box.ScrollToEnd, DispatcherPriority.Loaded);
    }

    private void Write(LogLine line)
    {
        _pending.Enqueue(line);
        Echo?.Invoke(line.Text);
        if (_toConsole)
        {
            Console.Out.WriteLine(line.Text);
            Console.Out.Flush();
        }
    }

    private void Flush()
    {
        if (_pending.IsEmpty)
        {
            return;
        }

        bool atEnd = IsAtEnd();

        // One paragraph per line: WPF only re-lays-out the new blocks, whereas one huge
        // paragraph is re-measured in full on every change. Cap per tick to stay responsive.
        var blocks = _box.Document.Blocks;
        var batch = new List<Block>();
        for (int i = 0; i < MaxLinesPerFlush && _pending.TryDequeue(out var line); i++)
        {
            var text = line.Text.Length > MaxLineLength ? line.Text[..MaxLineLength] + "…" : line.Text;
            var run = new Run(text);
            if (BrushFor(line.Kind) is { } brush)
            {
                run.Foreground = brush;
            }

            if (line.Kind == LogKind.Step)
            {
                run.FontWeight = FontWeights.SemiBold;
            }

            var block = new Paragraph(run) { Margin = new Thickness(0) };
            _history.Enqueue((line.Kind, block));
            Count(line.Kind, 1);
            if (IsVisible(line.Kind))
            {
                batch.Add(block);
            }
        }

        blocks.AddRange(batch);
        while (_history.Count > MaxLines)
        {
            var (kind, block) = _history.Dequeue();
            Count(kind, -1);
            if (IsVisible(kind))
            {
                blocks.Remove(block);
            }
        }

        ShowCounts();
        if (atEnd)
        {
            _box.ScrollToEnd();
        }
    }

    private void Refilter()
    {
        bool atEnd = IsAtEnd();
        double offset = _box.VerticalOffset;
        var blocks = _box.Document.Blocks;
        blocks.Clear();
        blocks.AddRange(_history.Where(entry => IsVisible(entry.Kind)).Select(entry => entry.Block));

        if (atEnd)
        {
            _box.ScrollToEnd();
        }
        else
        {
            _box.ScrollToVerticalOffset(offset);
        }
    }

    private void Count(LogKind kind, int change)
    {
        if (kind == LogKind.Warning)
        {
            _warningLines += change;
        }
        else if (kind == LogKind.Error)
        {
            _errorLines += change;
        }
    }

    // The number beside each filter's icon: the lines of its kind in the log, shown or not.
    private void ShowCounts()
    {
        _infoCount.Text = (_history.Count - _warningLines - _errorLines).ToString();
        _warningsCount.Text = _warningLines.ToString();
        _errorsCount.Text = _errorLines.ToString();
    }

    private bool IsAtEnd() => _box.VerticalOffset + _box.ViewportHeight >= _box.ExtentHeight - 4;

    private bool IsVisible(LogKind kind) => kind switch
    {
        LogKind.Warning => _warningsFilter.IsChecked == true,
        LogKind.Error => _errorsFilter.IsChecked == true,
        _ => _infoFilter.IsChecked == true,
    };

    private Brush? BrushFor(LogKind kind) => kind switch
    {
        LogKind.Error => _box.ThemeBrush("ErrorBrush"),
        LogKind.Warning => _box.ThemeBrush("WarningBrush"),
        LogKind.Step => _box.ThemeBrush("SecondaryTextBrush"),
        LogKind.Success => _box.ThemeBrush("SuccessBrush"),
        _ => null,
    };
}
