using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Super.Launcher;

// The Game tab's spinner, with the whole seconds it has been showing beneath it.
internal sealed class LoadingSpinner
{
    private readonly UIElement _spinner;
    private readonly TextBlock _time;
    private readonly Stopwatch _shownFor = new();
    private readonly DispatcherTimer _timer;

    public LoadingSpinner(UIElement spinner, TextBlock time)
    {
        _spinner = spinner;
        _time = time;
        _timer = new DispatcherTimer(DispatcherPriority.Background, spinner.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => ShowTime();
    }

    public void Show(bool loading)
    {
        if (loading && !_shownFor.IsRunning)
        {
            _shownFor.Restart();
            ShowTime();
            _timer.Start();
        }
        else if (!loading && _shownFor.IsRunning)
        {
            _timer.Stop();
            _shownFor.Reset();
        }
        _spinner.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowTime() => _time.Text = $"{(int)_shownFor.Elapsed.TotalSeconds} s";
}
