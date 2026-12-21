using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Super.Launcher;

// The Play tab's form: how to build and start the game. The window holds the rest of LaunchSettings.
public partial class LaunchForm : UserControl
{
    private GameProfile _profile = new();
    private string[] _graphicsProfiles = [""];
    private string[] _renderers = [""];
    private string[] _configurations = [""];
    private string[] _configurationLabels = ["(none)"];
    private bool _showing;
    private bool _embedSupported = Platform.Current == HostOs.Windows;
    private bool _embedSetting;
    private readonly ComboSearch _configurationSearch;

    public LaunchForm()
    {
        InitializeComponent();
        _configurationSearch = new ComboSearch(ConfigurationBox, "Search setups", MatchesConfiguration);
        foreach (var mode in new[] { RunMode, HotReloadMode, LoadSaveMode })
        {
            mode.IsCheckedChanged += OnModeChanged;
        }

        ConfigurationBox.SelectionChanged += OnConfigurationChanged;
        RendererBox.SelectionChanged += OnRendererChanged;
        EmbedBox.IsCheckedChanged += (_, _) => _embedSetting = EmbedBox.IsChecked == true;
        ShowEmbedSupported();
    }

    public event Action? ModeChanged;

    // A configuration was picked by hand, not shown by Show.
    public event Action<LaunchConfiguration>? ConfigurationPicked;

    public LaunchMode Mode => HotReloadMode.IsChecked == true ? LaunchMode.HotReload
        : LoadSaveMode.IsChecked == true ? LaunchMode.LoadSave
        : LaunchMode.Run;

    // Playing in the launcher needs the game's window to be a child of ours, which only Windows does. Elsewhere the game
    // never embeds, and its setting is kept as it was saved.
    public bool EmbedsGame => _embedSupported && EmbedBox.IsChecked == true;

    // Whether "Play in launcher" is offered. Windows only; settable so a test can try the other systems.
    internal bool EmbedSupported
    {
        get => _embedSupported;
        set
        {
            _embedSupported = value;
            ShowEmbedSupported();
        }
    }

    internal ComboSearch ConfigurationSearch => _configurationSearch;

    // The game's graphics profiles, renderers, configurations and switches to pick from.
    public void Load(GameProfile profile)
    {
        _profile = profile;
        _graphicsProfiles = ["", .. profile.GraphicsProfiles];
        GraphicsBox.ItemsSource = _graphicsProfiles.Select(name => name == "" ? "(game default)" : name).ToList();
        _renderers = ["", .. profile.Renderers.Select(renderer => renderer.Name)];
        RendererBox.ItemsSource = _renderers.Select(name => name == "" ? "(game default)" : name).ToList();
        RendererLabel.IsVisible = RendererBox.IsVisible = profile.Renderers.Length > 0;
        _configurations = ["", .. profile.Configurations.Select(configuration => configuration.Name)];
        _configurationLabels = [.. _configurations.Select(name => name == "" ? "(none)" : name)];
        ConfigurationBox.ItemsSource = _configurationLabels;
        ConfigurationLabel.IsVisible = ConfigurationBox.IsVisible = profile.Configurations.Length > 0;
        SwitchPanel.Children.Clear();
        foreach (var item in profile.Switches)
        {
            var box = new CheckBox { Content = item.Name, Tag = item.Name };
            ToolTip.SetTip(box, Tip(item.Description, item.Arguments));
            SwitchPanel.Children.Add(box);
        }
    }

    public void Show(LaunchSettings settings)
    {
        _showing = true;
        ConfigurationBox.SelectedItem = _configurationLabels[Math.Max(0, Array.IndexOf(_configurations, settings.ConfigurationName))];
        ShowConfigurationTip();
        _showing = false;
        RunMode.IsChecked = settings.Mode == LaunchMode.Run;
        HotReloadMode.IsChecked = settings.Mode == LaunchMode.HotReload;
        LoadSaveMode.IsChecked = settings.Mode == LaunchMode.LoadSave;
        ReleaseBox.IsChecked = settings.Release;
        ForceFullBox.IsChecked = settings.ForceFullBuild;
        TieredJitBox.IsChecked = settings.TieredJit;
        GpuCrashDumpsBox.IsChecked = settings.GpuCrashDumps;
        EmbedBox.IsChecked = settings.EmbedGame;
        _embedSetting = settings.EmbedGame;
        SeedBox.Text = settings.Seed;
        GraphicsBox.SelectedIndex = Math.Max(0, Array.IndexOf(_graphicsProfiles, settings.Graphics));
        RendererBox.SelectedIndex = Math.Max(0, Array.IndexOf(_renderers, settings.Renderer));
        DebugBox.Text = settings.DebugChannels;
        ExtraArgsBox.Text = settings.ExtraArgs;
        foreach (var box in SwitchBoxes)
        {
            box.IsChecked = settings.Switches.Contains((string)box.Tag!);
        }

        ShowReleaseEnabled();
    }

