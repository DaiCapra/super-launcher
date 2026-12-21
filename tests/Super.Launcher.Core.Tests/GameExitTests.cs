namespace Super.Launcher.Tests;

public class GameExitTests
{
    [Fact]
    public void Code_Zero_Is_Never_A_Failure()
    {
        Assert.False(GameExit.Failed(0, watches: false, openedWindow: false, reportedError: true));
        Assert.False(GameExit.Failed(0, watches: true, openedWindow: false, reportedError: false));
    }

    [Fact]
    public void Minus_One_After_A_Window_Is_A_Normal_Close()
    {
        Assert.False(GameExit.Failed(-1, watches: false, openedWindow: true, reportedError: false));
    }

    [Fact]
    public void Minus_One_Fails_Before_A_Window_With_An_Error_Or_From_Dotnet_Watch()
    {
        Assert.True(GameExit.Failed(-1, watches: false, openedWindow: false, reportedError: false));
        Assert.True(GameExit.Failed(-1, watches: false, openedWindow: true, reportedError: true));
        Assert.True(GameExit.Failed(-1, watches: true, openedWindow: true, reportedError: false));
    }

    [Fact]
    public void Other_Codes_Fail()
    {
        Assert.True(GameExit.Failed(1, watches: false, openedWindow: true, reportedError: false));
    }
}
