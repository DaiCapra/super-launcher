namespace Super.Launcher;

// A named way to start the game, from the "configurations" list in launcher.json. Picking one fills the form's
// fields it sets, and its arguments go to the game on every start while it's picked.
public sealed class LaunchConfiguration
{
    public string Name { get; set; } = "";

    // Shown as the dropdown's tooltip.
    public string? Description { get; set; }

    // Passed to the game after the form's own flags and before the extra arguments.
    public string[] Arguments { get; set; } = [];

    // Form fields to set when it's picked. Null leaves a field as it is.
    public LaunchMode? Mode { get; set; }
    public bool? Release { get; set; }
    public string? Seed { get; set; }
    public string? Graphics { get; set; }
    public string? DebugChannels { get; set; }

    // The settings with this configuration picked and its form fields applied.
    public LaunchSettings ApplyTo(LaunchSettings settings)
    {
        settings.ConfigurationName = Name;
        settings.Mode = Mode ?? settings.Mode;
        settings.Release = Release ?? settings.Release;
        settings.Seed = Seed ?? settings.Seed;
        settings.Graphics = Graphics ?? settings.Graphics;
        settings.DebugChannels = DebugChannels ?? settings.DebugChannels;
        return settings;
    }
}
