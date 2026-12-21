using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using System.Linq;
using Avalonia.VisualTree;
using Super.Launcher;

namespace Super.Launcher.Tests;

// Drives the main window through its tabs and saves a picture of each, for the WPF comparison sheets.
public static class CompareRun
{
    public static async Task Run(Window window, string outDir, double scale, Func<int, Task> wait, string tag = "")
    {
        string suffix = (scale == 1 ? "100" : ((int)(scale * 100)).ToString()) + tag;
        Directory.CreateDirectory(outDir);
        await wait(500);
        var log = typeof(MainWindow).GetField("_log", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var add = log.GetType().GetMethod("Add")!;
        void Log(string text, LogKind kind) => add.Invoke(log, [text, kind]);
        Log("Building Erdenstone...", LogKind.Step);
        Log("  Determining projects to restore...", LogKind.Output);
        Log("  All projects are up-to-date for restore.", LogKind.Output);
        Log("C:\\src\\Foo.cs(12,5): warning CS0168: The variable 'x' is declared but never used", LogKind.Warning);
        Log("C:\\src\\Foo.cs(20,9): error CS1002: ; expected", LogKind.Error);
        Log("Build finished in 3.4 s", LogKind.Success);
        Log("Starting the game", LogKind.Step);
        for (int i = 0; i < 40; i++) Log($"[12:00:{i:00}] Information: The quick brown fox jumps over the lazy dog {i}", LogKind.Output);
        await wait(400);

        async Task Tab(string name) { window.FindControl<RadioButton>(name)!.IsChecked = true; await wait(600); }
        async Task Shot(string name) { await wait(200); Save(window, Path.Combine(outDir, $"{name}-{suffix}.png"), scale); }

        await Tab("PlayTab"); await Shot("play");
        await Tab("GameTab"); await Shot("game");
        await Tab("OptionsTab"); await Shot("options");
        await Tab("RecorderTab"); await Shot("recorder");
        await Tab("RecordingsTab"); await wait(4000); await Shot("recordings");
        await Tab("PlayTab");
        var setup = window.FindControl<Control>("LaunchForm")!.GetVisualDescendants().OfType<ComboBox>().First();
        setup.IsDropDownOpen = true;
        await wait(500);
        var popup = setup.GetVisualDescendants().OfType<global::Avalonia.Controls.Primitives.Popup>().First();
        SaveVisual(popup.Child!, Path.Combine(outDir, $"popup-combo-{suffix}.png"), scale);
        setup.IsDropDownOpen = false;
        await wait(300);

        var menu = new ContextMenu();
        MenuItem Add(string text, bool enabled = true) { var item = new MenuItem { Header = text, IsEnabled = enabled }; menu.Items.Add(item); return item; }
        Add("Play", false); Add("Record"); menu.Items.Add(new Separator()); Add("Open with Windows", false); Add("Show in Explorer"); Add("Open code");
        var anchor = window.FindControl<Control>("PlayButton")!;
        menu.Open(anchor);
        await wait(500);
        SaveVisual(menu, Path.Combine(outDir, $"popup-menu-{suffix}.png"), scale);
        menu.Close();
        await wait(300);

        await Tab("SettingsTab"); await wait(500);
        var sv = window.FindControl<Control>("SettingsView")!;
        foreach (var rb in sv.GetVisualDescendants().OfType<RadioButton>().Where(r => r.GroupName == "SettingsTab").ToList())
        {
            rb.IsChecked = true;
            await wait(700);
            await Shot("settings-" + ((string)rb.Content!).ToLowerInvariant());
            if ((string)rb.Content! == "Lighting")
            {
                sv.GetVisualDescendants().OfType<TextBox>().First().Text = "ambient";
                await wait(700);
                var swatch = sv.GetVisualDescendants().OfType<Border>().First(x => x.Width == 22 && x.IsEffectivelyVisible);
                var pointer = new global::Avalonia.Input.Pointer(0, global::Avalonia.Input.PointerType.Mouse, true);
                swatch.RaiseEvent(new global::Avalonia.Input.PointerReleasedEventArgs(swatch, pointer, window, default, 0,
                    new global::Avalonia.Input.PointerPointProperties(global::Avalonia.Input.RawInputModifiers.None, global::Avalonia.Input.PointerUpdateKind.LeftButtonReleased),
                    global::Avalonia.Input.KeyModifiers.None, global::Avalonia.Input.MouseButton.Left) { RoutedEvent = global::Avalonia.Input.InputElement.PointerReleasedEvent });
                await wait(800);
                var pop = sv.GetVisualDescendants().OfType<global::Avalonia.Controls.Primitives.Popup>().First(x => x.IsOpen);
                SaveVisual(pop.Child!, Path.Combine(outDir, $"popup-picker-{suffix}.png"), scale);
                pop.IsOpen = false;
                sv.GetVisualDescendants().OfType<TextBox>().First().Text = "";
                await wait(300);
            }
        }
    }

    public static void SaveVisual(Control visual, string path, double scale)
    {
        // The popup's own root, which has the background and what is drawn round the child.
        if (TopLevel.GetTopLevel(visual) is Control root && root != visual && root is not Window)
        {
            visual = root;
        }

        int w = (int)Math.Ceiling(visual.Bounds.Width * scale), h = (int)Math.Ceiling(visual.Bounds.Height * scale);
        if (w < 1 || h < 1)
        {
            return;
        }

        using var bmp = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96 * scale, 96 * scale));
        bmp.Render(visual);
        bmp.Save(path);
    }

    public static void Save(Window window, string path, double scale)
    {
        int w = (int)Math.Round(window.Bounds.Width * scale), h = (int)Math.Round(window.Bounds.Height * scale);
        using var bmp = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96 * scale, 96 * scale));
        bmp.Render(window);
        bmp.Save(path);
    }
}
