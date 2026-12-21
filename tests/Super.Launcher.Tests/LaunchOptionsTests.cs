namespace Super.Launcher.Tests;

public sealed class LaunchOptionsTests
{
    [Fact]
    public void FindsTheGameFromAnArgument()
    {
        using var game = new TestGameFolder();
        var options = LaunchOptions.Parse([game.Root], Path.GetTempPath());

        Assert.Null(options.Error);
        Assert.Equal(game.Root, options.Root);
        Assert.Equal("Test", options.Paths!.Profile.Name);
        Assert.False(options.Background);
    }

    [Fact]
    public void FindsTheGameFromTheCurrentFolder()
    {
        using var game = new TestGameFolder();
        var options = LaunchOptions.Parse(["--background"], game.Root);

        Assert.Equal(game.Root, options.Root);
        Assert.True(options.Background);
    }

    [Fact]
    public void SendKeepsTheRestOfTheLineAsTheCommand()
    {
        using var game = new TestGameFolder();
        var options = LaunchOptions.Parse([game.Root, "--send", "play", "now"], Path.GetTempPath());

        Assert.Equal("play now", options.Command);
        Assert.Equal(game.Root, options.Root);
        Assert.Null(options.Paths);
    }

    [Fact]
    public void ReportsAFolderWithoutLauncherJson()
    {
        var options = LaunchOptions.Parse([Path.GetTempPath()], Path.GetTempPath());

        Assert.Null(options.Root);
        Assert.Contains("launcher.json", options.Error);
    }

    [Fact]
    public void ReportsABrokenLauncherJson()
    {
        using var game = new TestGameFolder("{ not json");
        var options = LaunchOptions.Parse([game.Root], Path.GetTempPath());

        Assert.NotNull(options.Error);
        Assert.Null(options.Paths);
    }
}
