using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Super.Launcher;

public partial class App : Application
{
    // What Program read from the command line. Tests that make their own windows leave it empty.
    public static LaunchOptions? Options { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        ClickThroughTips.Install();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && Options is { } options)
        {
            // The app ends with its main window, the error dialog included.
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            desktop.MainWindow = options.Paths is { } paths ? Open(paths, options.Background) : Fail(options.Error ?? "");
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static Avalonia.Controls.Window Open(RepoPaths paths, bool background)
    {
        if (OperatingSystem.IsWindows())
        {
            MakeShortcut(paths);
            TaskbarGroup.Join(paths.Profile);
        }

        return new MainWindow(paths, background);
    }

    // Avalonia has no message box: a small window says it, and the message also goes to standard error.
    private static ErrorWindow Fail(string message)
    {
        Console.Error.WriteLine(message);
        return new ErrorWindow(message);
    }

    // Puts "<Name> Launcher.lnk" in the game's root, pointing at this exe with the root as its argument. A shortcut holds
    // absolute paths, so it's made here rather than checked in. Delete it to have the next start make it again.
    private static void MakeShortcut(RepoPaths paths)
    {
        string? exe = Environment.ProcessPath;
        string shortcut = Path.Combine(paths.Root, $"{paths.Profile.Name} Launcher.lnk");
        if (exe is null || File.Exists(shortcut) || Environment.GetEnvironmentVariable("CI") == "true")
        {
            return;
        }

        string script =
            $"$s = (New-Object -ComObject WScript.Shell).CreateShortcut('{Quote(shortcut)}'); " +
            $"$s.TargetPath = '{Quote(exe)}'; $s.Arguments = '\"{Quote(paths.Root)}\"'; $s.WorkingDirectory = '{Quote(paths.Root)}'; " +
            $"$s.IconLocation = '{Quote(exe)},0'; " +
            $"$s.Description = 'Builds and starts {Quote(paths.Profile.Name)}'; $s.Save()";
        try
        {
            using var powershell = Process.Start(new ProcessStartInfo("powershell", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", script])
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            });
            powershell?.WaitForExit(10_000);
        }
        catch (Exception exception) when (exception is IOException or Win32Exception)
        {
        }
    }

    private static string Quote(string text) => text.Replace("'", "''");
}
