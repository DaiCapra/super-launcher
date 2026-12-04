using Super.Launcher;

namespace Super.Launcher.Tests;

public class RestartRequestTests
{
    private static readonly RestartRequest RestartRequest = new("TRAINS");

    [Fact]
    public void Names_Follow_The_Prefix()
    {
        Assert.Equal("TRAINS_LAUNCHER", RestartRequest.EnvironmentVariable);
        Assert.Equal("[trains:restart]", RestartRequest.Marker);
    }

    [Fact]
    public void Load_Line_Resumes() => Assert.True(RestartRequest.Parse("[trains:restart] load"));

    [Fact]
    public void New_Line_Starts_A_New_World() => Assert.False(RestartRequest.Parse("[trains:restart] new"));

    [Fact]
    public void Marker_After_Other_Text_Counts() => Assert.True(RestartRequest.Parse("dotnet watch 🔥 [trains:restart] load"));

    [Fact]
    public void Other_Lines_Are_Not_Requests() => Assert.Null(RestartRequest.Parse("Loaded quicksave"));

    [Theory]
    [InlineData("dotnet watch [trains:restart-saved] ok", true)]
    [InlineData("[trains:restart-saved] failed", false)]
    public void Save_Result_Is_Separate_From_Request(string line, bool saved)
    {
        Assert.Equal(saved, RestartRequest.ParseSaveResult(line));
        Assert.Null(RestartRequest.Parse(line));
    }
}
