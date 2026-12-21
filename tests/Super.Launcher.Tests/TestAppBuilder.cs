using Avalonia;
using Avalonia.Fonts.Inter;
using Avalonia.Headless;
using Super.Launcher;
using Super.Launcher.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace Super.Launcher.Tests;

// The app with the headless platform. Skia draws for real (UseHeadlessDrawing is off), so a window can be saved as a
// picture: see WindowShots. App.Options stays empty, so the app makes no window of its own.
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
