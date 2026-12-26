using System.Diagnostics;

namespace Super.Launcher;

internal static class ProgramOutput
{
    // Runs a program to its end and returns what it wrote to standard output. Its input and errors stay the launcher's.
    public static string Read(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program, arguments)
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output;
    }
}
