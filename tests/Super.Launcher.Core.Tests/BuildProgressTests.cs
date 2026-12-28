namespace Super.Launcher.Tests;

public class BuildProgressTests
{
    [Theory]
    [InlineData(@"  Super.Random -> C:\super\bin\Super.Random.dll", "Super.Random")]
    [InlineData(@"  Game -> C:\publish\", null)]
    [InlineData("  Determining projects to restore...", null)]
    [InlineData(@"C:\a.cs(1,2): warning CS0001: a -> b [C:\a.csproj]", null)]
    public void Finished_Reads_The_Project_Name(string line, string? project)
    {
        Assert.Equal(project, BuildProgress.Finished(line));
    }

    [Fact]
    public void Other_Lines_Start_No_Project()
    {
        Assert.Null(BuildProgress.Started(@"  Super -> C:\super\bin\Super.dll"));
    }
}
