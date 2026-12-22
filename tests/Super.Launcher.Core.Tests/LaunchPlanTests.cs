using static Super.Launcher.Tests.TestPaths;

namespace Super.Launcher.Tests;

public class LaunchPlanTests
{
    private static readonly RepoPaths Paths = TestGame.Paths;

    private static readonly RepoPaths Erdenstone = new(P(@"C:\repo\erdenstone"), new GameProfile
    {
        Name = "Erdenstone",
        GameProject = "src/Erdenstone/Erdenstone.csproj",
        LibraryProjects = ["src/EventBus/EventBus.csproj", "src/Erdenstone.Core/Erdenstone.Core.csproj", "src/Artmann.Terminal/Artmann.Terminal.csproj"],
    });

    private static LaunchState State(string saved = "stamp", string savedRestore = "stamp", bool cooked = true) =>
        new("stamp", saved, savedRestore, cooked ? null : "no content.dev.json");

    // Trains' one library and the game.
    private static SourceState Sources(string library, string game, string savedLibrary, string savedGame) =>
        new SourceState([new LibrarySource(Paths.LibraryFolders[0], Paths.SourcesStampFile("library", "Debug"), library, savedLibrary)], game, savedGame);

    // Erdenstone's libraries in order, each as (now, saved), and the game.
    private static SourceState Libraries(string game, string savedGame, params (string Now, string Saved)[] libraries) =>
        new(libraries.Select((library, index) => new LibrarySource(
            Erdenstone.LibraryFolders[index],
            Erdenstone.LibraryStampFile(Erdenstone.Profile.Libraries[index], "Debug"),
            library.Now,
            library.Saved)).ToList(), game, savedGame);

