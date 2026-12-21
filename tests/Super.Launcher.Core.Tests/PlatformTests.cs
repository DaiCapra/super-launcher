using System.Runtime.InteropServices;

using static Super.Launcher.Tests.TestPaths;

namespace Super.Launcher.Tests;

public class PlatformTests
{
    [Theory]
    [InlineData(HostOs.Windows, ".exe")]
    [InlineData(HostOs.MacOS, "")]
    [InlineData(HostOs.Linux, "")]
    public void Executables_Have_A_Suffix_Only_On_Windows(HostOs os, string suffix)
    {
        Assert.Equal(suffix, Platform.ExecutableSuffixFor(os));
    }

    [Theory]
    [InlineData(HostOs.Windows, Architecture.X64, "win-x64")]
    [InlineData(HostOs.Windows, Architecture.Arm64, "win-x64")]
    [InlineData(HostOs.Linux, Architecture.X64, "linux-x64")]
    [InlineData(HostOs.Linux, Architecture.Arm64, "linux-arm64")]
    [InlineData(HostOs.MacOS, Architecture.Arm64, "osx-arm64")]
    [InlineData(HostOs.MacOS, Architecture.X64, "osx-x64")]
    public void The_Publish_Runtime_Is_The_System_And_Processor(HostOs os, Architecture architecture, string expected)
    {
        Assert.Equal(expected, Platform.PublishRuntimeIdFor(os, architecture));
    }

    [Theory]
    [InlineData(HostOs.Windows, StringComparison.OrdinalIgnoreCase)]
    [InlineData(HostOs.MacOS, StringComparison.OrdinalIgnoreCase)]
    [InlineData(HostOs.Linux, StringComparison.Ordinal)]
    public void Paths_Ignore_Case_Except_On_Linux(HostOs os, StringComparison expected)
    {
        Assert.Equal(expected, Platform.PathComparisonFor(os));
        Assert.Equal(expected == StringComparison.OrdinalIgnoreCase, Platform.PathComparerFor(os).Equals("A/b", "a/B"));
    }

    [Fact]
    public void Stat_Parent_Id_Is_The_Fourth_Field()
    {
        Assert.Equal(1, Platform.ParentIdFromStat("1234 (bash) S 1 1234 1234 34816 1234 4194304"));
    }

    [Theory]
    [InlineData("42 (my game) S 7 42 42 0", 7)]
    [InlineData("42 (a) b) (c) S 9 42 42 0", 9)]
    [InlineData("42 (x) S 0 42", 0)]
    public void Stat_Parent_Id_Is_Read_After_The_Last_Parenthesis(string stat, int expected)
    {
        Assert.Equal(expected, Platform.ParentIdFromStat(stat));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no name here")]
    [InlineData("42 (x)")]
    [InlineData("42 (x) S")]
    [InlineData("42 (x) S abc 1")]
    public void Stat_Parent_Id_Is_Null_When_The_Text_Is_Not_A_Stat(string stat)
    {
        Assert.Null(Platform.ParentIdFromStat(stat));
    }

    [Fact]
    public void The_Parent_Of_This_Process_Is_Found()
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();

        var parent = Platform.ParentId(self);

        Assert.True(parent > 0);
    }

    [Fact]
    public void The_Parent_Of_A_Child_Is_This_Process()
    {
        string program = OperatingSystem.IsWindows() ? "cmd.exe" : "sleep";
        var start = new System.Diagnostics.ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true };
        if (OperatingSystem.IsWindows())
        {
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add("ping -n 3 127.0.0.1 > nul");
        }
        else
        {
            start.ArgumentList.Add("5");
        }

        using var child = System.Diagnostics.Process.Start(start)!;
        try
        {
            Assert.Equal(Environment.ProcessId, Platform.ParentId(child));
        }
        finally
        {
            child.Kill();
        }
    }

    [Fact]
    public void An_Editor_Starts_Through_Cmd_On_Windows_And_Directly_Elsewhere()
    {
        var windows = Platform.EditorStart(HostOs.Windows, "code", "a.cs", 12);
        var linux = Platform.EditorStart(HostOs.Linux, "code", "a.cs", 12);

        Assert.Equal("cmd.exe", windows.FileName);
        Assert.Equal(["/c", "code", "-g", "a.cs:12"], windows.ArgumentList);
        Assert.Equal("code", linux.FileName);
        Assert.Equal(["-g", "a.cs:12"], linux.ArgumentList);
    }

    [Fact]
    public void A_Program_Is_On_The_Path_When_A_Folder_Of_It_Holds_It()
    {
        using var temp = new TempFolder();
        temp.Write("tool" + Platform.ExecutableSuffix, "x");
        string path = string.Join(Path.PathSeparator, P(@"C:\nowhere"), temp.Root);

        Assert.True(Platform.OnPath("tool", path, Platform.ExecutableSuffix));
        Assert.False(Platform.OnPath("other", path, Platform.ExecutableSuffix));
        Assert.False(Platform.OnPath("tool", null, Platform.ExecutableSuffix));
    }

    [Fact]
    public void The_Game_Exe_Has_The_Systems_Suffix()
    {
        Assert.Equal("Trains.Super" + Platform.ExecutableSuffix, Path.GetFileName(TestGame.Paths.GameExe("Debug")));
    }

    [Fact]
    public void Defender_Is_Supported_Only_On_Windows()
    {
        Assert.Equal(OperatingSystem.IsWindows(), DefenderExclusions.IsSupported);
    }
}
