using static Super.Launcher.Tests.TestPaths;

namespace Super.Launcher.Tests;

public class SettingsAndPathsTests
{
    [Fact]
    public void Settings_Round_Trip()
    {
        using var temp = new TempFolder();
        // In a folder that doesn't exist yet: Save makes it.
        string file = Path.Combine(temp.Root, "Trains", "settings.json");
        new LaunchSettings
        {
            Mode = LaunchMode.LoadSave,
            Seed = "7",
            TieredJit = false,
            ExtraArgs = "--stats",
            ShowLogInfo = false,
            ShowLogWarnings = false,
            ShowLogErrors = false,
        }.Save(file);

        var loaded = LaunchSettings.Load(file);

        Assert.Equal(LaunchMode.LoadSave, loaded.Mode);
        Assert.Equal("7", loaded.Seed);
        Assert.False(loaded.TieredJit);
        Assert.Equal("--stats", loaded.ExtraArgs);
        Assert.False(loaded.ShowLogInfo);
        Assert.False(loaded.ShowLogWarnings);
        Assert.False(loaded.ShowLogErrors);
    }

    [Fact]
    public void Settings_Without_Log_Filters_Show_All_Levels()
    {
        using var temp = new TempFolder();

        var loaded = LaunchSettings.Load(temp.Write("settings.json", """{"Seed":"7"}"""));

        Assert.Equal("7", loaded.Seed);
        Assert.True(loaded.ShowLogInfo);
        Assert.True(loaded.ShowLogWarnings);
        Assert.True(loaded.ShowLogErrors);
    }

    [Fact]
    public void Broken_Settings_Give_Defaults()
    {
        using var temp = new TempFolder();

        Assert.Equal(LaunchMode.Run, LaunchSettings.Load(temp.Write("settings.json", "{ not json")).Mode);
    }

    [Fact]
    public void Release_Applies_To_Run_Only()
    {
        Assert.Equal("Release", new LaunchSettings { Release = true }.Configuration);
        Assert.Equal("Debug", new LaunchSettings { Release = true, Mode = LaunchMode.HotReload }.Configuration);
    }

    [Fact]
    public void Debug_Shares_Stamp_With_Run_Script()
    {
        var paths = TestGame.Paths;

        Assert.Equal(P(@"C:\repo\trains\src\obj\super.stamp"), paths.BuildStampFile("Debug"));
        Assert.Equal(P(@"C:\repo\trains\src\obj\super.Release.stamp"), paths.BuildStampFile("Release"));
        Assert.Equal(P(@"C:\repo\super"), paths.Super);
    }

    [Fact]
    public void Find_Walks_Up_To_The_Repo()
    {
        using var repo = new TempFolder();
        repo.Write(GameProfile.FileName, "{}");
        string deep = Directory.CreateDirectory(Path.Combine(repo.Root, "launcher", "bin", "Debug")).FullName;

        Assert.Equal(repo.Root, RepoPaths.FindRoot(deep));
    }