    [Fact]
    public void Only_Changed_Libraries_Build()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Erdenstone, State() with
        {
            Sources = Libraries("g2", "g", ("e", "e"), ("s2", "s"), ("t", "t")),
        });

        Assert.Equal(["Build Erdenstone.Core", "Build game"], plan.Build.Select(step => step.Label));
        Assert.Equal(Erdenstone.LibraryFolders[1], plan.Build[0].Arguments[1]);
    }

    [Fact]
    public void Several_Libraries_Are_Labeled_By_Project()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Erdenstone, State() with
        {
            Sources = Libraries("g2", "g", ("e2", "e"), ("s2", "s"), ("t2", "t")),
        });

        Assert.Equal(["Build EventBus", "Build Erdenstone.Core", "Build Artmann.Terminal", "Build game"], plan.Build.Select(step => step.Label));
    }

    [Fact]
    public void Full_Build_Writes_Every_Library_Stamp()
    {
        var plan = LaunchPlan.Create(new LaunchSettings { ForceFullBuild = true }, Erdenstone, State() with
        {
            Sources = Libraries("g", "g", ("e", "e"), ("s", "s"), ("t", "t")),
        });

        var step = Assert.Single(plan.Build);
        Assert.Equal("Full build", step.Label);
        Assert.Equal(4, step.SourceStamps!.Count);
        Assert.Equal("s", step.SourceStamps[Erdenstone.LibraryStampFile("src/Erdenstone.Core/Erdenstone.Core.csproj", "Debug")]);
        Assert.Equal("t", step.SourceStamps[Erdenstone.LibraryStampFile("src/Artmann.Terminal/Artmann.Terminal.csproj", "Debug")]);
        Assert.Equal("g", step.SourceStamps[Erdenstone.SourcesStampFile("game", "Debug")]);
    }

    [Fact]
    public void Editing_First_Library_Changes_Later_Stamps()
    {
        using var repo = NewRepo();
        var paths = RepoAt(repo.Root);
        var before = LaunchPlan.Sources(paths, "Debug");

        repo.Write(Path.Combine("libs", "A", "file.cs"), "changed");
        var after = LaunchPlan.Sources(paths, "Debug");

        Assert.NotEqual(before.Libraries[0].Now, after.Libraries[0].Now);
        Assert.NotEqual(before.Libraries[1].Now, after.Libraries[1].Now);
        Assert.NotEqual(before.Game, after.Game);
    }

    [Fact]
    public void Editing_Last_Library_Keeps_Earlier_Stamps()
    {
        using var repo = NewRepo();
        var paths = RepoAt(repo.Root);
        var before = LaunchPlan.Sources(paths, "Debug");

        repo.Write(Path.Combine("libs", "B", "file.cs"), "changed");
        var after = LaunchPlan.Sources(paths, "Debug");

        Assert.Equal(before.Libraries[0].Now, after.Libraries[0].Now);
        Assert.NotEqual(before.Libraries[1].Now, after.Libraries[1].Now);
    }

    private static RepoPaths RepoAt(string root) => new(root, new GameProfile
    {
        Name = "Test",
        GameProject = "src/Game/Game.csproj",
        LibraryProjects = ["libs/A/A.csproj", "libs/B/B.csproj"],
    });

    // A repo with a game folder and two library folders, each holding one file.
    private static TempFolder NewRepo()
    {
        var repo = new TempFolder();
        foreach (string folder in new[] { "src/Game", "libs/A", "libs/B" })
        {
            repo.Write(Path.Combine(folder, "file.cs"), "x");
        }

        return repo;
    }

    [Fact]
    public void Builds_Leave_Out_The_Browser_Shaders()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State());

        Assert.All([.. plan.Build, .. plan.Fallback], step => Assert.Contains("-p:SuperWebShaders=false", step.Arguments));
    }

    [Fact]
    public void Unchanged_Run_Builds_Library_And_Game_Only()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State());

        Assert.Equal(["Build library", "Build game"], plan.Build.Select(step => step.Label));
        Assert.All(plan.Build, step => Assert.Contains("--no-dependencies", step.Arguments));
        Assert.All(plan.Build, step => Assert.Contains("--no-restore", step.Arguments));
        Assert.Contains("-p:TrainsSkipCook=true", plan.Build[1].Arguments);
        Assert.Single(plan.Fallback);
        Assert.True(plan.Fallback[0].WritesStamp);
    }

    [Fact]
    public void Unchanged_Sources_Skip_Both_Steps()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State() with { Sources = Sources("e", "g", "e", "g") });

        Assert.Empty(plan.Build);
        Assert.Contains("up to date", plan.Summary);
    }

    [Fact]
    public void Changed_Game_Skips_Library()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State() with { Sources = Sources("e", "g2", "e", "g") });

        var step = Assert.Single(plan.Build);
        Assert.Equal("Build game", step.Label);
        Assert.Equal("g2", step.SourceStamps![Paths.SourcesStampFile("game", "Debug")]);
    }

    [Fact]
    public void Changed_Library_Builds_Both()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State() with { Sources = Sources("e2", "g2", "e", "g") });

        Assert.Equal(["Build library", "Build game"], plan.Build.Select(step => step.Label));
    }

    [Fact]
    public void No_Saved_Sources_Builds_Both()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State() with { Sources = Sources("", "", "", "") });

        Assert.Equal(2, plan.Build.Count);
    }

    [Fact]
    public void Full_Build_Ignores_Sources()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State(saved: "old") with { Sources = Sources("e", "g", "e", "g") });

        var step = Assert.Single(plan.Build);
        Assert.Equal("Full build", step.Label);
        Assert.Equal(2, step.SourceStamps!.Count);
    }

    [Fact]
    public void Fast_Build_Off_Always_Builds_Everything()
    {
        var paths = TestGame.Paths with { Profile = new GameProfile { Name = "X", GameProject = "src/X.csproj", FastBuild = false } };

        var plan = LaunchPlan.Create(new LaunchSettings(), paths, State() with { Sources = Sources("e", "g", "e", "g") });

        var step = Assert.Single(plan.Build);
        Assert.Equal("Full build", step.Label);
        Assert.Empty(plan.Fallback);
    }

    [Fact]
    public void Fast_Build_Is_Quiet()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State());

        Assert.All(plan.Build, step => Assert.True(step.Quiet));
    }

    [Fact]
    public void Changed_Stamp_Builds_Everything()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State(saved: "old"));

        var step = Assert.Single(plan.Build);
        Assert.Equal(["build", Paths.GameFolder, "-c", "Debug", "-p:SuperWebShaders=false", "-nologo", "-v:q"], step.Arguments);
        Assert.True(step.WritesStamp);
        Assert.Empty(plan.Fallback);
        Assert.Contains("changed", plan.Summary);
    }

    [Fact]
    public void First_Run_Builds_Everything()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State(saved: ""));

        Assert.Contains("first run", plan.Summary);
        Assert.Empty(plan.Fallback);
    }

    [Fact]
    public void Missing_Content_Builds_Everything()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State(cooked: false));

        Assert.Contains("no cooked content: no content.dev.json", plan.Summary);
    }

    [Fact]
    public void Forced_Full_Build_Ignores_Stamp()
    {
        var plan = LaunchPlan.Create(new LaunchSettings { ForceFullBuild = true }, Paths, State());

        Assert.Single(plan.Build);
        Assert.Empty(plan.Fallback);
    }

    [Fact]
    public void Release_Builds_And_Runs_Release()
    {
        var plan = LaunchPlan.Create(new LaunchSettings { Release = true }, Paths, State());

        Assert.All(plan.Build, step => Assert.Contains("Release", step.Arguments));
        Assert.Equal(Paths.GameExe("Release"), plan.Game.FileName);
        Assert.Equal(Paths.BuildStampFile("Release"), plan.StampFile);
        Assert.NotEqual(Paths.BuildStampFile("Debug"), plan.StampFile);
    }

    [Fact]
    public void Run_Starts_The_Exe_With_Tiered_Jit()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State());

        Assert.Equal(Paths.GameExe("Debug"), plan.Game.FileName);
        Assert.Equal("1", plan.Game.Environment["DOTNET_TieredCompilation"]);
    }

    [Fact]
    public void The_Game_Is_Told_The_Repos_Root()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State());

        Assert.Equal(Paths.Root, plan.Game.Environment["TRAINS_SOURCE"]);
    }

    [Fact]
    public void Tiered_Jit_Off_Leaves_Environment_Alone()
    {
        var plan = LaunchPlan.Create(new LaunchSettings { TieredJit = false }, Paths, State());

        Assert.False(plan.Game.Environment.ContainsKey("DOTNET_TieredCompilation"));
    }

    [Fact]
    public void Gpu_Crash_Dumps_Load_The_Layer()
    {
        var plan = LaunchPlan.Create(new LaunchSettings { GpuCrashDumps = true }, Paths, State());

        Assert.Equal(LaunchPlan.CrashDiagnosticLayer, plan.Game.Environment["VK_INSTANCE_LAYERS"]);
        Assert.Equal(Path.Combine(Paths.Root, "logs", "gpu"), plan.Game.Environment["CDL_OUTPUT_PATH"]);
    }

    [Fact]
    public void Gpu_Crash_Dumps_Off_Leaves_Environment_Alone()
    {
        var plan = LaunchPlan.Create(new LaunchSettings(), Paths, State());

        Assert.False(plan.Game.Environment.ContainsKey("VK_INSTANCE_LAYERS"));
    }

    [Fact]
    public void Hot_Reload_Skips_Restore_When_Unchanged()
    {
        var plan = LaunchPlan.Create(new LaunchSettings { Mode = LaunchMode.HotReload }, Paths, State());

        Assert.Empty(plan.Build);
        Assert.Equal("dotnet", plan.Game.FileName);
        Assert.Equal(["watch", "--project", Paths.GameFolder, "--non-interactive", "--no-restore", "--"], plan.Game.Arguments);
        Assert.Equal("true", plan.Game.Environment["TrainsSkipCook"]);
    }

    [Fact]
    public void Hot_Reload_Restores_When_Changed()
    {
        var plan = LaunchPlan.Create(new LaunchSettings { Mode = LaunchMode.HotReload }, Paths, State(savedRestore: "old"));

        var step = Assert.Single(plan.Build);
        Assert.Equal("restore", step.Arguments[0]);
        Assert.True(step.WritesStamp);
        Assert.Equal(Paths.RestoreStampFile, plan.StampFile);
    }

    [Fact]
    public void Hot_Reload_Cooks_When_Nothing_Is_Cooked()
    {
        var plan = LaunchPlan.Create(new LaunchSettings { Mode = LaunchMode.HotReload }, Paths, State(cooked: false));

        Assert.Empty(plan.Build);
        Assert.False(plan.Game.Environment.ContainsKey("TrainsSkipCook"));
    }

    [Fact]
    public void Load_Save_Passes_Load_After_The_Separator()
    {
        var plan = LaunchPlan.Create(new LaunchSettings { Mode = LaunchMode.LoadSave }, Paths, State());

        var arguments = plan.Game.Arguments.ToList();
        Assert.True(arguments.IndexOf("--load") > arguments.IndexOf("--"));
    }

    [Fact]
    public void Hot_Reload_Ignores_Release()
    {
        var plan = LaunchPlan.Create(new LaunchSettings { Mode = LaunchMode.HotReload, Release = true }, Paths, State());

        Assert.DoesNotContain("Release", plan.Game.Arguments);
    }

    [Fact]
    public void Restart_Slot_Isolates_Build_And_Reuses_Saves()
    {
        var slot = Paths with { RestartSlot = true };
        var plan = LaunchPlan.Create(new LaunchSettings(), slot, State(saved: ""), restarting: true);

        Assert.Equal(new[] { "--artifacts-path", slot.ArtifactsPath }, Assert.Single(plan.Build).Arguments.TakeLast(2));
        Assert.Equal(P(@"C:\repo\trains\src\bin\restart\bin\Trains.Super\debug\Trains.Super") + Platform.ExecutableSuffix, plan.Game.FileName);
        Assert.NotEqual(Paths.BuildStampFile("Debug"), plan.StampFile);
        Assert.Equal(Paths.SaveFolder("Debug"), slot.SaveFolder("Debug"));
    }

    [Fact]
    public void Watched_Restart_Builds_Before_Starting_Watch()
    {
        var slot = Paths with { RestartSlot = true };
        var settings = new LaunchSettings { Mode = LaunchMode.LoadSave };
        var plan = LaunchPlan.Create(settings, slot, State(savedRestore: "", cooked: false), restarting: true);

        Assert.Equal(["restore", "build"], plan.Build.Select(step => step.Arguments[0]));
        Assert.All(plan.Build, step => Assert.Contains(slot.ArtifactsPath, step.Arguments));
        Assert.DoesNotContain("-p:TrainsSkipCook=true", plan.Build[1].Arguments);
        Assert.Equal("true", plan.Game.Environment["TrainsSkipCook"]);
        Assert.Equal("false", plan.Game.Environment["SuperWebShaders"]);
        Assert.Equal(new[] { "--artifacts-path", slot.ArtifactsPath, "--", "--load" }, plan.Game.Arguments.TakeLast(4));
    }

    [Fact]
    public void Publish_Is_Self_Contained_Release()
    {
        var plan = PublishPlan.Create(Paths, new DateTime(2026, 11, 27), "abc1234");

        Assert.Equal(
            ["publish", Paths.GameFolder, "-c", "Release", "-r", Platform.PublishRuntimeId, "--self-contained", "-o", Paths.PublishFolder, "-nologo", "-v:q"],
            plan.Publish.Arguments);
        Assert.EndsWith(P(@"dist\Trains-2026-11-27-abc1234.zip"), plan.ZipPath);
        Assert.Contains("--screenshot", plan.SmokeTest.Arguments);
    }
}
