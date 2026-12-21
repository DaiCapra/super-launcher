using static Super.Launcher.Tests.TestPaths;

namespace Super.Launcher.Tests;

public class DefenderExclusionsTests
{
    [Fact]
    public void Folders_Are_The_Repo_Super_And_The_NuGet_Cache()
    {
        string[] folders = DefenderExclusions.Folders(TestGame.Paths);

        Assert.Equal(3, folders.Length);
        Assert.Equal(P(@"C:\repo\trains"), folders[0]);
        Assert.Equal(P(@"C:\repo\super"), folders[1]);
    }

    [Fact]
    public void Folders_Leave_Out_Super_When_There_Is_No_Engine_Folder()
    {
        var paths = TestGame.Paths with { Profile = new GameProfile { Name = "Trains", GameProject = "src/Trains.Super.csproj", EngineFolder = "" } };

        Assert.DoesNotContain(DefenderExclusions.Folders(paths), folder => folder.EndsWith("super", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Script_Adds_Every_Folder_Quoted()
    {
        string script = DefenderExclusions.Script([@"C:\a", @"C:\it's"], add: true);

        Assert.Equal(@"Add-MpPreference -ExclusionPath 'C:\a', 'C:\it''s' -ErrorAction Stop", script);
    }

    [Fact]
    public void Script_Removes()
    {
        Assert.StartsWith("Remove-MpPreference -ExclusionPath 'C:\\a'", DefenderExclusions.Script([@"C:\a"], add: false));
    }
}
