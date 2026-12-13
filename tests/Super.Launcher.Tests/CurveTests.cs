using System.Text.Json;

namespace Super.Launcher.Tests;

public class CurveTests
{
    private const string Clips = """
        [
          // The tree leans, then falls.
          { "id": "TreeFall", "duration": 1.0, "hold": true,
            "tracks": [
              { "channel": "rotation", "part": "leaves", "to": 90,
                "curve": [[0, 0, -1, -1], [0.25, -0.2, 0, 0],
                          [1, 1, 3, 3]] },
              { "channel": "alpha", "start": 0.5, "from": 1, "to": 0, "ease": "linear" }
            ] },
          { "id": "Pop", "duration": 0.25,
            "tracks": [ { "channel": "scale", "to": 1.2, "ease": "QuadOut" } ],
            "frames": { "curve": [0, 1, 2] } }
        ]
        """;

    [Fact]
    public void Every_Preset_Starts_At_0_And_Ends_At_1_But_Wobble()
    {
        foreach (string preset in CurveEasing.Presets.Where(preset => preset != CurveEasing.Wobble))
        {
            var shape = CurveShape.Of(preset);
            Assert.Equal(0, shape.Evaluate(0), 6);
            Assert.Equal(1, shape.Evaluate(1), 6);
        }
    }

    [Fact]
    public void Presets_Are_Supers_Easings()
    {
        Assert.Equal(33, CurveEasing.Presets.Count);
        Assert.Equal(0.125, CurveShape.Of("In").Evaluate(0.5), 6);
        Assert.Equal(0.75, CurveShape.Of("quadOut").Evaluate(0.5), 6);
        Assert.Equal(0.5, CurveShape.Of("SineInOut").Evaluate(0.5), 6);
        Assert.Equal(1.0876975, CurveShape.Of("BackOut").Evaluate(0.5), 6);
        Assert.Equal(0.765625, CurveShape.Of("BounceOut").Evaluate(0.5), 6);
        Assert.Equal(1 - Math.Exp(-3) * (Math.Cos(4.5) + 6.0 / 9.0 * Math.Sin(4.5)), CurveShape.Of("Spring").Evaluate(0.5), 6);
    }

    [Fact]
    public void There_And_Back_Peaks_Halfway_And_Returns()
    {
        var shape = CurveShape.Of("QuadOut", @return: true);

        Assert.Equal(0, shape.Evaluate(0), 6);
        Assert.Equal(1, shape.Evaluate(0.5), 6);
        Assert.Equal(0, shape.Evaluate(1), 6);
        Assert.Equal(shape.Evaluate(0.2), shape.Evaluate(0.8), 6);
    }

    [Fact]
    public void Wobble_Swings_Around_0_And_Ends_There()
    {
        var shape = CurveShape.Of("Wobble", swings: 2, decay: 3);

        Assert.Equal(0, shape.Evaluate(0), 6);
        Assert.True(shape.Evaluate(0.125) > 0.5);
        Assert.True(shape.Evaluate(0.375) < 0);
        Assert.True(Math.Abs(shape.Evaluate(0.875)) < Math.Abs(shape.Evaluate(0.125)));
        Assert.Equal(0, shape.Evaluate(1), 6);
    }

    [Fact]
    public void A_Curve_Is_Read_From_Each_Way_Of_Writing_It()
    {
        Assert.Equal("BackOut", CurveShape.Parse("\"backOut\"")!.Preset);
        Assert.True(CurveShape.Parse("{ \"easing\": \"QuadOut\", \"return\": true }")!.Return);
        Assert.Equal(5, CurveShape.Parse("{ \"easing\": \"wobble\", \"swings\": 5, \"decay\": 2 }")!.Swings);
        Assert.Equal(3, CurveShape.Parse("[[0, 0], [0.5, 1, 0, 0], [1, 0]]")!.Keys.Count);
        Assert.Equal(2, CurveShape.Parse("{ \"keys\": [ { \"time\": 0, \"value\": 0, \"inTangent\": 1, \"outTangent\": 1 }, { \"time\": 1, \"value\": 1 } ] }")!.Keys.Count);

        Assert.Null(CurveShape.Parse("\"EaseOutBack\""));
        Assert.Null(CurveShape.Parse("1.8"));
        Assert.Null(CurveShape.Parse("[0, 1, 2]"));
        Assert.Null(CurveShape.Parse("[[0, 0], [0, 1]]"));
        Assert.Null(CurveShape.Parse("[]"));
    }

    [Fact]
    public void Keys_Are_Joined_As_Super_Joins_Them()
    {
        // Two keys with slopes: a cubic Hermite. Lines between keys without.
        var hermite = CurveShape.Parse("[[0, 0, 0, 0], [1, 1, 0, 0]]")!;
        var lines = CurveShape.Parse("[[0, 0], [0.5, 1], [1, 0]]")!;

        Assert.Equal(0.5, hermite.Evaluate(0.5), 6);
        Assert.Equal(0.15625, hermite.Evaluate(0.25), 6);
        Assert.Equal(0.5, lines.Evaluate(0.25), 6);
        Assert.Equal(0.5, lines.Evaluate(0.75), 6);
        Assert.Equal(0, lines.Evaluate(2), 6);
    }

    [Fact]
    public void A_Preset_Is_Written_As_Its_Name_And_Read_Back()
    {
        Assert.Equal("\"backOut\"", CurveShape.Of("BackOut").ToJson(capitalized: false));
        Assert.Equal("\"BackOut\"", CurveShape.Of("backOut").ToJson(capitalized: true));
        Assert.Equal("{ \"easing\": \"quadOut\", \"return\": true }", CurveShape.Of("QuadOut", @return: true).ToJson(capitalized: false));
        Assert.Equal("{ \"easing\": \"wobble\", \"swings\": 2.5, \"decay\": 4 }", CurveShape.Of("Wobble", swings: 2.5).ToJson(capitalized: false));

        foreach (string preset in CurveEasing.Presets)
        {
            var shape = CurveShape.Of(preset, @return: true, swings: 2);
            var read = CurveShape.Parse(shape.ToJson(capitalized: false))!;
            Assert.Equal(shape.Summary, read.Summary);
        }
    }

