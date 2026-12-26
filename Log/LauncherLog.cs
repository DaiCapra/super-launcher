using System.Collections.Concurrent;
using System.Text;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit.Document;

namespace Super.Launcher;

// The Play tab's log. Lines arrive from any thread, output from pool threads among them; they're added to the box in
// batches so a chatty build doesn't flood the UI. Each kind of line has a filter button showing how many there are.
//
// The box is a text editor holding one text line per log line. Appending to the end of its document costs the same at
// any length, and only the lines in view are drawn. A colorizer paints each line by its kind (see LogColorizer).
internal sealed class LauncherLog
{
    private const int MaxLines = 3000;
    private const int MaxLinesPerFlush = 400;
    private const int MaxLineLength = 4000;

    private readonly LogPanel _panel;
    private readonly ConcurrentQueue<LogLine> _pending = new();
    private readonly Queue<LogLine> _history = new();

    // The kind of each line in the box, in order: the history lines that the filters let through.
    private readonly List<LogKind> _shown = [];

    private bool _lockHintShown;

    public LauncherLog(LogPanel panel, bool toConsole = false)
    {
        _panel = panel;
        ToConsole = toConsole;
        panel.Box.Document.UndoStack.SizeLimit = 0;
        panel.Box.TextArea.TextView.LineTransformers.Add(new LogColorizer(KindOfLine, BrushFor));
        foreach (var filter in panel.Filters)
        {
            filter.IsCheckedChanged += (_, _) => Refilter();
        }

        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => Flush());
        timer.Start();
    }

    // Whether the log also goes to standard output, for the test driving a background launcher.
    public bool ToConsole { get; set; }

    // Where the log also goes while a Play or Build sent from outside runs (see RemoteControl).
    public Action<string>? Echo { get; set; }

    // The kinds of the lines in the box, for tests.
    internal IReadOnlyList<LogKind> ShownKinds => _shown;

    // Whether every line has been moved into the box, for tests.
    internal bool PendingIsEmpty => _pending.IsEmpty;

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
        OnUiThread(() =>
        {
            _history.Clear();
            _shown.Clear();
            foreach (var filter in _panel.Filters)
            {
                filter.Lines = 0;
                filter.ShowLines();
            }

            _panel.Box.Document.Text = "";
        });
    }

    // A fresh log for a new run, which may show the locked DLL hint again.
    public void Restart()
    {
        Clear();
        _lockHintShown = false;
    }

    // Turns the errors filter on if it's off and scrolls to the end, where the error is.
    public void ShowErrors() => OnUiThread(() =>
    {
        _panel.ShowErrors = true;
        Dispatcher.UIThread.Post(_panel.ScrollToEnd, DispatcherPriority.Loaded);
    });

    private static void OnUiThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    private void Write(LogLine line)
    {
        _pending.Enqueue(line);
        Echo?.Invoke(line.Text);
        if (ToConsole)
        {
            Console.Out.WriteLine(line.Text);
            Console.Out.Flush();
        }
    }

    // Moves up to MaxLinesPerFlush pending lines into the box. Public for tests; the timer calls it.
    internal void Flush()
    {
        if (_pending.IsEmpty)
        {
            return;
        }

        bool atEnd = _panel.IsAtEnd();
        var added = new StringBuilder();
        for (int i = 0; i < MaxLinesPerFlush && _pending.TryDequeue(out var line); i++)
        {
            _history.Enqueue(line);
            var filter = _panel.FilterFor(line.Kind);
            filter.Lines++;
            if (filter.IsOn)
            {
                AppendShown(added, line);
            }
        }

        UpdateBox(added.ToString(), DropOldLines());
        foreach (var filter in _panel.Filters)
        {
            filter.ShowLines();
        }

        if (atEnd)
        {
            _panel.ScrollToEnd();
        }
    }

    // The oldest lines go once the history is full. Returns how many of them are in the box: the first lines of it.
    private int DropOldLines()
    {
        int trimmed = 0;
        while (_history.Count > MaxLines)
        {
            var filter = _panel.FilterFor(_history.Dequeue().Kind);
            filter.Lines--;
            if (filter.IsOn)
            {
                trimmed++;
            }
        }

        return trimmed;
    }

    // Adds text to the end of the box and takes the first trimmed lines off it.
    private void UpdateBox(string added, int trimmed)
    {
        var document = _panel.Box.Document;
        document.BeginUpdate();
        try
        {
            if (added.Length > 0)
            {
                document.Insert(document.TextLength, added);
            }

            if (trimmed > 0)
            {
                // Lines of the box counted before the insert and the ones just added are all in _shown by now.
                if (trimmed >= _shown.Count)
                {
                    document.Text = "";
                }
                else
                {
                    document.Remove(0, document.GetLineByNumber(trimmed + 1).Offset);
                }

                _shown.RemoveRange(0, Math.Min(trimmed, _shown.Count));
            }
        }
        finally
        {
            document.EndUpdate();
        }
    }

    private void Refilter()
    {
        bool atEnd = _panel.IsAtEnd();
        double offset = _panel.VerticalOffset;
        var text = new StringBuilder();
        _shown.Clear();
        foreach (var line in _history.Where(line => _panel.FilterFor(line.Kind).IsOn))
        {
            AppendShown(text, line);
        }

        _panel.Box.Document.Text = text.ToString();
        if (atEnd)
        {
            _panel.ScrollToEnd();
        }
        else
        {
            _panel.ScrollToOffset(offset);
        }
    }

    // Adds a line to the text on its way to the box, and its kind to the list beside it.
    private void AppendShown(StringBuilder text, LogLine line)
    {
        if (_shown.Count > 0)
        {
            text.Append('\n');
        }

        text.Append(OneLine(line.Text));
        _shown.Add(line.Kind);
    }

    // A long line is cut, and a line break inside one would make two lines of the box, which the kinds list counts as one.
    private static string OneLine(string text)
    {
        if (text.Length > MaxLineLength)
        {
            text = text[..MaxLineLength] + "…";
        }

        return text.Contains('\n') || text.Contains('\r') ? text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ') : text;
    }

    private LogKind? KindOfLine(int lineNumber) => lineNumber >= 1 && lineNumber <= _shown.Count ? _shown[lineNumber - 1] : null;

    internal IBrush? BrushFor(LogKind kind) => kind switch
    {
        LogKind.Error => _panel.Box.ThemeBrush("ErrorBrush"),
        LogKind.Warning => _panel.Box.ThemeBrush("WarningBrush"),
        LogKind.Step => _panel.Box.ThemeBrush("SecondaryTextBrush"),
        LogKind.Success => _panel.Box.ThemeBrush("SuccessBrush"),
        _ => null,
    };
}
