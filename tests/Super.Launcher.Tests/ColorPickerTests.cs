using System.Text.Json.Nodes;

namespace Super.Launcher.Tests;

public class ColorPickerTests
{
    private static JsonObject Color(string json) => (JsonObject)JsonNode.Parse(json)!;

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
