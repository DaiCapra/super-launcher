namespace Super.Launcher;

// A checkbox on the Play tab, from the "switches" list in launcher.json, or a choice in its Renderer dropdown, from the
// "renderers" list. While it's ticked or picked, its arguments go to the game on every start, whatever configuration is
// picked.
public sealed class LaunchSwitch
{
    public string Name { get; set; } = "";

    // Shown as the checkbox's or the dropdown's tooltip.
    public string? Description { get; set; }

    // Passed to the game after the picked configuration's and before the extra arguments.
    public string[] Arguments { get; set; } = [];
}
