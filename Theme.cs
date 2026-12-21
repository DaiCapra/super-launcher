using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Super.Launcher;

// The app's brushes and icons (App.axaml, Icons.axaml) by key, and brushes of the launcher's own that never change.
internal static class Theme
{
    public static IBrush ThemeBrush(this Control control, string key) => (IBrush)ThemeResource(control, key);

    public static Color ThemeColor(this Control control, string key) => (Color)ThemeResource(control, key);

    public static Geometry ThemeGeometry(this Control control, string key) => (Geometry)ThemeResource(control, key);

    public static FontFamily ThemeFont(this Control control, string key) => (FontFamily)ThemeResource(control, key);

    // Styles are classes here, not keyed styles: control.Classes.Add("AccentButton").
    public static void ThemeClass(this Control control, string name) => control.Classes.Add(name);

    // Skia draws light text on dark about a sixth heavier than WPF did (the same on Consolas, which has one regular
    // weight, so it is the drawing, not the font): a mono line at Normal looks bold beside WPF's. A weight lighter keeps
    // the look. Step lines were semi-bold in WPF, so they are Normal here. Elsewhere the fonts draw as they are.
    public static FontWeight MonoWeight { get; } = OperatingSystem.IsWindows() ? FontWeight.Light : FontWeight.Normal;

    public static FontWeight MonoStepWeight { get; } = OperatingSystem.IsWindows() ? FontWeight.Normal : FontWeight.SemiBold;

    public static IBrush Frozen(Color color) => new ImmutableSolidColorBrush(color);

    private static object ThemeResource(Control control, string key)
    {
        if (control.TryFindResource(key, control.ActualThemeVariant, out var value) && value is not null)
        {
            return value;
        }

        if (Application.Current is { } app && app.TryFindResource(key, app.ActualThemeVariant, out value) && value is not null)
        {
            return value;
        }

        throw new KeyNotFoundException($"No theme resource '{key}'.");
    }
}
