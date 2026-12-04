namespace Super.Launcher.Tests;

public class GameArgumentsTests
{
    [Fact]
    public void Defaults_Give_No_Arguments()
    {
        Assert.Empty(GameArguments.For(new LaunchSettings()));
    }

    [Fact]
    public void Settings_Become_Flags()
    {
        var settings = new LaunchSettings
        {
            Seed = " 42 ",
            Graphics = "high",
            DebugChannels = "grid,paths",
        };

        Assert.Equal(
            ["--seed", "42", "--graphics", "high", "--debug", "grid,paths"],
            GameArguments.For(settings));
    }

    [Fact]
    public void Profile_File_Resolves_From_Repo()
    {
        var settings = new LaunchSettings { Graphics = "data/ultra-medium-probes.json" };
        var root = System.IO.Path.GetTempPath();
        Assert.Equal(["--graphics", System.IO.Path.Combine(root, "data", "ultra-medium-probes.json")],
            GameArguments.For(settings, root));
    }

    [Fact]
    public void Extra_Arguments_Come_Last()
    {
        var settings = new LaunchSettings { Seed = "1", ExtraArgs = "--stats --vsync" };

        Assert.Equal(["--seed", "1", "--stats", "--vsync"], GameArguments.For(settings));
    }

    [Fact]
    public void Picked_Configuration_Arguments_Come_Before_Extra_Arguments()
    {
        var game = new GameProfile { Configurations = [new LaunchConfiguration { Name = "Lake", Arguments = ["--scenario", "lake"] }] };
        var settings = new LaunchSettings { Seed = "1", ConfigurationName = "Lake", ExtraArgs = "--stats" };

        Assert.Equal(["--seed", "1", "--scenario", "lake", "--stats"], GameArguments.For(settings, null, game));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Gone")]
    public void No_Or_Unknown_Configuration_Adds_Nothing(string name)
    {
        var game = new GameProfile { Configurations = [new LaunchConfiguration { Name = "Lake", Arguments = ["--scenario", "lake"] }] };

        Assert.Empty(GameArguments.For(new LaunchSettings { ConfigurationName = name }, null, game));
    }

    [Fact]
    public void Picking_A_Configuration_Fills_Only_The_Fields_It_Sets()
    {
        var configuration = new LaunchConfiguration { Name = "Small", Seed = "42", Mode = LaunchMode.Run };
        var settings = configuration.ApplyTo(new LaunchSettings { Mode = LaunchMode.HotReload, DebugChannels = "grid", Seed = "7" });

        Assert.Equal("Small", settings.ConfigurationName);
        Assert.Equal("42", settings.Seed);
        Assert.Equal(LaunchMode.Run, settings.Mode);
        Assert.Equal("grid", settings.DebugChannels);
    }

    [Fact]
    public void Split_Keeps_Quoted_Parts()
    {
        Assert.Equal(["--screenshot", @"C:\a b\shot.png", "--ticks", "10"],
            GameArguments.Split(@"--screenshot ""C:\a b\shot.png""  --ticks 10"));
    }

    [Fact]
    public void Split_Keeps_Empty_Quotes()
    {
        Assert.Equal(["--x", ""], GameArguments.Split(@"--x """""));
    }

    [Fact]
    public void Split_Of_Blank_Is_Empty()
    {
        Assert.Empty(GameArguments.Split("   "));
    }
}
