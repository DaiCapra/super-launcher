namespace Super.Launcher.Tests;

public sealed class RunCopyTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Update_Copies_Changes_And_Deletes_What_The_Build_Dropped()
    {
        Write("build/game.dll", "new", minute: 2);
        Write("run/game.dll", "old", minute: 1);
        Write("run/Mods/dropped.json", "x", minute: 1);

        Update();

        Assert.Equal("new", File.ReadAllText(_temp.PathTo("run/game.dll")));
        Assert.False(File.Exists(_temp.PathTo("run/Mods/dropped.json")));
    }

    [Fact]
    public void Update_Keeps_What_The_Game_Wrote()
    {
        Write("build/content/content.manifest", "built", minute: 1);
        Write("run/content/content.manifest", "cooked in play", minute: 2);
        Write("run/content/objects/abc", "x", minute: 2);
        Write("run/Exports/dump.json", "x", minute: 2);

        Update();

        Assert.Equal("cooked in play", File.ReadAllText(_temp.PathTo("run/content/content.manifest")));
        Assert.True(File.Exists(_temp.PathTo("run/content/objects/abc")));
        Assert.True(File.Exists(_temp.PathTo("run/Exports/dump.json")));
    }

    private void Update() => RunCopy.Update(_temp.PathTo("build"), _temp.PathTo("run"));

    private void Write(string relative, string text, int minute) =>
        File.SetLastWriteTimeUtc(_temp.Write(relative, text), new DateTime(2026, 1, 1, 0, minute, 0, DateTimeKind.Utc));
}
