using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;

namespace Super.Launcher.Tests;

public sealed class SettingsTests : IDisposable
{
    // CRLF, comments and an indented vector, which a save must keep.
    private const string GameJson = "{\r\n    // Speed of the player.\r\n    \"speed\": 4.5,\r\n    \"count\": 3,\r\n    \"god\": false,\r\n"
        + "    \"name\": \"Hero\",\r\n    \"logLevel\": \"Debug\",\r\n    \"tint\": { \"r\": 0.5, \"g\": 0.25, \"b\": 1.0, \"a\": 1.0 },\r\n"
        + "    \"colours\": [ { \"r\": 1.0, \"g\": 0.0, \"b\": 0.0, \"a\": 1.0 }, { \"r\": 0.0, \"g\": 1.0, \"b\": 0.0, \"a\": 1.0 } ],\r\n"
        + "    \"origin\": [1.0, 2.0, 3.0],\r\n    \"list\": [1, 2],\r\n"
        + "    \"world\": {\r\n        \"fog\": true,\r\n        \"rain\": false,\r\n        \"size\": 10\r\n    }\r\n}\r\n";

    private const string CurvesJson = "{\r\n    // Opening.\r\n    \"hero\": { \"curve\": \"quadOut\" },\r\n    \"door\": { \"ease\": \"linear\" }\r\n}\r\n";

    private readonly TempFolder _folder = new();

    public SettingsTests()
    {
        _folder.Write("data/Game.json", GameJson);

        // The override file as the tab makes it from truth, so opening the tab has nothing to change.
        OverrideDocument.CreateFrom(SettingsDocument.Parse(PathOf("data/Game.json"), GameJson), PathOf("data/Dev.json")).Save();
        _folder.Write("data/Curves.json", CurvesJson);
    }

    public void Dispose() => _folder.Dispose();

    private static SettingsProfile Profile() => new()
    {
        Tabs =
        [
            new SettingsTabProfile { Name = "Game", File = "data/Game.json", Note = "A note.", Tips = { ["speed"] = "How fast." } },
            new SettingsTabProfile { Name = "Dev", File = "data/Dev.json", Overrides = "data/Game.json" },
            new SettingsTabProfile { Name = "Curves", Kind = "curves", File = "data/Curves.json" },
        ],
        Choices = { ["logLevel"] = ["Trace", "Debug", "Information"] },
    };

    private string PathOf(string file) => _folder.PathOf(file);

    private string Read(string file) => _folder.Read(file);

