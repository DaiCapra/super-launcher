using System.Text.Json.Nodes;

namespace Super.Launcher.Tests;

public class OverrideDocumentTests
{
    private const string Truth = """{ "kind": "GameAsset", "seed": 42, "world": { "width": 32, "trees": true } }""";

    private static OverrideDocument Make(string? dev = null)
    {
        var truth = SettingsDocument.Parse("truth.json", Truth);
        var overrides = dev is null ? OverrideDocument.CreateFrom(truth, "dev.json") : SettingsDocument.Parse("dev.json", dev);
        return new OverrideDocument(overrides, truth, path => path == "kind");
    }

    // The value in the override file itself, whatever the truth's is.
    private static T Written<T>(OverrideDocument overrides, string path) => overrides.Overrides.Get(path)!.GetValue<T>();

    [Fact]
    public void Created_From_Truth_Is_Enabled_With_Nothing_Pinned()
    {
        var overrides = Make();

        Assert.True(overrides.Enabled);
        Assert.Empty(overrides.Pinned);
        Assert.Equal(32, Written<int>(overrides, "world.width"));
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
        Assert.Equal(42, Written<int>(overrides, "seed"));
    }

    [Fact]
    public void Sync_Follows_Truth_Only_Where_Unpinned()
    {
        var overrides = Make();
        overrides.Set("seed", JsonValue.Create(7));
        overrides.Truth.Set("seed", JsonValue.Create(1));
        overrides.Truth.Set("world.width", JsonValue.Create(64));

        Assert.True(overrides.SyncUnpinned());

        Assert.Equal(7, Written<int>(overrides, "seed"));
        Assert.Equal(64, Written<int>(overrides, "world.width"));
        Assert.False(overrides.SyncUnpinned());
    }

    [Fact]
    public void Sync_Leaves_Ignored_Keys_Alone()
    {
        var overrides = Make("""{ "kind": "DevAsset", "enabled": false, "seed": 42, "world": { "width": 32, "trees": true }, "overriddenPaths": [] }""");

        Assert.False(overrides.SyncUnpinned());
        Assert.Equal("DevAsset", Written<string>(overrides, "kind"));
    }

    [Fact]
    public void Reset_All_Keeps_Enabled_And_Kind()
    {
        var overrides = Make("""{ "kind": "DevAsset", "enabled": false, "seed": 1, "overriddenPaths": ["seed"] }""");

        overrides.ResetAll();

        Assert.False(overrides.Enabled);
        Assert.Empty(overrides.Pinned);
        Assert.Equal("DevAsset", Written<string>(overrides, "kind"));
        Assert.Equal(42, Written<int>(overrides, "seed"));
        Assert.True(Written<bool>(overrides, "world.trees"));
    }

    [Fact]
    public void Enabled_Toggles_The_File()
    {
        var overrides = Make();

        overrides.Enabled = false;

        Assert.False(Written<bool>(overrides, "enabled"));
    }
}
