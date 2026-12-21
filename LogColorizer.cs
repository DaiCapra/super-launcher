using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

namespace Super.Launcher;

// Colours each line of the log by its kind: the document holds plain text, one line per log line, and the kinds sit in
// a list beside it that LauncherLog keeps in step. Errors, warnings, steps and successes get their colour; steps are
// also heavier than the rest, as in the WPF log (see Theme.MonoWeight).
internal sealed class LogColorizer : DocumentColorizingTransformer
{
    private readonly Func<int, LogKind?> _kindOfLine;
    private readonly Func<LogKind, IBrush?> _brushFor;

    // kindOfLine takes a 1-based line number and gives its kind, or null past the end of the list.
    public LogColorizer(Func<int, LogKind?> kindOfLine, Func<LogKind, IBrush?> brushFor)
    {
        _kindOfLine = kindOfLine;
        _brushFor = brushFor;
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        if (line.Length == 0 || _kindOfLine(line.LineNumber) is not { } kind)
        {
            return;
        }

        var brush = _brushFor(kind);
        if (brush is null && kind != LogKind.Step)
        {
            return;
        }

        ChangeLinePart(line.Offset, line.EndOffset, element =>
        {
            if (brush is not null)
            {
                element.TextRunProperties.SetForegroundBrush(brush);
            }

            if (kind == LogKind.Step)
            {
                var face = element.TextRunProperties.Typeface;
                element.TextRunProperties.SetTypeface(new Typeface(face.FontFamily, face.Style, Theme.MonoStepWeight, face.Stretch));
            }
        });
    }
}
