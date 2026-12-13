using System.Windows;
using System.Windows.Controls;

namespace Super.Launcher;

// The Play tab's form: how to build and start the game. The window holds the rest of LaunchSettings.
public partial class LaunchForm : UserControl
{
    private GameProfile _profile = new();
    private string[] _graphicsProfiles = [""];
    private string[] _configurations = [""];
    private bool _showing;

    public LaunchForm() => InitializeComponent();

    public event Action? ModeChanged;

    // A configuration was picked by hand, not shown by Show.
    public event Action<LaunchConfiguration>? ConfigurationPicked;

    public LaunchMode Mode => HotReloadMode.IsChecked == true ? LaunchMode.HotReload
        : LoadSaveMode.IsChecked == true ? LaunchMode.LoadSave
        : LaunchMode.Run;

    public bool EmbedsGame => EmbedBox.IsChecked == true;

    // The game's graphics profiles and configurations to pick from.
    public void Load(GameProfile profile)
    {
        _profile = profile;
        _graphicsProfiles = ["", .. profile.GraphicsProfiles];
        GraphicsBox.ItemsSource = _graphicsProfiles.Select(name => name == "" ? "(game default)" : name).ToList();
        _configurations = ["", .. profile.Configurations.Select(configuration => configuration.Name)];
        ConfigurationBox.ItemsSource = _configurations.Select(name => name == "" ? "(none)" : name).ToList();
        ConfigurationLabel.Visibility = ConfigurationBox.Visibility = profile.Configurations.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Show(LaunchSettings settings)
    {
        _showing = true;
        ConfigurationBox.SelectedIndex = Math.Max(0, Array.IndexOf(_configurations, settings.ConfigurationName));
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
        SeedBox.Text = settings.Seed;
        GraphicsBox.SelectedIndex = Math.Max(0, Array.IndexOf(_graphicsProfiles, settings.Graphics));
        DebugBox.Text = settings.DebugChannels;
        ExtraArgsBox.Text = settings.ExtraArgs;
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
        EmbedGame = EmbedsGame,
        Seed = SeedBox.Text,
        Graphics = _graphicsProfiles[Math.Max(0, GraphicsBox.SelectedIndex)],
        DebugChannels = DebugBox.Text,
        ExtraArgs = ExtraArgsBox.Text,
        ConfigurationName = SelectedConfigurationName,
    };

    // Force full build clears itself after a run.
    public void ClearForceFullBuild() => ForceFullBox.IsChecked = false;

    private string SelectedConfigurationName => _configurations[Math.Max(0, ConfigurationBox.SelectedIndex)];

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        ShowReleaseEnabled();
        ModeChanged?.Invoke();
    }

    // Release only applies to Run.
    private void ShowReleaseEnabled() => ReleaseBox.IsEnabled = RunMode.IsChecked == true;

    private void OnConfigurationChanged(object sender, SelectionChangedEventArgs e)
    {
        ShowConfigurationTip();
        if (!_showing && _profile.Configuration(SelectedConfigurationName) is { } configuration)
        {
            ConfigurationPicked?.Invoke(configuration);
        }
    }

    private void ShowConfigurationTip()
    {
        var configuration = _profile.Configuration(SelectedConfigurationName);
        ConfigurationBox.ToolTip = configuration is null
            ? "A configuration from launcher.json: fills the fields it sets and adds its arguments."
            : string.Join(Environment.NewLine, new[] { configuration.Description, "Arguments: " + string.Join(" ", configuration.Arguments) }.OfType<string>());
    }
}
