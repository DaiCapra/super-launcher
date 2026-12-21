using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Super.Launcher;

// The launcher's message box: what went wrong at startup, and an OK that ends the launcher with exit code 1.
internal sealed class ErrorWindow : Window
{
    public ErrorWindow(string message)
    {
        Title = "Super Launcher";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var ok = new Button { Content = "OK", MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        ok.Classes.Add("AccentButton");
        ok.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children = { new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, ok },
        };
        Closed += (_, _) => (Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Shutdown(1);
    }
}
