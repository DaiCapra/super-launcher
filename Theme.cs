using System.Windows;
using System.Windows.Media;

namespace Super.Launcher;

// The app's brushes and styles (App.xaml) by key, and brushes of the launcher's own that never change.
internal static class Theme
{
    public static Brush ThemeBrush(this FrameworkElement element, string key) => (Brush)element.FindResource(key);

    public static Style ThemeStyle(this FrameworkElement element, string key) => (Style)element.FindResource(key);

    public static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
