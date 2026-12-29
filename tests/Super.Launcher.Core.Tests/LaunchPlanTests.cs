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

    // The plan for Trains with nothing changed since its last build, but for what a test gives.
    private static LaunchPlan Plan(LaunchSettings? settings = null, LaunchState? state = null, RepoPaths? paths = null, bool restarting = false) =>
        LaunchPlan.Create(settings ?? new LaunchSettings(), paths ?? Paths, state ?? State(), restarting);

    private static LaunchState State(string saved = "stamp", string savedRestore = "stamp", bool cooked = true, SourceState? sources = null) =>
        new("stamp", saved, savedRestore, cooked ? null : "no content.dev.json", sources);

    // Trains' one library and the game.
    private static SourceState Sources(string library, string game, string savedLibrary, string savedGame) =>
        new([new LibrarySource(Paths.LibraryFolders[0], Paths.SourcesStampFile("library", "Debug"), library, savedLibrary)], game, savedGame);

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
        var plan = Plan(state: State(sources: Libraries("g2", "g", ("e", "e"), ("s2", "s"), ("t", "t"))), paths: Erdenstone);

        var step = Assert.Single(plan.Build);
        Assert.Equal("Build Erdenstone.Core and game", step.Label);
        string project = FastBuildProject(step, Erdenstone);
        Assert.Contains("Erdenstone.Core.csproj", project);
        Assert.DoesNotContain("EventBus.csproj", project);
        Assert.True(project.IndexOf("Erdenstone.Core.csproj", StringComparison.Ordinal) < project.IndexOf("Erdenstone.csproj", StringComparison.Ordinal));
    }

    [Fact]
    public void Several_Libraries_Are_Labeled_By_Project()
    {
        var plan = Plan(state: State(sources: Libraries("g2", "g", ("e2", "e"), ("s2", "s"), ("t2", "t"))), paths: Erdenstone);

        Assert.Equal("Build EventBus, Erdenstone.Core, Artmann.Terminal and game", Assert.Single(plan.Build).Label);
    }

    [Fact]
    public void A_Fast_Build_Writes_The_Stamp_Of_Each_Project_It_Builds()
    {
        var plan = Plan(state: State(sources: Libraries("g2", "g", ("e", "e"), ("s2", "s"), ("t2", "t"))), paths: Erdenstone);

        var stamps = Assert.Single(plan.Build).SourceStamps!;
        Assert.Equal(3, stamps.Count);
        Assert.Equal("s2", stamps[Erdenstone.LibraryStampFile("src/Erdenstone.Core/Erdenstone.Core.csproj", "Debug")]);
        Assert.Equal("g2", stamps[Erdenstone.GameStampFile("Debug")]);
    }

    [Fact]
    public void Builds_Use_The_Build_Server()
    {
        Assert.All([.. Plan().Build, .. Plan().Fallback], step => Assert.Equal("1", step.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"]));
    }

    [Fact]
    public void The_Game_Runs_Above_Normal_Priority_And_Builds_Do_Not()
    {
        var plan = Plan();

        Assert.True(plan.Game.Raised);
        Assert.All(plan.Build, step => Assert.False(step.Raised));
    }

    // What MSBuild prints for a Message task.
    private static string MessageText(string task) => "  " + System.Xml.Linq.XElement.Parse(task).Attribute("Text")!.Value;

    // The text of the project a fast build step runs, which the step writes before it starts.
    private static string FastBuildProject(Command step, RepoPaths paths)
    {
        string file = paths.FastBuildProject("Debug");
        Assert.Equal(file, step.Arguments[1]);
        return step.Files![file];
    }

    [Fact]
    public void Full_Build_Writes_Every_Library_Stamp()
    {
        var plan = Plan(new() { ForceFullBuild = true }, State(sources: Libraries("g", "g", ("e", "e"), ("s", "s"), ("t", "t"))), paths: Erdenstone);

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
        var (before, after) = SourcesAroundEditOf("libs/A/file.cs");

        Assert.NotEqual(before.Libraries[0].Now, after.Libraries[0].Now);
        Assert.NotEqual(before.Libraries[1].Now, after.Libraries[1].Now);
        Assert.NotEqual(before.Game, after.Game);
    }

    [Fact]
    public void Editing_Last_Library_Keeps_Earlier_Stamps()
    {
        var (before, after) = SourcesAroundEditOf("libs/B/file.cs");

        Assert.Equal(before.Libraries[0].Now, after.Libraries[0].Now);
        Assert.NotEqual(before.Libraries[1].Now, after.Libraries[1].Now);
    }

    // The sources of a repo with a game and two libraries, each holding one file, before and after one of those changes.
    private static (SourceState Before, SourceState After) SourcesAroundEditOf(string file)
    {
        using var repo = new TempFolder();
        foreach (string folder in new[] { "src/Game", "libs/A", "libs/B" })
        {
            repo.Write($"{folder}/file.cs", "x");
        }

        var paths = new RepoPaths(repo.Root, new GameProfile
        {
            Name = "Test",
            GameProject = "src/Game/Game.csproj",
            LibraryProjects = ["libs/A/A.csproj", "libs/B/B.csproj"],
        });
        var before = LaunchPlan.Sources(paths, "Debug");
        repo.Write(file, "changed");
        return (before, LaunchPlan.Sources(paths, "Debug"));
    }

    [Fact]
    public void Excluded_Source_Folders_Do_Not_Change_The_Stamps()
    {
        using var repo = new TempFolder();
        repo.Write("src/Game/file.cs", "x");
        repo.Write("assets/sprite.png", "x");
        var paths = new RepoPaths(repo.Root, new GameProfile
        {
            Name = "Test",
            GameProject = "src/Game/Game.csproj",
            SourceFolders = ["assets"],
            SourceExcludes = ["assets/downloads"],
        });
        var before = LaunchPlan.Sources(paths, "Debug");
        repo.Write("assets/downloads/pack.zip", "x");

        Assert.Equal(before.Game, LaunchPlan.Sources(paths, "Debug").Game);

        repo.Write("assets/other.png", "x");

        Assert.NotEqual(before.Game, LaunchPlan.Sources(paths, "Debug").Game);
    }

    [Fact]
    public void Builds_Leave_Out_The_Browser_Shaders()
    {
        var plan = Plan();

        Assert.All([.. plan.Build, .. plan.Fallback], step => Assert.Contains("-p:SuperWebShaders=false", step.Arguments));
    }

    [Fact]
    public void Unchanged_Run_Builds_Library_And_Game_Only()
    {
        var plan = Plan();

        var step = Assert.Single(plan.Build);
        Assert.Equal("Build library and game", step.Label);
        Assert.Equal(
            ["msbuild", Paths.FastBuildProject("Debug"), "-p:Configuration=Debug", "-p:BuildProjectReferences=false", "-p:SuperWebShaders=false", "-m:1", "-nologo", "-v:m"],
            step.Arguments);
        string[] lines = FastBuildProject(step, Paths).Split('\n');
        Assert.Equal($"    <MSBuild Projects=\"{Paths.FromRoot("engine/Trains.Engine.csproj")}\" Targets=\"Build\" />", lines[3]);
        Assert.Equal(new BuildProgress.Project(1, 2, "Trains.Engine"), BuildProgress.Started(MessageText(lines[2])));
        Assert.Equal($"    <MSBuild Projects=\"{Paths.FromRoot("src/Trains.Super.csproj")}\" Targets=\"Build\" Properties=\"TrainsSkipCook=true\" />", lines[5]);
        Assert.Equal(new BuildProgress.Project(2, 2, "Trains.Super"), BuildProgress.Started(MessageText(lines[4])));
        Assert.Single(plan.Fallback);
        Assert.True(plan.Fallback[0].WritesStamp);
    }

    [Fact]
    public void Unchanged_Sources_Skip_Both_Steps()
    {
        var plan = Plan(state: State(sources: Sources("e", "g", "e", "g")));

        Assert.Empty(plan.Build);
        Assert.Contains("up to date", plan.Summary);
    }

    [Fact]
    public void Changed_Game_Skips_Library()
    {
        var plan = Plan(state: State(sources: Sources("e", "g2", "e", "g")));

        var step = Assert.Single(plan.Build);
        Assert.Equal("Build game", step.Label);
        Assert.Equal("g2", step.SourceStamps![Paths.SourcesStampFile("game", "Debug")]);
    }

    [Fact]
    public void Changed_Library_Builds_Both()
    {
        var plan = Plan(state: State(sources: Sources("e2", "g2", "e", "g")));

        Assert.Equal("Build library and game", Assert.Single(plan.Build).Label);
    }

    [Fact]
    public void A_Fast_Build_In_The_Restart_Slot_Builds_There()
    {
        var slot = Paths with { RestartSlot = true };

        var step = Assert.Single(Plan(paths: slot).Build);

        Assert.Equal(slot.FastBuildProject("Debug"), step.Arguments[1]);
        Assert.Equal($"-p:ArtifactsPath={slot.ArtifactsPath}", step.Arguments[^1]);
    }

    [Fact]
    public void No_Saved_Sources_Builds_Both()
    {
        var plan = Plan(state: State(sources: Sources("", "", "", "")));

        Assert.Equal(2, Assert.Single(plan.Build).SourceStamps!.Count);
    }

    [Fact]
    public void Full_Build_Ignores_Sources()
    {
        var plan = Plan(state: State(saved: "old", sources: Sources("e", "g", "e", "g")));

        var step = Assert.Single(plan.Build);
        Assert.Equal("Full build", step.Label);
        Assert.Equal(2, step.SourceStamps!.Count);
    }

    [Fact]
    public void Fast_Build_Off_Always_Builds_Everything()
    {
        var paths = Paths with { Profile = new GameProfile { Name = "X", GameProject = "src/X.csproj", FastBuild = false } };

        var plan = Plan(state: State(sources: Sources("e", "g", "e", "g")), paths: paths);

        var step = Assert.Single(plan.Build);
        Assert.Equal("Full build", step.Label);
        Assert.Empty(plan.Fallback);
    }

    [Fact]
    public void Fast_Build_Is_Quiet()
    {
        var plan = Plan();

        Assert.All(plan.Build, step => Assert.True(step.Quiet));
    }

    [Fact]
    public void Changed_Stamp_Builds_Everything()
    {
        var plan = Plan(state: State(saved: "old"));

        var step = Assert.Single(plan.Build);
        Assert.Equal(["build", Paths.GameFolder, "-c", "Debug", "-p:SuperWebShaders=false", "-nologo", "-v:m"], step.Arguments);
        Assert.True(step.WritesStamp);
        Assert.Empty(plan.Fallback);
        Assert.Contains("changed", plan.Summary);
    }

    [Fact]
    public void First_Run_Builds_Everything()
    {
        var plan = Plan(state: State(saved: ""));

        Assert.Contains("first run", plan.Summary);
        Assert.Empty(plan.Fallback);
    }

    [Fact]
    public void Missing_Content_Builds_Everything()
    {
        var plan = Plan(state: State(cooked: false));

        Assert.Contains("no cooked content: no content.dev.json", plan.Summary);
    }

    [Fact]
    public void Forced_Full_Build_Ignores_Stamp()
    {
        var plan = Plan(new() { ForceFullBuild = true });

        Assert.Single(plan.Build);
        Assert.Empty(plan.Fallback);
    }

    [Fact]
    public void Release_Builds_And_Runs_Release()
    {
        var plan = Plan(new() { Release = true });

        Assert.All(plan.Build, step => Assert.Contains("-p:Configuration=Release", step.Arguments));
        Assert.All(plan.Fallback, step => Assert.Contains("Release", step.Arguments));
        Assert.Equal(Paths.GameExe("Release"), plan.Game.FileName);
        Assert.Equal(Paths.BuildStampFile("Release"), plan.StampFile);
        Assert.NotEqual(Paths.BuildStampFile("Debug"), plan.StampFile);
    }

    [Fact]
    public void Run_Starts_The_Exe_With_Tiered_Jit()
    {
        var plan = Plan();

        Assert.Equal(Paths.GameExe("Debug"), plan.Game.FileName);
        Assert.Equal("1", plan.Game.Environment["DOTNET_TieredCompilation"]);
    }

    [Fact]
    public void The_Game_Is_Told_The_Repos_Root()
    {
        var plan = Plan();

        Assert.Equal(Paths.Root, plan.Game.Environment["TRAINS_SOURCE"]);
    }

    [Fact]
    public void Tiered_Jit_Off_Leaves_Environment_Alone()
    {
        var plan = Plan(new() { TieredJit = false });

        Assert.False(plan.Game.Environment.ContainsKey("DOTNET_TieredCompilation"));
    }

    [Fact]
    public void Gpu_Crash_Dumps_Load_The_Layer()
    {
        var plan = Plan(new() { GpuCrashDumps = true });

        Assert.Equal(LaunchPlan.CrashDiagnosticLayer, plan.Game.Environment["VK_INSTANCE_LAYERS"]);
        Assert.Equal(Path.Combine(Paths.Root, "logs", "gpu"), plan.Game.Environment["CDL_OUTPUT_PATH"]);
    }

    [Fact]
    public void Gpu_Crash_Dumps_Off_Leaves_Environment_Alone()
    {
        var plan = Plan();

        Assert.False(plan.Game.Environment.ContainsKey("VK_INSTANCE_LAYERS"));
    }

    [Fact]
    public void Hot_Reload_Skips_Restore_When_Unchanged()
    {
        var plan = Plan(new() { Mode = LaunchMode.HotReload });

        Assert.Empty(plan.Build);
        Assert.Equal("dotnet", plan.Game.FileName);
        Assert.Equal(["watch", "--project", Paths.GameFolder, "--non-interactive", "--no-restore", "--"], plan.Game.Arguments);
        Assert.Equal("true", plan.Game.Environment["TrainsSkipCook"]);
    }

    [Fact]
    public void Hot_Reload_Restores_When_Changed()
    {
        var plan = Plan(new() { Mode = LaunchMode.HotReload }, State(savedRestore: "old"));

        var step = Assert.Single(plan.Build);
        Assert.Equal("restore", step.Arguments[0]);
        Assert.True(step.WritesStamp);
        Assert.Equal(Paths.RestoreStampFile, plan.StampFile);
    }

    [Fact]
    public void Hot_Reload_Cooks_When_Nothing_Is_Cooked()
    {
        var plan = Plan(new() { Mode = LaunchMode.HotReload }, State(cooked: false));

        Assert.Empty(plan.Build);
        Assert.False(plan.Game.Environment.ContainsKey("TrainsSkipCook"));
    }

    [Fact]
    public void Load_Save_Passes_Load_After_The_Separator()
    {
        var plan = Plan(new() { Mode = LaunchMode.LoadSave });

        var arguments = plan.Game.Arguments.ToList();
        Assert.True(arguments.IndexOf("--load") > arguments.IndexOf("--"));
    }

    [Fact]
    public void Hot_Reload_Ignores_Release()
    {
        var plan = Plan(new() { Mode = LaunchMode.HotReload, Release = true });

        Assert.DoesNotContain("Release", plan.Game.Arguments);
    }

    [Fact]
    public void Restart_Slot_Isolates_Build_And_Reuses_Saves()
    {
        var slot = Paths with { RestartSlot = true };
        var plan = Plan(state: State(saved: ""), paths: slot, restarting: true);

        Assert.Equal(new[] { "--artifacts-path", slot.ArtifactsPath }, Assert.Single(plan.Build).Arguments.TakeLast(2));
        Assert.Equal(P(@"C:\repo\trains\src\bin\restart\bin\Trains.Super\debug\Trains.Super") + Platform.ExecutableSuffix, plan.Game.FileName);
        Assert.NotEqual(Paths.BuildStampFile("Debug"), plan.StampFile);
        Assert.Equal(Paths.SaveFolder("Debug"), slot.SaveFolder("Debug"));
    }

    [Fact]
    public void Watched_Restart_Builds_Before_Starting_Watch()
    {
        var slot = Paths with { RestartSlot = true };
        var plan = Plan(new() { Mode = LaunchMode.LoadSave }, State(savedRestore: "", cooked: false), paths: slot, restarting: true);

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
        var plan = PublishPlan.Create(Paths);

        Assert.Equal(
            ["publish", Paths.GameFolder, "-c", "Release", "-r", Platform.PublishRuntimeId, "--self-contained", "--artifacts-path", Paths.PublishArtifacts, "-o", Paths.PublishFolder, "-nologo", "-v:q"],
            plan.Publish.Arguments);
        Assert.Contains("--screenshot", plan.SmokeTest.Arguments);
        Assert.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetTempPath()), plan.SmokeTest.Arguments[^1]);
    }

    [Fact]
    public void Native_Publish_Runs_The_Games_Script_Into_Its_Own_Folder()
    {
        var paths = Paths with { Profile = new GameProfile { Name = "Reef", GameProject = "src/Reef.csproj", NativePublishScript = "scripts/native.ps1" } };
        var plan = PublishPlan.Create(paths, native: true);

        string folder = Path.Combine(paths.Dist, "Reef-native");
        Assert.Equal("pwsh", plan.Publish.FileName);
        Assert.Equal(["-NoProfile", "-File", paths.FromRoot("scripts/native.ps1"), "-Output", folder], plan.Publish.Arguments);
        Assert.Equal(folder, plan.Folder);
        Assert.Equal(Path.Combine(folder, paths.ExeFile), plan.SmokeTest.FileName);
    }

    [Fact]
    public void Native_Publish_Without_A_Script_Is_The_Usual_One()
    {
        Assert.Equal(PublishPlan.Create(Paths).Publish.Arguments, PublishPlan.Create(Paths, native: true).Publish.Arguments);
    }
}
