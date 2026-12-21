using System.Diagnostics;

namespace Super.Launcher.Tests;

// A tiny real game (a console project) in a temp folder, under its own generated name so its settings folder is its own.
// Dispose stops what still runs from the folder and removes the folder and the settings.
internal sealed class BuildableGame : IDisposable
{
    private readonly TestGameFolder _folder;

    // extraJson is more launcher.json properties, each starting with a comma.
    public BuildableGame(string namePrefix, string extraJson, string program)
    {
        Name = namePrefix + Guid.NewGuid().ToString("N")[..8];
        _folder = new TestGameFolder(
            $$"""{ "name": "{{Name}}", "gameProject": "src/{{Name}}.csproj", "engineFolder": ""{{extraJson}} }""", ownSettings: true);
        string src = Path.Combine(_folder.Root, "src");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, Name + ".csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(src, "Program.cs"), program);
    }

    public string Name { get; }

    public RepoPaths Paths => _folder.Paths;

    public void Dispose()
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

        _folder.Dispose();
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
            return process.MainModule?.FileName?.StartsWith(RealPath(_folder.Root), StringComparison.OrdinalIgnoreCase) == true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
