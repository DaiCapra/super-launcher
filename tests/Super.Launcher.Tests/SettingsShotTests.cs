using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;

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

        string root = Path.Combine(Path.GetTempPath(), "super-launcher-erdenstone-" + Guid.NewGuid());
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "data"));
            File.Copy(Path.Combine(Source, GameProfile.FileName), Path.Combine(root, GameProfile.FileName));
            foreach (string file in Directory.EnumerateFiles(Path.Combine(Source, "data", "Settings"), "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(root, Path.GetRelativePath(Source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }

            var profile = GameProfile.Load(root);

            // Opening an overrides tab makes its unpinned fields follow truth, which is a write the core classes do on
            // their own; the expected files are what they leave, so the view must leave the same bytes.
            foreach (var tab in profile.Settings!.Tabs.Where(tab => tab.Overrides is not null))
            {
                var truth = SettingsDocument.Load(Path.Combine(root, tab.Overrides!));
                var file = SettingsDocument.Load(Path.Combine(root, tab.File));
                if (new OverrideDocument(file, truth, profile.Settings.IsHidden).SyncUnpinned())
                {
                    file.Save();
                }
            }

            string before = Hashes(root);
            var window = new MainWindow(new RepoPaths(root, profile));
            WindowShots.ShowNormal(window, 1100, 760);
            window.SettingsTab.IsChecked = true;
            WindowShots.Settle();
            var tabs = window.SettingsView.GetVisualDescendants().OfType<RadioButton>().ToList();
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
            var swatch = window.SettingsView.GetVisualDescendants().OfType<Border>().First(b => b.Width == 22 && b.IsEffectivelyVisible);
            var pointer = new global::Avalonia.Input.Pointer(0, global::Avalonia.Input.PointerType.Mouse, true);
            swatch.RaiseEvent(new global::Avalonia.Input.PointerReleasedEventArgs(swatch, pointer, window, default, 0,
                new global::Avalonia.Input.PointerPointProperties(global::Avalonia.Input.RawInputModifiers.None, global::Avalonia.Input.PointerUpdateKind.LeftButtonReleased),
                global::Avalonia.Input.KeyModifiers.None, global::Avalonia.Input.MouseButton.Left) { RoutedEvent = global::Avalonia.Input.InputElement.PointerReleasedEvent });
            WindowShots.Save(window, "settings-Lighting-picker");

            window.SettingsView.Flush();
            window.Close();
            Assert.Equal(before, Hashes(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
