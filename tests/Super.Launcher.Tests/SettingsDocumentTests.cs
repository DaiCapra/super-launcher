using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Super.Launcher.Tests;

public class SettingsDocumentTests
{
    private const string Game = "{\r\n  \"kind\": \"GameAsset\",\r\n  \"godMode\": false,\r\n  \"time\": {\r\n    \"hours\": 1.0,\r\n    \"days\": 3\r\n  },\r\n"
        + "  \"tint\": {\r\n    \"r\": 1.0,\r\n    \"g\": 0.5,\r\n    \"b\": 0.25,\r\n    \"a\": 1.0\r\n  },\r\n  \"items\": [\r\n    \"potato\"\r\n  ]\r\n}";

    [Fact]
    public void Saving_Unchanged_Gives_The_Same_Text()
    {
        Assert.Equal(Game, SettingsDocument.Parse("game.json", Game).Text());
    }

    [Fact]
    public void Saving_Keeps_Lf_And_A_Final_Newline()
    {
        string text = "{\n  \"a\": 1.50\n}\n";
        Assert.Equal(text, SettingsDocument.Parse("a.json", text).Text());
    }

    [Fact]
    public void A_Vector_Is_Two_To_Four_Numbers()
    {
        Assert.True(SettingsDocument.IsVector(JsonNode.Parse("[40, 2, 40]")));
        Assert.True(SettingsDocument.IsVector(JsonNode.Parse("[0.5, -1]")));
        Assert.False(SettingsDocument.IsVector(JsonNode.Parse("[1]")));
        Assert.False(SettingsDocument.IsVector(JsonNode.Parse("[1, 2, 3, 4, 5]")));
        Assert.False(SettingsDocument.IsVector(JsonNode.Parse("""[1, "2"]""")));
    }

    [Fact]
    public void Saving_Keeps_Vectors_On_One_Line()
    {
        string text = "{\r\n  \"world\": [40, 2, 40],\r\n  \"scale\": [0.5, -1.0e3],\r\n  \"steps\": [\r\n    1,\r\n    2,\r\n    3,\r\n    4,\r\n    5\r\n  ],\r\n  \"name\": \"[1,\\n2]\"\r\n}";
        var document = SettingsDocument.Parse("a.json", text);

        Assert.True(document.Set("world", JsonNode.Parse("[40, 2, 60]")));

        Assert.Equal(text.Replace("[40, 2, 40]", "[40, 2, 60]"), document.Text());
    }

    [Fact]
    public void An_Edit_Changes_Only_Its_Line()
    {
        var document = SettingsDocument.Parse("game.json", Game);

        Assert.True(document.Set("time.hours", SettingsDocument.Number("2.5", document.Get("time.hours"))));

        Assert.Equal(Game.Replace("\"hours\": 1.0", "\"hours\": 2.5"), document.Text());
        Assert.True(document.Dirty);
    }

    [Fact]
    public void Setting_The_Same_Value_Is_No_Edit()
    {
        var document = SettingsDocument.Parse("game.json", Game);

        Assert.False(document.Set("godMode", JsonValue.Create(false)));
        Assert.False(document.Dirty);
    }

    [Fact]
    public void Setting_A_Missing_Path_Makes_Its_Objects()
    {
        var document = SettingsDocument.Parse("game.json", Game);

        document.Set("world.size.width", JsonValue.Create(4));

        Assert.Equal(4, document.Get("world.size.width")!.GetValue<int>());
    }

    [Theory]
    [InlineData("3", "7", "7")]
    [InlineData("3", "7.5", null)]
    [InlineData("1.0", "7", "7.0")]
    [InlineData("1.0", "0.25", "0.25")]
    [InlineData("1.0", "0,25", "0.25")]
    [InlineData("1.0", "1,000,5", null)]
    [InlineData("3", "7,5", null)]
    [InlineData("1.0", "abc", null)]
    [InlineData("1.0", "+1", null)]
    [InlineData("1.0", "NaN", null)]
    public void Numbers_Keep_A_Whole_Field_Whole(string current, string typed, string? expected)
    {
        Assert.Equal(expected, SettingsDocument.Number(typed, JsonNode.Parse(current))?.ToJsonString());
    }

