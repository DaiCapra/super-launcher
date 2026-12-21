using System.IO;
using Xunit;

using static Super.Launcher.Tests.TestPaths;

namespace Super.Launcher.Tests;

public class RecorderOutputTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 14, 5, 9);

    [Fact]
    public void An_Empty_Folder_Is_The_Games_Own()
    {
        Assert.Equal(P(@"C:\game\out\play"), RecorderOutput.Folder("  ", P(@"C:\game"), P(@"C:\game\out\play")));
    }

    [Fact]
    public void A_Relative_Folder_Starts_At_The_Repo_And_A_Full_One_Stays()
    {
        Assert.Equal(P(@"C:\game\videos"), RecorderOutput.Folder("videos", P(@"C:\game"), P(@"C:\game\out\play")));
        Assert.Equal(P(@"D:\clips"), RecorderOutput.Folder(P(@"D:\clips"), P(@"C:\game"), P(@"C:\game\out\play")));
    }

    [Fact]
    public void A_Name_Fills_In_The_Date_The_Time_And_The_Game()
    {
        Assert.Equal("Reef 2026-12-20 14-05-09", RecorderOutput.Name("{game} {date} {time}", "Reef", Now));
    }

    [Fact]
    public void An_Empty_Name_Is_The_Default_And_Bad_Characters_Are_Replaced()
    {
        Assert.Equal("2026-12-20_14-05-09", RecorderOutput.Name("", "Reef", Now));
        Assert.Equal("a-b-c", RecorderOutput.Name("a/b:c.mp4", "Reef", Now));
        Assert.Equal("recording", RecorderOutput.Name("...", "Reef", Now));
    }

    [Fact]
    public void A_Taken_Name_Gets_The_Next_Free_Number()
    {
        var taken = new HashSet<string> { Path.Combine("clips", "boss.mp4"), Path.Combine("clips", "boss-2.mp4") };

        Assert.Equal(Path.Combine("clips", "boss-3.mp4"), RecorderOutput.File("clips", "boss", taken.Contains));
        Assert.Equal(Path.Combine("clips", "intro.mp4"), RecorderOutput.File("clips", "intro", taken.Contains));
    }

    [Fact]
    public void A_Height_Not_On_Offer_Is_The_Windows()
    {
        Assert.Equal(720, RecorderOutput.Height(720));
        Assert.Equal(0, RecorderOutput.Height(999));
        Assert.Equal("Window size", RecorderOutput.HeightName(0));
        Assert.Equal("1080p", RecorderOutput.HeightName(1080));
    }

    [Fact]
    public void A_Saved_Frame_Rate_Snaps_To_One_On_Offer()
    {
        Assert.Equal(30, RecorderOutput.FrameRate(30));
        Assert.Equal(60, RecorderOutput.FrameRate(144));
        Assert.Equal(24, RecorderOutput.FrameRate(0));
    }
}
