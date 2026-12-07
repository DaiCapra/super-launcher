namespace Super.Launcher.Tests;

public class SettingsAndPathsTests
{
    [Fact]
    public void Settings_Round_Trip()
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "settings.json");
        try
        {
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
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }

    [Fact]
    public void Settings_Without_Log_Filters_Show_All_Levels()
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, """{"Seed":"7"}""");

            var loaded = LaunchSettings.Load(file);

            Assert.Equal("7", loaded.Seed);
            Assert.True(loaded.ShowLogInfo);
            Assert.True(loaded.ShowLogWarnings);
            Assert.True(loaded.ShowLogErrors);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Broken_Settings_Give_Defaults()
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "{ not json");

            Assert.Equal(LaunchMode.Run, LaunchSettings.Load(file).Mode);
        }
        finally
        {
            File.Delete(file);
        }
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

        Assert.Equal(@"C:\repo\trains\src\obj\super.stamp", paths.BuildStampFile("Debug"));
        Assert.Equal(@"C:\repo\trains\src\obj\super.Release.stamp", paths.BuildStampFile("Release"));
        Assert.Equal(@"C:\repo\super", paths.Super);
    }

    [Fact]
    public void Find_Walks_Up_To_The_Repo()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        string deep = Path.Combine(root, "launcher", "bin", "Debug");
        try
        {
            Directory.CreateDirectory(deep);
            File.WriteAllText(Path.Combine(root, GameProfile.FileName), "{}");

            Assert.Equal(root, RepoPaths.FindRoot(deep));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Profile_Needs_A_Name_And_Game_Project()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, GameProfile.FileName), "{ \"name\": \"X\" }");

            Assert.ThrowsAny<System.Text.Json.JsonException>(() => GameProfile.Load(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Profile_Reads_Configurations()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, GameProfile.FileName), """
                { "name": "X", "gameProject": "x.csproj",
                  "configurations": [ { "name": "Lake", "description": "Water", "arguments": ["--scenario", "lake"], "mode": "Run", "seed": "42" } ] }
                """);

            var configuration = Assert.Single(GameProfile.Load(root).Configurations);

            Assert.Equal("Lake", configuration.Name);
            Assert.Equal(["--scenario", "lake"], configuration.Arguments);
            Assert.Equal(LaunchMode.Run, configuration.Mode);
            Assert.Equal("42", configuration.Seed);
            Assert.Null(configuration.Release);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Profile_Reads_Settings_Tabs()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, GameProfile.FileName), """
                { "name": "X", "gameProject": "x.csproj",
                  "settings": {
                    "tabs": [ { "name": "Game", "file": "game.json" }, { "name": "Dev", "file": "dev.json", "overrides": "game.json" } ],
                    "choices": { "level": ["Low", "High"], "audio.mode": ["Mono"] } } }
                """);

            var settings = GameProfile.Load(root).Settings!;

            Assert.Equal([SettingsPages.File, SettingsPages.Overrides], settings.Tabs.Select(tab => tab.ResolvedKind));
            Assert.Equal(["Low", "High"], settings.ChoicesFor("graphics.level"));
            Assert.Equal(["Mono"], settings.ChoicesFor("audio.mode"));
            Assert.Null(settings.ChoicesFor("video.mode"));
            Assert.True(settings.IsHidden("kind"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Profile_Refuses_A_Settings_Tab_Without_A_File()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, GameProfile.FileName), """
                { "name": "X", "gameProject": "x.csproj", "settings": { "tabs": [ { "name": "Game" } ] } }
                """);

            var error = Assert.ThrowsAny<System.Text.Json.JsonException>(() => GameProfile.Load(root));
            Assert.Contains("every settings tab needs", error.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Profile_Refuses_Two_Configurations_With_One_Name()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, GameProfile.FileName), """
                { "name": "X", "gameProject": "x.csproj", "configurations": [ { "name": "Lake" }, { "name": "Lake" } ] }
                """);

            var error = Assert.ThrowsAny<System.Text.Json.JsonException>(() => GameProfile.Load(root));
            Assert.Contains("two configurations are named \"Lake\"", error.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Profile_Defaults_Come_From_The_Project_And_Name()
    {
        var profile = new GameProfile { Name = "Stratagem", GameProject = "src/Stratagem.Super.csproj" };
        var paths = new RepoPaths(@"C:\repo\stratagem", profile);

        Assert.Equal("Stratagem.Super", profile.ResolvedExeName);
        Assert.Equal("STRATAGEM", profile.ResolvedEnvPrefix);
        Assert.Equal(@"C:\repo\stratagem\src", paths.GameFolder);
        Assert.Empty(paths.LibraryFolders);
        Assert.Equal(
            [@"C:\repo\stratagem\Directory.Build.props", @"C:\repo\stratagem\src\Stratagem.Super.csproj"],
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
        var paths = new RepoPaths(@"C:\repo\erdenstone", profile);

        Assert.Equal(
            [@"C:\repo\erdenstone\src\Core", @"C:\repo\erdenstone\src\EventBus", @"C:\repo\erdenstone\src\Terminal"],
            paths.LibraryFolders);
        Assert.Equal(
            [
                @"C:\repo\erdenstone\Directory.Build.props",
                @"C:\repo\erdenstone\src\Erdenstone\Erdenstone.csproj",
                @"C:\repo\erdenstone\src\Core\Core.csproj",
                @"C:\repo\erdenstone\src\EventBus\EventBus.csproj",
                @"C:\repo\erdenstone\src\Terminal\Terminal.csproj",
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
        var paths = new RepoPaths(@"C:\repo\erdenstone", profile);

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