    [Theory]
    [InlineData("0.5", "2", "1.0")]
    [InlineData("0.5", "-2", "-1.0")]
    [InlineData("4", "0,5", "2")]
    [InlineData("3", "0.5", null)]
    [InlineData("9223372036854775807", "1", "9223372036854775807")]
    [InlineData("9223372036854775807", "2", null)]
    [InlineData("1e308", "2", null)]
    [InlineData("0.5", "", null)]
    [InlineData("0.5", "NaN", null)]
    public void Multiplication_Preserves_The_Number_Kind(string current, string factor, string? expected)
    {
        Assert.Equal(expected, SettingsDocument.MultiplyNumber(factor, JsonNode.Parse(current))?.ToJsonString());
    }

    [Fact]
    public void Leaves_Treat_Colours_As_One_Field()
    {
        var document = SettingsDocument.Parse("game.json", Game);

        Assert.Equal(["kind", "godMode", "time.hours", "time.days", "tint", "items"], SettingsDocument.Leaves(document.Root));
    }

    [Fact]
    public void Save_Writes_The_File_And_Clears_Dirty()
    {
        using var temp = new TempFolder();
        string path = temp.Write("settings.json", Game);
        var document = SettingsDocument.Load(path);
        document.Set("godMode", JsonValue.Create(true));

        document.Save();

        Assert.False(document.Dirty);
        Assert.False(document.ChangedOnDisk);
        Assert.Equal(Game.Replace("\"godMode\": false", "\"godMode\": true"), File.ReadAllText(path));
    }

    [Fact]
    public void A_Broken_File_Throws()
    {
        Assert.ThrowsAny<JsonException>(() => SettingsDocument.Parse("a.json", "{ \"a\": "));
        Assert.ThrowsAny<JsonException>(() => SettingsDocument.Parse("a.json", "[1]"));
    }

    [Theory]
    [InlineData("worldSize", "World Size")]
    [InlineData("debugShowHidden", "Debug Show Hidden")]
    [InlineData("maxFPSLimit", "Max FPS Limit")]
    [InlineData("layer2Offset", "Layer 2 Offset")]
    [InlineData("seed", "Seed")]
    public void Labels_Split_Camel_Case(string key, string label)
    {
        Assert.Equal(label, SettingsPath.Label(key));
    }
}

public class OverrideDocumentTests
{
    private const string Truth = "{\n  \"kind\": \"GameAsset\",\n  \"seed\": 42,\n  \"world\": {\n    \"width\": 32,\n    \"trees\": true\n  }\n}";

    private static OverrideDocument Make(string? dev = null)
    {
        var truth = SettingsDocument.Parse("truth.json", Truth);
        var overrides = dev is null ? OverrideDocument.CreateFrom(truth, "dev.json") : SettingsDocument.Parse("dev.json", dev);
        return new OverrideDocument(overrides, truth, path => path == "kind");
    }

    [Fact]
    public void Created_From_Truth_Is_Enabled_With_Nothing_Pinned()
    {
        var overrides = Make();

        Assert.True(overrides.Enabled);
        Assert.Empty(overrides.Pinned);
        Assert.Equal(32, overrides.Overrides.Get("world.width")!.GetValue<int>());
    }

    [Fact]
    public void Setting_Unlike_Truth_Pins_And_Setting_Back_Unpins()
    {
        var overrides = Make();

        overrides.Set("world.width", JsonValue.Create(4));
        Assert.Equal(["world.width"], overrides.Pinned);
        Assert.Equal(4, overrides.Get("world.width")!.GetValue<int>());

        overrides.Set("world.width", JsonValue.Create(32));
        Assert.Empty(overrides.Pinned);
    }

