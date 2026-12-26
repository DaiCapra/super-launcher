using System.Diagnostics;

namespace Super.Launcher.Tests;

// A tiny real game (a console project) in a temp folder. Dispose stops what still runs from the folder first.
internal sealed class BuildableGame : OwnGame
{
    public BuildableGame(string namePrefix, string extraJson, string program) : base(""", "engineFolder": "" """ + extraJson, namePrefix)
    {
        Write($"src/{Name}.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
            </Project>
            """);
        Write("src/Program.cs", program);
    }

    public override void Dispose()
    {
        foreach (var process in Process.GetProcessesByName(Name))
        {
            using (process)
            {
                if (RunsFromFolder(process))
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                }
            }
        }

        base.Dispose();
    }

    // A process reports the real path of its exe. On macOS the temp folder is under /var, a link to /private/var.
    public static string RealPath(string path) =>
        OperatingSystem.IsMacOS() && (path.StartsWith("/var/") || path.StartsWith("/tmp/") || path.StartsWith("/etc/"))
            ? "/private" + path
            : path;

    public bool RunsFromFolder(Process process)
    {
        try
        {
            return process.MainModule?.FileName?.StartsWith(RealPath(Root), StringComparison.OrdinalIgnoreCase) == true;
        }
        catch (Exception exception) when (Failure.IsProcess(exception))
        {
            return false;
        }
    }
}