    // The form's fields. The others are left at their defaults.
    public LaunchSettings Read() => new()
    {
        Mode = Mode,
        Release = ReleaseBox.IsChecked == true,
        ForceFullBuild = ForceFullBox.IsChecked == true,
        TieredJit = TieredJitBox.IsChecked == true,
        GpuCrashDumps = GpuCrashDumpsBox.IsChecked == true,
        EmbedGame = _embedSupported ? EmbedBox.IsChecked == true : _embedSetting,
        Seed = SeedBox.Text ?? "",
        Graphics = _graphicsProfiles[Math.Max(0, GraphicsBox.SelectedIndex)],
        Renderer = SelectedRendererName,
        DebugChannels = DebugBox.Text ?? "",
        ExtraArgs = ExtraArgsBox.Text ?? "",
        ConfigurationName = SelectedConfigurationName,
        Switches = [.. SwitchBoxes.Where(box => box.IsChecked == true).Select(box => (string)box.Tag!)],
    };

    // Force full build clears itself after a run.
    public void ClearForceFullBuild() => ForceFullBox.IsChecked = false;

    private IEnumerable<CheckBox> SwitchBoxes => SwitchPanel.Children.OfType<CheckBox>();

    private string SelectedRendererName => _renderers[Math.Max(0, RendererBox.SelectedIndex)];

    // By the label, not the index: the search filters the list, which moves the indices.
    private string SelectedConfigurationName =>
        _configurations[Math.Max(0, Array.IndexOf(_configurationLabels, ConfigurationBox.SelectedItem as string))];

    private void ShowEmbedSupported() => EmbedBox.IsVisible = _embedSupported;

    // Every word of the query in the setup's name, as the recordings search matches, or plainly in its description.
    private bool MatchesConfiguration(object item, string query)
    {
        string name = (string)item;
        string description = _profile.Configuration(_configurations[Array.IndexOf(_configurationLabels, name)])?.Description ?? "";
        return query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(term =>
            FuzzyMatch.Find(term, name) is not null || description.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    // Like WPF's Checked: only the button that becomes checked counts, not the one that is left.
    private void OnModeChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { IsChecked: true })
        {
            ShowReleaseEnabled();
            ModeChanged?.Invoke();
        }
    }

    // Release only applies to Run.
    private void ShowReleaseEnabled() => ReleaseBox.IsEnabled = RunMode.IsChecked == true;

    private void OnConfigurationChanged(object? sender, SelectionChangedEventArgs e)
    {
        // The search narrowing the list is no pick.
        if (_configurationSearch.Filtering || ConfigurationBox.SelectedItem is null)
        {
            return;
        }

        ShowConfigurationTip();
        if (!_showing && _profile.Configuration(SelectedConfigurationName) is { } configuration)
        {
            ConfigurationPicked?.Invoke(configuration);
        }
    }

    private void OnRendererChanged(object? sender, SelectionChangedEventArgs e) =>
        ToolTip.SetTip(RendererBox, _profile.Renderer(SelectedRendererName) is { } renderer
            ? Tip(renderer.Description, renderer.Arguments)
            : "What the game draws with. The default lets the game pick.");

    private void ShowConfigurationTip()
    {
        var configuration = _profile.Configuration(SelectedConfigurationName);
        ToolTip.SetTip(ConfigurationBox, configuration is null
            ? "A configuration from launcher.json: fills the fields it sets and adds its arguments."
            : Tip(configuration.Description, configuration.Arguments));
    }

    // What a configuration, a renderer or a switch does, and the arguments it adds.
    private static string Tip(string? description, string[] arguments) =>
        string.Join(Environment.NewLine, new[] { description, "Arguments: " + string.Join(" ", arguments) }.OfType<string>());
}
