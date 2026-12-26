using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Super.Launcher;

// What a row of the recordings tree shows: the status icon and the text, with what the search matched standing out.
internal sealed class RecordingRow : StackPanel
{
    // A recording being made turns until spinning is cancelled; one waiting for its turn shows dots.
    public RecordingRow(string text, RecordingStatus status, RecordingStage stage, IReadOnlyList<int> matched, CancellationToken spinning)
    {
        Orientation = Orientation.Horizontal;
        Children.Add((stage, status) switch
        {
            (RecordingStage.Recording, _) => Icon("SpinnerIcon", "AccentBrush", spinning),
            (RecordingStage.Waiting, _) => Icon("DotsIcon", "SecondaryTextBrush"),
            (_, RecordingStatus.Passed) => Icon("CheckIcon", "SuccessBrush"),
            (_, RecordingStatus.Failed) => Icon("CrossIcon", "ErrorBrush"),
            _ => Icon("CircleIcon", "DisabledTextBrush"),
        });
        Children.Add(Label(text, matched));
    }

    // A line icon in a box of one size, so every row's icon sits the same, whatever it shows. With a token it turns.
    private Grid Icon(string geometry, string brush, CancellationToken? spinning = null)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 24, Height = 24, StrokeThickness = 2.5, StrokeJoin = PenLineJoin.Round, StrokeLineCap = PenLineCap.Round,
            Stroke = this.ThemeBrush(brush), Data = this.ThemeGeometry(geometry),
        };
        if (spinning is { } token)
        {
            // Around the ring's own center, (12, 12) of its 24 unit grid.
            path.RenderTransform = new RotateTransform();
            path.RenderTransformOrigin = RelativePoint.Center;
            var animation = new Animation
            {
                Duration = TimeSpan.FromSeconds(1.2),
                IterationCount = IterationCount.Infinite,
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(RotateTransform.AngleProperty, 0d) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(RotateTransform.AngleProperty, 360d) } },
                },
            };
            _ = animation.RunAsync(path, token).ContinueWith(_ => { }, TaskScheduler.Default);
        }

        return new Grid
        {
            Width = 20, Height = 16, VerticalAlignment = VerticalAlignment.Center,
            Children = { new Viewbox { Width = 12, Height = 12, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = path } },
        };
    }

    private TextBlock Label(string text, IReadOnlyList<int> matched)
    {
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        if (matched.Count == 0)
        {
            label.Text = text;
            return label;
        }

        // What the search matched stands out; the rest of the id fades.
        var strong = this.ThemeBrush("TextBrush");
        var faded = this.ThemeBrush("SecondaryTextBrush");
        label.Inlines ??= new InlineCollection();
        for (int i = 0; i < text.Length; i++)
        {
            bool hit = matched.Contains(i);
            label.Inlines.Add(new Run(text[i].ToString()) { FontWeight = hit ? FontWeight.Bold : FontWeight.Normal, Foreground = hit ? strong : faded });
        }

        return label;
    }
}
