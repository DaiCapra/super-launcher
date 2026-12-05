using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace Super.Launcher;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // The game's repo is the first argument, or the first folder up from the current one that holds launcher.json.
        string? root = e.Args.Length > 0 ? RootFromArgument(e.Args[0]) : RepoPaths.FindRoot(Environment.CurrentDirectory);
        if (root is null)
        {
            MessageBox.Show(
                $"Pass the game's folder as an argument, or start the launcher inside it. The folder must hold a {GameProfile.FileName}.",
                "Super Launcher");
            Shutdown(1);
            return;
        }

        GameProfile profile;
        try
        {
            profile = GameProfile.Load(root);
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            MessageBox.Show(exception.Message, "Super Launcher");
            Shutdown(1);
            return;
        }

        var paths = new RepoPaths(root, profile);
        MakeShortcut(paths);
        TaskbarGroup.Join(profile);
        MainWindow = new MainWindow(paths);
        MainWindow.Show();
    }

    private static string? RootFromArgument(string argument)
    {
        string path = Path.GetFullPath(argument);
        if (File.Exists(path))
        {
            path = Path.GetDirectoryName(path)!;
        }

        return File.Exists(Path.Combine(path, GameProfile.FileName)) ? path : null;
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
        catch (Exception exception) when (exception is IOException or System.ComponentModel.Win32Exception)
        {
        }
    }

    private static string Quote(string text) => text.Replace("'", "''");
}
