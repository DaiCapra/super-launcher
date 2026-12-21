namespace Super.Launcher.Tests;

public class RecordingsTests
{
    private const string Required = "\"name\": \"Trains\", \"gameProject\": \"src/Trains.Super.csproj\"";

    [Fact]
    public void Recordings_Are_Off_Without_The_Entry()
    {
        Assert.Null(TestGame.Load($"{{ {Required} }}").Recordings);
    }

    [Fact]
    public void Recordings_Read_Script_And_Default_Results()
    {
        var recordings = TestGame.Load($"{{ {Required}, \"recordings\": {{ \"script\": \"tips.ps1\" }} }}").Recordings;

        Assert.NotNull(recordings);
        Assert.Equal("tips.ps1", recordings.Script);
        Assert.Equal("out/recordings/results.json", recordings.Results);
    }

    [Fact]
    public void Recordings_Without_A_Script_Are_Refused()
    {
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => TestGame.Load($"{{ {Required}, \"recordings\": {{ }} }}"));
    }

    [Fact]
    public void List_Reads_Every_Field()
    {
        var entries = RecordingEntry.ParseList("""
            [{"id":"chop-wood","kind":"tip","group":"Basics","status":"passed","message":"ok","finished":"2026-12-13T10:30:00Z","seconds":12.3,"path":"assets/tips/chop-wood.mp4"}]
            """);

        var entry = Assert.Single(entries);
        Assert.Equal("chop-wood", entry.Id);
        Assert.Equal("tip", entry.Kind);
        Assert.Equal("Basics", entry.Group);
        Assert.Equal(RecordingStatus.Passed, entry.Status);
        Assert.Equal("ok", entry.Message);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 10, 30, 0, TimeSpan.Zero), entry.Finished);
        Assert.Equal(12.3, entry.Seconds);
        Assert.Equal("assets/tips/chop-wood.mp4", entry.Path);
    }

    [Fact]
    public void List_Reads_Null_Status_As_Not_Run()
    {
        var entries = RecordingEntry.ParseList("""
            [{"id":"a","kind":"tip","group":"G","status":null,"message":null,"finished":null,"seconds":null,"path":null},
             {"id":"b","kind":"tip","group":"G"},
             {"id":"c","kind":"tip","group":"G","status":"failed","message":"timed out"}]
            """);

        Assert.Equal([RecordingStatus.NotRun, RecordingStatus.NotRun, RecordingStatus.Failed], entries.Select(entry => entry.Status));
        Assert.Null(entries[0].Finished);
        Assert.Null(entries[0].Seconds);
        Assert.Equal("", entries[0].Message);
        Assert.Equal("timed out", entries[2].Message);
    }

    [Fact]
    public void List_Skips_Entries_Without_An_Id_And_Text_Before_The_Array()
    {
        var entries = RecordingEntry.ParseList("loading...\n[{\"kind\":\"tip\"},{\"id\":\"x\"}]");

        Assert.Equal("x", Assert.Single(entries).Id);
    }

    [Fact]
    public void List_Without_An_Array_Is_Empty()
    {
        Assert.Empty(RecordingEntry.ParseList(""));
    }
}