    private string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(PathOf(file))));

    private (Window Window, SettingsView View) Open(string tab = "Game")
    {
        var view = new SettingsView();
        view.Load(_folder.Root, Profile(), tab);
        var window = Ui.Show(view, 900, 640);
        view.Shown();
        WindowShots.Settle();
        return (window, view);
    }

    private static SettingsForm Form(SettingsView view) => ((SettingsPage)view.Page!).CurrentForm!;

    private static FieldRow Row(SettingsView view, string path) => Form(view).Rows.First(row => row.Path == path);

    private static T Editor<T>(SettingsView view, string path) where T : Control =>
        Row(view, path).Element.Descendants<T>().First();

    // What the document class writes for the same edit, which the UI has to match.
    private string Expected(string file, params (string Path, JsonNode? Value)[] edits)
    {
        var document = SettingsDocument.Parse(PathOf(file), Read(file));
        foreach (var (path, value) in edits)
        {
            document.Set(path, value);
        }

        return document.Text();
    }

    private static void Type(TextBox box, string text)
    {
        box.Focus();
        box.Text = text;
        WindowShots.Settle();
    }

    [AvaloniaFact]
    public void OpeningEveryTabWithoutAnEditWritesNothing()
    {
        string[] files = ["data/Game.json", "data/Dev.json", "data/Curves.json"];
        var before = files.Select(Hash).ToArray();
        var (window, view) = Open();
        foreach (var tab in view.Descendants<RadioButton>().ToList())
        {
            tab.IsChecked = true;
            view.Shown();
            WindowShots.Settle();
        }

        Assert.False(view.Files!.Pending);
        view.Flush();
        window.Close();
        Assert.Equal(before, files.Select(Hash).ToArray());
    }

    [AvaloniaFact]
    public void ANumberIsWrittenLikeTheDocumentWritesIt()
    {
        var (window, view) = Open();
        Type(Editor<TextBox>(view, "speed"), "7.25");
        Type(Editor<TextBox>(view, "count"), "9");
        view.Flush();
        Assert.Equal(Expected("data/Game.json", ("speed", JsonNode.Parse("7.25")), ("count", JsonNode.Parse("9"))), Read("data/Game.json"));
        window.Close();
    }

    [AvaloniaFact]
    public void AWholeFieldRefusesADecimalAndMarksTheBox()
    {
        var (window, view) = Open();
        string before = Hash("data/Game.json");
        var box = Editor<TextBox>(view, "count");
        Type(box, "2.5");
        view.Flush();
        Assert.Equal(before, Hash("data/Game.json"));
        Assert.NotNull(box.BorderBrush);
        Assert.Equal(view.ThemeBrush("ErrorBrush"), box.BorderBrush);
        Type(box, "4");
        Assert.NotEqual(view.ThemeBrush("ErrorBrush"), box.BorderBrush);
        window.Close();
    }

    [AvaloniaFact]
    public void AMultiplierAppliesOnEnter()
    {
        var (window, view) = Open();
        var box = Editor<TextBox>(view, "speed");
        Type(box, "*2");
        Assert.Equal("*2", box.Text);
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Assert.Equal("9.0", box.Text);
        view.Flush();
        Assert.Equal(Expected("data/Game.json", ("speed", JsonNode.Parse("9.0"))), Read("data/Game.json"));
        window.Close();
    }

    [AvaloniaFact]
    public void BoolStringAndChoiceAreWritten()
    {
        var (window, view) = Open();
        Editor<CheckBox>(view, "god").IsChecked = true;
        Type(Editor<TextBox>(view, "name"), "Zed");
        var choice = Editor<ComboBox>(view, "logLevel");
        choice.SelectedItem = "Information";
        view.Flush();
        Assert.Equal(Expected("data/Game.json", ("god", JsonValue.Create(true)), ("name", JsonValue.Create("Zed")),
            ("logLevel", JsonValue.Create("Information"))), Read("data/Game.json"));
        window.Close();
    }

    [AvaloniaFact]
    public void AVectorAndJsonTextAreWrittenAndBadJsonIsNot()
    {
        var (window, view) = Open();
        Type(Editor<TextBox>(view, "origin"), "5");
        var boxes = Row(view, "origin").Element.Descendants<TextBox>().ToList();
        Assert.Equal(3, boxes.Count);
        Type(boxes[1], "8");
        var json = Editor<TextBox>(view, "list");
        Type(json, "[1, 2");
        view.Flush();
        string text = Read("data/Game.json");
        Assert.Contains("[1, 2]", text);
        Type(json, "[1, 2, 3]");
        view.Flush();
        Assert.Contains("\"list\": [", Read("data/Game.json"));
        Assert.Contains("3", Read("data/Game.json"));
        window.Close();
    }

    [AvaloniaFact]
    public void AGroupCheckboxSetsEveryToggleUnderIt()
    {
        var (window, view) = Open();
        var group = Form(view).Groups.Single(g => g.Path == "world");
        Assert.True(group.Toggle.IsVisible);
        Assert.Null(group.Toggle.IsChecked);
        group.Toggle.Press();
        WindowShots.Settle();
        view.Flush();
        Assert.Equal(Expected("data/Game.json", ("world.fog", JsonValue.Create(false)), ("world.rain", JsonValue.Create(false))), Read("data/Game.json"));
        window.Close();
    }

    [AvaloniaFact]
    public void SearchFiltersAndOpensMatchingGroups()
    {
        var (window, view) = Open();
        view.Search.Text = "rain";
        WindowShots.Settle();
        Assert.True(Row(view, "world.rain").Element.IsVisible);
        Assert.False(Row(view, "speed").Element.IsVisible);
        view.Search.Text = "";
        WindowShots.Settle();
        Assert.True(Row(view, "speed").Element.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void TheColourPickerWritesChangedChannelsOnly()
    {
        var (window, view) = Open();
        var swatch = Row(view, "tint").Element.Descendants<Border>().First(b => b.Width == 22);
        var form = Form(view);
        swatch.ReleaseLeftButton(window);
        WindowShots.Settle();
        Assert.True(form.Picker.IsOpen);
        var hex = form.Picker.Popup.Child!.Descendants<TextBox>().First();
        Type(hex, "#FF0000FF");
        view.Flush();
        Assert.Equal(Expected("data/Game.json", ("tint", JsonNode.Parse("""{ "r": 1.0, "g": 0.0, "b": 0.0, "a": 1.0 }"""))).Length, Read("data/Game.json").Length);
        Assert.Contains("\"r\": 1.0", Read("data/Game.json"));
        Assert.Contains("\"b\": 0.0", Read("data/Game.json"));
        window.Close();
    }

    [Fact]
    public void ColourHelpersConvert()
    {
        Assert.Equal(new byte[] { 255, 0, 128, 255 }, ColorPicker.ParseHex("#FF0080"));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, ColorPicker.ParseHex("01020304"));
        Assert.Null(ColorPicker.ParseHex("#12345"));
        Assert.Null(ColorPicker.ParseHex("zzzzzz"));
        var color = (JsonObject)JsonNode.Parse("""{ "r": 0.5, "g": 0.25, "b": 1.0, "a": 1.0 }""")!;
        Assert.Equal("#8040FFFF", ColorPicker.Hex(color));
        var same = ColorPicker.WithBytes(color, [128, 64, 255, 255]);
        Assert.Equal(color.ToJsonString(), same.ToJsonString());
        var changed = ColorPicker.WithBytes(color, [128, 64, 0, 255]);
        Assert.Equal("0.0", changed["b"]!.ToJsonString());
        Assert.Equal("0.5", changed["r"]!.ToJsonString());
    }

    [AvaloniaFact]
    public void TheEditIsWrittenOnlyAfterTheIdleMomentOrAFlush()
    {
        var (window, view) = Open();
        string before = Hash("data/Game.json");
        Type(Editor<TextBox>(view, "name"), "Zed");
        Assert.True(view.Files!.Pending);
        Assert.Equal(before, Hash("data/Game.json"));
        view.Flush();
        Assert.False(view.Files.Pending);
        Assert.NotEqual(before, Hash("data/Game.json"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task AnIdleEditIsWrittenByTheTimer()
    {
        var files = new SettingsFiles(_folder.Root, TimeSpan.FromMilliseconds(50));
        var document = files.Open("data/Game.json");
        document.Set("name", JsonValue.Create("Timer"));
        files.Edited();
        await Wait.ForAsync(() => !files.Pending, 2000, "the timer to write the edit");
        Assert.Contains("Timer", Read("data/Game.json"));
    }

    [AvaloniaFact]
    public void AFileChangedOnDiskIsReadAgainWithoutLosingAnEditInProgress()
    {
        var (window, view) = Open();
        Type(Editor<TextBox>(view, "name"), "Mine");
        view.Flush();

        // Something else rewrites another field.
        File.WriteAllText(PathOf("data/Game.json"), Read("data/Game.json").Replace("\"count\": 3", "\"count\": 33"));
        File.SetLastWriteTimeUtc(PathOf("data/Game.json"), DateTime.UtcNow.AddMinutes(1));
        view.Shown();
        WindowShots.Settle();
        Assert.Equal("33", Editor<TextBox>(view, "count").Text);
        Assert.Equal("Mine", Editor<TextBox>(view, "name").Text);

        // An unsaved edit is kept when the file changes under it.
        Type(Editor<TextBox>(view, "name"), "Unsaved");
        File.SetLastWriteTimeUtc(PathOf("data/Game.json"), DateTime.UtcNow.AddMinutes(2));
        view.Shown();
        Assert.Equal("Unsaved", Editor<TextBox>(view, "name").Text);
        view.Flush();
        Assert.Contains("Unsaved", Read("data/Game.json"));
        Assert.Contains("\"count\": 33", Read("data/Game.json"));
        window.Close();
    }

    [AvaloniaFact]
    public void AnOverrideIsPinnedWhenItDiffersFromTruthAndUnpinnedWhenItReturns()
    {
        var (window, view) = Open("Dev");
        Assert.Contains("\"overriddenPaths\": []", Read("data/Dev.json").Replace("\r\n", ""));
        var box = Editor<TextBox>(view, "speed");
        Type(box, "9.5");
        view.Flush();
        var form = Form(view);
        Assert.Equal(FontWeight.Bold, Row(view, "speed").Label.FontWeight);
        Assert.Contains("\"speed\"", Read("data/Dev.json"));
        Assert.Contains("overriddenPaths", Read("data/Dev.json"));
        Assert.Contains("9.5", Read("data/Dev.json"));
        Assert.DoesNotContain("name", Row(view, "count").Path);

        var pinned = OverrideDocument.PinnedKey;
        Assert.Contains("\"speed\"", Read("data/Dev.json").Split(pinned)[1]);

        Type(box, "4.5");
        view.Flush();
        Assert.Equal(FontWeight.Normal, Row(view, "speed").Label.FontWeight);
        Assert.DoesNotContain("\"speed\"", Read("data/Dev.json").Split(pinned)[1].Split(']')[0]);
        Assert.NotNull(form);
        window.Close();
    }

    [AvaloniaFact]
    public void ResetAllCopiesTruthBack()
    {
        var (window, view) = Open("Dev");
        Type(Editor<TextBox>(view, "speed"), "9.5");
        view.Flush();
        var reset = view.WithText<Button>("Reset all");
        reset.Press();
        view.Flush();
        Assert.DoesNotContain("9.5", Read("data/Dev.json"));
        Assert.Equal("4.5", Editor<TextBox>(view, "speed").Text);
        window.Close();
    }

    [AvaloniaFact]
    public void ACurvePresetIsWrittenInPlace()
    {
        var (window, view) = Open("Curves");
        var page = (CurvesPage)view.Page!;
        var tiles = page.Editor.View.Descendants<Border>().Where(b => b.Width == 108).ToList();
        Assert.NotEmpty(tiles);
        var tile = tiles.First(t => t.Descendants<TextBlock>().Any(text => text.Text == "BackOut"));
        tile.ReleaseLeftButton(window);
        WindowShots.Settle();
        string text = Read("data/Curves.json");
        Assert.Contains("\"curve\": \"backOut\"", text);
        Assert.Contains("// Opening.", text);
        Assert.Contains("\"door\": { \"ease\": \"linear\" }", text);
        view.Flush();
        window.Close();
    }

    [AvaloniaFact]
    public async Task TheCurveDotPlaysOnlyWhileTheTabShows()
    {
        var (window, view) = Open("Curves");
        var editor = ((CurvesPage)view.Page!).Editor;
        await Task.Delay(100, TestContext.Current.CancellationToken);
        WindowShots.Settle();
        Assert.True(editor.Playing);

        view.IsVisible = false;
        await Task.Delay(100, TestContext.Current.CancellationToken);
        WindowShots.Settle();
        Assert.False(editor.Playing);

        view.IsVisible = true;
        view.Shown();
        await Task.Delay(100, TestContext.Current.CancellationToken);
        WindowShots.Settle();
        Assert.True(editor.Playing);
        window.Close();
    }
}
