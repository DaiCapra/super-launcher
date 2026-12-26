using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace Super.Launcher.Tests;

// Opens every Settings tab of Erdenstone's launcher.json on a copy of its files, saves each as a picture, and checks that
// looking changed no file. Runs when SUPER_LAUNCHER_ERDENSTONE names the Erdenstone repo.
public sealed class SettingsShotTests
{
    private static readonly string Source = Environment.GetEnvironmentVariable("SUPER_LAUNCHER_ERDENSTONE") ?? "";

    private static string Hashes(string root) => string.Join("\n", Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Order().Select(file => Path.GetRelativePath(root, file) + " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))));

    [AvaloniaFact]
    public void EveryTabOfErdenstoneOpensDrawsAndLeavesItsFilesAlone()
    {
        Assert.SkipUnless(Source != "" && File.Exists(Path.Combine(Source, GameProfile.FileName)), "SUPER_LAUNCHER_ERDENSTONE doesn't name the Erdenstone repo.");

        using var game = new TestGameFolder(File.ReadAllText(Path.Combine(Source, GameProfile.FileName)));
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Source, "data", "Settings"), "*", SearchOption.AllDirectories))
        {
            string target = game.PathOf(Path.GetRelativePath(Source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        var settings = game.Paths.Profile.Settings!;

        // Opening an overrides tab makes its unpinned fields follow truth, which is a write the core classes do on
        // their own; the expected files are what they leave, so the view must leave the same bytes.
        foreach (var tab in settings.Tabs.Where(tab => tab.Overrides is not null))
        {
            var truth = SettingsDocument.Load(game.PathOf(tab.Overrides!));
            var file = SettingsDocument.Load(game.PathOf(tab.File));
            if (new OverrideDocument(file, truth, settings.IsHidden).SyncUnpinned())
            {
                file.Save();
            }
        }

        string before = Hashes(game.Root);
        var window = game.OpenWindow(1100, 760);
        window.SettingsTab.IsChecked = true;
        WindowShots.Settle();
        var tabs = window.SettingsView.Descendants<RadioButton>().ToList();
        Assert.NotEmpty(tabs);
        foreach (var tab in tabs)
        {
            tab.IsChecked = true;
            WindowShots.Settle();
            WindowShots.Save(window, "settings-" + tab.Content);
        }

        // A tab with colours, opened by a search, and the picker hanging from the first swatch.
        tabs.First(tab => (string?)tab.Content == "Lighting").IsChecked = true;
        window.SettingsView.Search.Text = "ambient";
        WindowShots.Settle();
        WindowShots.Save(window, "settings-Lighting-search");
        var swatch = window.SettingsView.Descendants<Border>().First(b => b.Width == 22 && b.IsEffectivelyVisible);
        swatch.ReleaseLeftButton(window);
        WindowShots.Save(window, "settings-Lighting-picker");

        window.SettingsView.Flush();
        window.Close();
        Assert.Equal(before, Hashes(game.Root));
    }
}
