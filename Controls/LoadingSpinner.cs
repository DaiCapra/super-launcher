using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Super.Launcher;

// The Game tab's spinner, with the whole seconds it has been showing beneath it.
// The clock counts from Show(true) on; its timer ticks only while the spinner is on screen.
internal sealed class LoadingSpinner
{
    private readonly Control _spinner;
    private readonly TextBlock _time;
    private readonly Stopwatch _shownFor = new();
    private readonly DispatcherTimer _timer;
    private readonly VisibleWatch _watch;

    public LoadingSpinner(Control spinner, TextBlock time)
    {
        _spinner = spinner;
        _time = time;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => ShowTime();
        // A hidden tab holds the spinner too: nothing to redraw then.
        _watch = new VisibleWatch(spinner, _ => Sync());
    }

    // Whether the clock's timer is ticking, for tests.
    internal bool Ticking => _timer.IsEnabled;

    public void Show(bool loading)
    {
        if (loading && !_shownFor.IsRunning)
        {
            _shownFor.Restart();
            ShowTime();
        }
        else if (!loading && _shownFor.IsRunning)
        {
            _shownFor.Reset();
        }

        _spinner.IsVisible = loading;
        Sync();
    }

    private void Sync()
    {
        if (_shownFor.IsRunning && _watch.IsVisible)
        {
            ShowTime();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void ShowTime() => _time.Text = $"{(int)_shownFor.Elapsed.TotalSeconds} s";
}