    [Fact]
    public void Easings_Net_Names()
    {
        Assert.Equal("easeInCubic", CurveEasing.EasingsNetName("In"));
        Assert.Equal("easeInOutCubic", CurveEasing.EasingsNetName("InOut"));
        Assert.Equal("easeOutBack", CurveEasing.EasingsNetName("BackOut"));
        Assert.Equal("easeInOutElastic", CurveEasing.EasingsNetName("ElasticInOut"));
        Assert.Null(CurveEasing.EasingsNetName("Spring"));
    }

    [Fact]
    public void A_File_Writes_Names_As_Most_Of_Its_Others_Are()
    {
        var shape = CurveShape.Of("BackOut");

        Assert.Equal("\"backOut\"", CurveFile.Parse("a.json", """{ "a": { "ease": "linear" }, "b": { "ease": "QuadOut" } }""").ToJson(shape));
        Assert.Equal("\"BackOut\"", CurveFile.Parse("a.json", """{ "a": { "ease": "Linear" }, "b": { "ease": "QuadOut" } }""").ToJson(shape));
        Assert.Equal("\"backOut\"", CurveFile.Parse("a.json", """{ "curve": [[0, 0], [1, 1]] }""").ToJson(shape));
    }

    [Fact]
    public void Easing_Names_Are_Found_In_Any_Case()
    {
        Assert.Equal("BackInOut", CurveEasing.Find("backinout"));
        Assert.Null(CurveEasing.Find("EaseOutBack"));
        Assert.Null(CurveEasing.Find(null));
    }

    [Fact]
    public void A_File_Lists_Its_Curves_By_Their_Place()
    {
        var file = CurveFile.Parse("clips.json", Clips);

        Assert.Equal(["TreeFall › tracks 1", "TreeFall › tracks 2", "Pop › tracks 1"], file.Entries.Select(entry => entry.Label));
        Assert.Equal(["curve", "ease", "ease"], file.Entries.Select(entry => entry.Key));
        Assert.Equal("channel rotation · part leaves · to 90", file.Entries[0].Detail);
        Assert.Equal(["3 keys", "Linear", "QuadOut"], file.Entries.Select(entry => entry.Shape.Summary));
        Assert.StartsWith("[[0, 0, -1, -1]", file.Entries[0].Text);
        Assert.True(file.Entries[2].Shape.Capitalized);
    }

    [Fact]
    public void Setting_A_Curve_Changes_Only_Its_Text()
    {
        var file = CurveFile.Parse("clips.json", Clips);
        var curve = file.Entries[0];

        Assert.True(file.Set(curve.Pointer, "\"backIn\""));

        Assert.Equal(Clips.Replace(curve.Text, "\"backIn\""), file.Text);
        Assert.Contains("// The tree leans, then falls.", file.Text);
        Assert.Equal("BackIn", file.Find(curve.Pointer)!.Shape.Preset);
        Assert.Equal(3, file.Entries.Count);

        // And back, to the letter.
        Assert.True(file.Set(curve.Pointer, curve.Text));
        Assert.Equal(Clips, file.Text);
    }

    [Fact]
    public void Setting_Something_That_Is_No_Curve_Is_Refused()
    {
        var file = CurveFile.Parse("clips.json", Clips);

        Assert.False(file.Set(file.Entries[0].Pointer, "\"nonsense\""));
        Assert.False(file.Set("/9/curve", "\"linear\""));
        Assert.Equal(Clips, file.Text);
    }

    [Fact]
    public void A_File_Is_Saved_With_Its_Byte_Order_Mark_And_Line_Endings()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            string text = "{\r\n  \"bounce\": {\r\n    \"curve\": { \"keys\": [ { \"time\": 0.0, \"value\": 0.0, \"inTangent\": 0.0, \"outTangent\": 0.0 }, { \"time\": 1.0, \"value\": 1.0 } ] },\r\n    \"duration\": 0.15\r\n  }\r\n}\r\n";
            File.WriteAllText(path, text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            var file = CurveFile.Load(path);
            var curve = Assert.Single(file.Entries);
            Assert.Equal("bounce", curve.Label);

            file.Set(curve.Pointer, "\"sineInOut\"");
            file.Save();

            byte[] saved = File.ReadAllBytes(path);
            Assert.Equal([0xEF, 0xBB, 0xBF], saved[..3]);
            Assert.Equal(text.Replace(curve.Text, "\"sineInOut\""), File.ReadAllText(path));
            Assert.False(file.ChangedOnDisk);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_Curves_Tab_Names_Its_Files()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, GameProfile.FileName), """
                { "name": "X", "gameProject": "x.csproj",
                  "settings": { "tabs": [ { "name": "Curves", "kind": "curves", "files": ["data/Clips.json", "data/Game.json"] } ] } }
                """);

            var tab = Assert.Single(GameProfile.Load(root).Settings!.Tabs);

            Assert.Equal(SettingsPages.Curves, tab.ResolvedKind);
            Assert.Equal(["data/Clips.json", "data/Game.json"], tab.AllFiles);
            Assert.Contains(SettingsPages.Curves, SettingsPages.Kinds.Keys);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Broken_Json_Throws()
    {
        Assert.ThrowsAny<JsonException>(() => CurveFile.Parse("broken.json", "{ \"curve\": "));
    }
}
