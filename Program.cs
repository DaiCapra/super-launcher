using Avalonia;
using Avalonia.Fonts.Inter;

namespace Super.Launcher;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var options = LaunchOptions.Parse(args, Environment.CurrentDirectory);

        // --send needs no window: it prints what the open launcher answers and returns its exit code.
        if (options.Command is not null)
        {
            return Send(options);
        }

        App.Options = options;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();

    private static int Send(LaunchOptions options)
    {
        if (options.Root is null)
        {
            Console.Error.WriteLine(options.Error);
            return RemoteControl.Failed;
        }

        int code = RemoteControl.Send(RemoteControl.PipeName(options.Root), options.Command!, Console.Out);
        if (code == RemoteControl.NoLauncher)
        {
            Console.Out.WriteLine($"No launcher is open on {options.Root}.");
        }

        return code;
    }
}
