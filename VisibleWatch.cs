using Avalonia;
using Avalonia.Controls;
using Avalonia.Reactive;
using Avalonia.VisualTree;

namespace Super.Launcher;

// Tells when a control is on screen: attached to a window and not hidden itself or by any parent. Avalonia has no public
// event for that, and the spinners' timers must stop as soon as it goes false.
internal sealed class VisibleWatch
{
    private readonly Visual _visual;
    private readonly Action<bool> _changed;
    private readonly List<IDisposable> _subscriptions = [];
    private bool _visible;

    public VisibleWatch(Visual visual, Action<bool> changed)
    {
        _visual = visual;
        _changed = changed;
        visual.AttachedToVisualTree += (_, _) => Watch();
        visual.DetachedFromVisualTree += (_, _) => Watch();
        Watch();
    }

    public bool IsVisible => Compute();

    // The ancestors can change with every attach, so the subscriptions are made again each time.
    private void Watch()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();
        foreach (var visual in _visual.GetSelfAndVisualAncestors())
        {
            _subscriptions.Add(visual.GetObservable(Visual.IsVisibleProperty).Subscribe(new AnonymousObserver<bool>(_ => Update())));
        }

        Update();
    }

    private void Update()
    {
        bool visible = Compute();
        if (visible != _visible)
        {
            _visible = visible;
            _changed(visible);
        }
    }

    private bool Compute() => TopLevel.GetTopLevel(_visual) is not null && _visual.GetSelfAndVisualAncestors().All(visual => visual.IsVisible);
}
