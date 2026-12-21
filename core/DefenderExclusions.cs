using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Super.Launcher;

// Windows Defender exclusions for the folders a build reads and writes: the game's repo, the Super checkout and the NuGet
// cache. Changing them needs admin, so the change runs in an elevated PowerShell and Windows asks with a UAC prompt.
// Reading them back needs admin too, so the launcher can't show whether they're set.
public static class DefenderExclusions
{
    // Defender is Windows only.
    public static bool IsSupported => OperatingSystem.IsWindows();

    public static string[] Folders(RepoPaths paths)
    {
        string nuget = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        string?[] folders = [paths.Root, paths.Super, nuget];
        return [.. folders.OfType<string>().Select(Path.GetFullPath).Distinct(Platform.PathComparer)];
    }

    // The PowerShell that adds (or removes) the folders.
    public static string Script(IEnumerable<string> folders, bool add)
    {
        string list = string.Join(", ", folders.Select(folder => "'" + folder.Replace("'", "''") + "'"));
        return $"{(add ? "Add" : "Remove")}-MpPreference -ExclusionPath {list} -ErrorAction Stop";
    }

    // Runs the script elevated. Null when it worked, else what went wrong.
    public static async Task<string?> ChangeAsync(IEnumerable<string> folders, bool add)
    {
        if (!IsSupported)
        {
            return "Defender exclusions are only on Windows";
        }

        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(Script(folders, add)));
        var start = new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand {encoded}")
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return "PowerShell didn't start";
            }

            await process.WaitForExitAsync();
            return process.ExitCode == 0 ? null : $"PowerShell exited with code {process.ExitCode}";
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == 1223)
        {
            return "the UAC prompt was declined";
        }
        catch (Win32Exception exception)
        {
            return exception.Message;
        }
    }
}
