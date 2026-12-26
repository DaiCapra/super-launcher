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
    public void A_Palette_Is_A_Filled_Array_Of_Colours()
    {
        Assert.True(SettingsDocument.IsPalette(JsonNode.Parse("""[{ "r": 1, "g": 0, "b": 0, "a": 1 }]""")));
        Assert.False(SettingsDocument.IsPalette(JsonNode.Parse("[]")));
        Assert.False(SettingsDocument.IsPalette(JsonNode.Parse("""[{ "r": 1, "g": 0, "b": 0, "a": 1 }, 3]""")));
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