    [Fact]
    public void Reset_Copies_Truth_And_Unpins()
    {
        var overrides = Make();
        overrides.Set("seed", JsonValue.Create(7));

        overrides.Reset("seed");

        Assert.Empty(overrides.Pinned);
        Assert.Equal(42, overrides.Overrides.Get("seed")!.GetValue<int>());
    }

    [Fact]
    public void Sync_Follows_Truth_Only_Where_Unpinned()
    {
        var overrides = Make();
        overrides.Set("seed", JsonValue.Create(7));
        overrides.Truth.Set("seed", JsonValue.Create(1));
        overrides.Truth.Set("world.width", JsonValue.Create(64));

        Assert.True(overrides.SyncUnpinned());

        Assert.Equal(7, overrides.Overrides.Get("seed")!.GetValue<int>());
        Assert.Equal(64, overrides.Overrides.Get("world.width")!.GetValue<int>());
        Assert.False(overrides.SyncUnpinned());
    }

    [Fact]
    public void Sync_Leaves_Ignored_Keys_Alone()
    {
        var overrides = Make("{\n  \"kind\": \"DevAsset\",\n  \"enabled\": false,\n  \"seed\": 42,\n  \"world\": {\n    \"width\": 32,\n    \"trees\": true\n  },\n  \"overriddenPaths\": []\n}");

        Assert.False(overrides.SyncUnpinned());
        Assert.Equal("DevAsset", overrides.Overrides.Get("kind")!.GetValue<string>());
    }

    [Fact]
    public void Reset_All_Keeps_Enabled_And_Kind()
    {
        var overrides = Make("{\n  \"kind\": \"DevAsset\",\n  \"enabled\": false,\n  \"seed\": 1,\n  \"overriddenPaths\": [\"seed\"]\n}");

        overrides.ResetAll();

        Assert.False(overrides.Enabled);
        Assert.Empty(overrides.Pinned);
        Assert.Equal("DevAsset", overrides.Overrides.Get("kind")!.GetValue<string>());
        Assert.Equal(42, overrides.Overrides.Get("seed")!.GetValue<int>());
        Assert.True(overrides.Overrides.Get("world.trees")!.GetValue<bool>());
    }

    [Fact]
    public void Enabled_Toggles_The_File()
    {
        var overrides = Make();

        overrides.Enabled = false;

        Assert.False(overrides.Overrides.Get("enabled")!.GetValue<bool>());
    }
}

public class ColorPickerTests
{
    private static JsonObject Color(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void A_Palette_Is_A_Filled_Array_Of_Colours()
    {
        Assert.True(SettingsDocument.IsPalette(JsonNode.Parse("""[{ "r": 1, "g": 0, "b": 0, "a": 1 }]""")));
        Assert.False(SettingsDocument.IsPalette(JsonNode.Parse("[]")));
        Assert.False(SettingsDocument.IsPalette(JsonNode.Parse("""[{ "r": 1, "g": 0, "b": 0, "a": 1 }, 3]""")));
    }

    [Fact]
    public void Hex_Reads_With_And_Without_Alpha()
    {
        Assert.Equal(new byte[] { 255, 128, 0, 255 }, ColorPicker.ParseHex("#FF8000"));
        Assert.Equal(new byte[] { 255, 128, 0, 64 }, ColorPicker.ParseHex("ff800040"));
        Assert.Null(ColorPicker.ParseHex("#FF80"));
        Assert.Null(ColorPicker.ParseHex("#GG8000"));
        Assert.Equal("#FF800040", ColorPicker.Hex(Color("""{ "r": 1.0, "g": 0.5, "b": 0.0, "a": 0.25 }""")));
    }

    [Fact]
    public void Hex_Rewrites_Only_The_Channels_It_Changes()
    {
        var color = ColorPicker.WithBytes(Color("""{ "r": 0.7735849, "g": 0.0948735252, "b": 0.5, "a": 1.0 }"""), [197, 24, 255, 255]);

        Assert.Equal("""{"r":0.7735849,"g":0.0948735252,"b":1.0,"a":1.0}""", color.ToJsonString());
    }
}
