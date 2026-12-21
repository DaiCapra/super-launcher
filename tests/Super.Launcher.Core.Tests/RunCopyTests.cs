using static Super.Launcher.Tests.TestPaths;

namespace Super.Launcher.Tests;

public sealed class RunCopyTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("run-copy").FullName;

    private string Build => Path.Combine(_root, "build");
    private string Run => Path.Combine(_root, "run");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Update_Copies_Changes_And_Deletes_What_The_Build_Dropped()
    {
        Write(Build, "game.dll", "new", minute: 2);
        Write(Run, "game.dll", "old", minute: 1);
        Write(Run, P(@"Mods\dropped.json"), "x", minute: 1);

        RunCopy.Update(Build, Run);

        Assert.Equal("new", File.ReadAllText(Path.Combine(Run, "game.dll")));
        Assert.False(File.Exists(Path.Combine(Run, P(@"Mods\dropped.json"))));
    }

    [Fact]
    public void Update_Keeps_What_The_Game_Wrote()
    {
        Write(Build, P(@"content\content.manifest"), "built", minute: 1);
        Write(Run, P(@"content\content.manifest"), "cooked in play", minute: 2);
        Write(Run, P(@"content\objects\abc"), "x", minute: 2);
        Write(Run, P(@"Exports\dump.json"), "x", minute: 2);

        RunCopy.Update(Build, Run);

        Assert.Equal("cooked in play", File.ReadAllText(Path.Combine(Run, P(@"content\content.manifest"))));
        Assert.True(File.Exists(Path.Combine(Run, P(@"content\objects\abc"))));
        Assert.True(File.Exists(Path.Combine(Run, P(@"Exports\dump.json"))));
    }

    private static void Write(string folder, string relative, string text, int minute)
    {
        string path = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, minute, 0, DateTimeKind.Utc));
    }
}