    [Fact]
    public void Profile_Needs_A_Name_And_Game_Project()
    {
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => TestGame.Load("{ \"name\": \"X\" }"));
    }

    [Fact]
    public void Profile_Reads_Configurations()
    {
        var configuration = Assert.Single(TestGame.Load("""
            { "name": "X", "gameProject": "x.csproj",
              "configurations": [ { "name": "Lake", "description": "Water", "arguments": ["--scenario", "lake"], "mode": "Run", "seed": "42" } ] }
            """).Configurations);

        Assert.Equal("Lake", configuration.Name);
        Assert.Equal(["--scenario", "lake"], configuration.Arguments);
        Assert.Equal(LaunchMode.Run, configuration.Mode);
        Assert.Equal("42", configuration.Seed);
        Assert.Null(configuration.Release);
    }

    [Fact]
    public void Profile_Reads_Settings_Tabs()
    {
        var settings = TestGame.Load("""
            { "name": "X", "gameProject": "x.csproj",
              "settings": {
                "tabs": [ { "name": "Game", "file": "game.json", "tips": { "level": "How fine.", "audio.mode": "Channels." } }, { "name": "Dev", "file": "dev.json", "overrides": "game.json" } ],
                "choices": { "level": ["Low", "High"], "audio.mode": ["Mono"] } } }
            """).Settings!;

        Assert.Equal([SettingsKind.File, SettingsKind.Overrides], settings.Tabs.Select(tab => tab.ResolvedKind));
        Assert.Equal(["Low", "High"], settings.ChoicesFor("graphics.level")!);
        Assert.Equal(["Mono"], settings.ChoicesFor("audio.mode")!);
        Assert.Null(settings.ChoicesFor("video.mode"));
        Assert.True(settings.IsHidden("kind"));
        Assert.Equal("How fine.", settings.Tabs[0].TipFor("graphics.level"));
        Assert.Equal("Channels.", settings.Tabs[0].TipFor("audio.mode"));
        Assert.Null(settings.Tabs[0].TipFor("video.mode"));
        Assert.Null(settings.Tabs[1].TipFor("graphics.level"));
    }

    [Fact]
    public void Profile_Refuses_A_Settings_Tab_Without_A_File()
    {
        var error = Assert.ThrowsAny<System.Text.Json.JsonException>(() => TestGame.Load("""
            { "name": "X", "gameProject": "x.csproj", "settings": { "tabs": [ { "name": "Game" } ] } }
            """));

        Assert.Contains("every settings tab needs", error.Message);
    }

    [Fact]
    public void Profile_Reads_Switches()
    {
        var item = Assert.Single(TestGame.Load("""
            { "name": "X", "gameProject": "x.csproj",
              "switches": [ { "name": "Stats", "description": "Frame times", "arguments": ["--stats"] } ] }
            """).Switches);

        Assert.Equal("Stats", item.Name);
        Assert.Equal("Frame times", item.Description);
        Assert.Equal(["--stats"], item.Arguments);
    }

    [Fact]
    public void Profile_Reads_Renderers()
    {
        var renderer = Assert.Single(TestGame.Load("""
            { "name": "X", "gameProject": "x.csproj", "renderers": [ { "name": "Vulkan", "arguments": ["--gpu", "vulkan"] } ] }
            """).Renderers);

        Assert.Equal("Vulkan", renderer.Name);
        Assert.Equal(["--gpu", "vulkan"], renderer.Arguments);
    }

    [Fact]
    public void Profile_Refuses_Two_Switches_With_One_Name()
    {
        var error = Assert.ThrowsAny<System.Text.Json.JsonException>(() => TestGame.Load("""
            { "name": "X", "gameProject": "x.csproj", "switches": [ { "name": "Stats" }, { "name": "Stats" } ] }
            """));

        Assert.Contains("two switches are named \"Stats\"", error.Message);
    }

    [Fact]
    public void Profile_Refuses_Two_Configurations_With_One_Name()
    {
        var error = Assert.ThrowsAny<System.Text.Json.JsonException>(() => TestGame.Load("""
            { "name": "X", "gameProject": "x.csproj", "configurations": [ { "name": "Lake" }, { "name": "Lake" } ] }
            """));

        Assert.Contains("two configurations are named \"Lake\"", error.Message);
    }

    [Fact]
    public void Profile_Defaults_Come_From_The_Project_And_Name()
    {
        var profile = new GameProfile { Name = "Stratagem", GameProject = "src/Stratagem.Super.csproj" };
        var paths = new RepoPaths(P(@"C:\repo\stratagem"), profile);

        Assert.Equal("Stratagem.Super", profile.ResolvedExeName);
        Assert.Equal("STRATAGEM", profile.ResolvedEnvPrefix);
        Assert.Equal(P(@"C:\repo\stratagem\src"), paths.GameFolder);
        Assert.Empty(paths.LibraryFolders);
        Assert.Equal(
            [P(@"C:\repo\stratagem\Directory.Build.props"), P(@"C:\repo\stratagem\src\Stratagem.Super.csproj")],
            paths.ProjectFiles);
    }

    [Fact]
    public void Library_Projects_Follow_The_Library_Project_In_Order()
    {
        var profile = new GameProfile
        {
            Name = "Erdenstone",
            GameProject = "src/Erdenstone/Erdenstone.csproj",
            LibraryProject = "src/Core/Core.csproj",
            LibraryProjects = ["src/EventBus/EventBus.csproj", "src/Terminal/Terminal.csproj"],
        };
        var paths = new RepoPaths(P(@"C:\repo\erdenstone"), profile);

        Assert.Equal(
            [P(@"C:\repo\erdenstone\src\Core"), P(@"C:\repo\erdenstone\src\EventBus"), P(@"C:\repo\erdenstone\src\Terminal")],
            paths.LibraryFolders);
        Assert.Equal(
            [
                P(@"C:\repo\erdenstone\Directory.Build.props"),
                P(@"C:\repo\erdenstone\src\Erdenstone\Erdenstone.csproj"),
                P(@"C:\repo\erdenstone\src\Core\Core.csproj"),
                P(@"C:\repo\erdenstone\src\EventBus\EventBus.csproj"),
                P(@"C:\repo\erdenstone\src\Terminal\Terminal.csproj"),
            ],
            paths.ProjectFiles);
    }

    [Fact]
    public void Library_Stamps_Keep_Trains_Name_For_LibraryProject()
    {
        var profile = new GameProfile
        {
            Name = "Erdenstone",
            GameProject = "src/Erdenstone/Erdenstone.csproj",
            LibraryProject = "src/Core/Core.csproj",
            LibraryProjects = ["src/EventBus/EventBus.csproj"],
        };
        var paths = new RepoPaths(P(@"C:\repo\erdenstone"), profile);

        Assert.Equal(paths.SourcesStampFile("library", "Debug"), paths.LibraryStampFile("src/Core/Core.csproj", "Debug"));
        Assert.Equal(paths.SourcesStampFile("library-EventBus", "Release"), paths.LibraryStampFile("src/EventBus/EventBus.csproj", "Release"));
    }

    [Theory]
    [InlineData(@"C:\x\A.cs(3,5): error CS1002: ; expected", LogKind.Error)]
    [InlineData("MSBUILD : error MSB1009: Project file does not exist.", LogKind.Error)]
    [InlineData("Unhandled exception. System.Exception: boom", LogKind.Error)]
    [InlineData(@"C:\x\A.cs(3,5): warning CS0168: unused", LogKind.Warning)]
    [InlineData("seed 42", LogKind.Output)]
    public void Log_Lines_Are_Classified(string text, LogKind kind)
    {
        Assert.Equal(kind, LogLine.Classify(text));
    }

    [Fact]
    public void Locked_Dll_Errors_Are_Spotted()
    {
        Assert.True(LogLine.IsLockedFile("error MSB3027: Could not copy"));
        Assert.False(LogLine.IsLockedFile("error CS1002"));
    }
}
