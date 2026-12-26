using System.ComponentModel;
using System.Text.Json.Nodes;

namespace Super.Launcher.Tests;

// The small helpers the rest of core shares, where no other test reaches what they decide.
public class SharedHelperTests
{
    [Fact]
    public void A_Run_Reports_A_Program_That_Did_Not_Start_But_Not_A_Process_That_Ended()
    {
        Assert.True(Failure.IsRun(new Win32Exception()));
        Assert.True(Failure.IsRun(new FileNotFoundException()));
        Assert.True(Failure.IsRun(new UnauthorizedAccessException()));
        Assert.False(Failure.IsRun(new InvalidOperationException()));
        Assert.True(Failure.IsProcess(new InvalidOperationException()));
        Assert.False(Failure.IsFile(new Win32Exception()));
    }

    [Fact]
    public void A_Setting_Is_Found_By_Its_Full_Path_Before_Its_Key()
    {
        var tips = new Dictionary<string, string> { ["mode"] = "any mode", ["audio.mode"] = "audio's mode" };

        Assert.Equal("audio's mode", SettingsPath.Find(tips, "audio.mode"));
        Assert.Equal("any mode", SettingsPath.Find(tips, "video.mode"));
    }

    [Fact]
    public void A_Json_Value_Of_Another_Kind_Is_No_Text_Truth_Or_Number()
    {
        var file = JsonNode.Parse("""{ "text": "true", "on": true, "number": 1 }""")!;

        Assert.Null(file["on"].AsText());
        Assert.False(file["text"].IsTrue());
        Assert.False(file["missing"].IsTrue());
        Assert.False(file["text"].IsNumber());
    }
}
