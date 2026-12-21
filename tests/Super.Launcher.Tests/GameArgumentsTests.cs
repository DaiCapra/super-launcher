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

    [Fact]
    public void Ticked_Switches_Add_Their_Arguments_After_The_Configuration()
    {
        var game = new GameProfile
        {
            Configurations = [new LaunchConfiguration { Name = "Lake", Arguments = ["--scenario", "lake"] }],
            Switches =
            [
                new LaunchSwitch { Name = "Stats", Arguments = ["--stats"] },
                new LaunchSwitch { Name = "Fog", Arguments = ["--fog", "thick"] },
                new LaunchSwitch { Name = "Rain", Arguments = ["--rain"] },
            ],
        };
        var settings = new LaunchSettings { ConfigurationName = "Lake", Switches = ["Rain", "Stats", "Gone"], ExtraArgs = "--vsync" };

        Assert.Equal(["--scenario", "lake", "--stats", "--rain", "--vsync"], GameArguments.For(settings, null, game));
    }

    [Theory]
    [InlineData("DirectX 12", "--gpu d3d12 --stats")]
    [InlineData("", "--stats")]
    [InlineData("Gone", "--stats")]
    public void The_Picked_Renderer_Adds_Its_Arguments(string name, string expected)
    {
        var game = new GameProfile
        {
            Renderers =
            [
                new LaunchSwitch { Name = "Vulkan", Arguments = ["--gpu", "vulkan"] },
                new LaunchSwitch { Name = "DirectX 12", Arguments = ["--gpu", "d3d12"] },
            ],
        };

        var arguments = GameArguments.For(new LaunchSettings { Renderer = name, ExtraArgs = "--stats" }, null, game);

        Assert.Equal(expected, string.Join(" ", arguments));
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

    private static readonly GameProfile WithStarts = new()
    {
        Name = "Game",
        GameProject = "src/Game.csproj",
        Starts = new GameStarts { Normal = ["--menu"], QuickStart = [], Quickload = ["--quickload"] },
    };

    [Theory]
    [InlineData(StartKind.Normal, "--menu")]
    [InlineData(StartKind.QuickStart, null)]
    [InlineData(StartKind.Quickload, "--quickload")]
    public void The_Picked_Start_Adds_Its_Arguments(StartKind start, string? expected)
    {
        var arguments = GameArguments.For(new LaunchSettings { Start = start }, game: WithStarts);

        Assert.Equal(expected is null ? [] : [expected], arguments);
    }

    [Fact]
    public void Loading_The_Latest_Save_Ignores_The_Start()
    {
        var settings = new LaunchSettings { Mode = LaunchMode.LoadSave, Start = StartKind.Quickload };

        Assert.Equal(["--load"], GameArguments.For(settings, game: WithStarts));
    }

    [Fact]
    public void A_Restart_Into_A_New_World_Is_A_Quick_Start()
    {
        var settings = new LaunchSettings { Start = StartKind.Quickload, LoadOverride = false };

        Assert.Empty(GameArguments.For(settings, game: WithStarts));
    }

    [Fact]
    public void Starts_Load_From_Launcher_Json()
    {
        var starts = TestGame.Load("""{ "name": "Game", "gameProject": "src/Game.csproj", "starts": { "quickStart": [], "quickload": ["--quickload"] } }""").Starts!;

        Assert.False(starts.Has(StartKind.Normal));
        Assert.True(starts.Has(StartKind.QuickStart));
        Assert.Equal(["--quickload"], starts.Quickload!);
    }
}
