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

    [Theory]
    [InlineData("[trains:restart] load", true)]
    [InlineData("[trains:restart] new", false)]
    [InlineData("dotnet watch 🔥 [trains:restart] load", true)]
    [InlineData("Loaded quicksave", null)]
    public void A_Request_Loads_The_Save_Or_Starts_A_New_World(string line, bool? loads)
    {
        Assert.Equal(loads, RestartRequest.Parse(line));
    }

    [Theory]
    [InlineData("dotnet watch [trains:restart-saved] ok", true)]
    [InlineData("[trains:restart-saved] failed", false)]
    public void Save_Result_Is_Separate_From_Request(string line, bool saved)
    {
        Assert.Equal(saved, RestartRequest.ParseSaveResult(line));
        Assert.Null(RestartRequest.Parse(line));
    }
}
