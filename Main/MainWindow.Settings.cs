namespace Super.Launcher;

// The settings the window saves: what the Play tab's form and the rest of the window hold, loaded on start and saved
// with each Play and Build. Also the Options tab's Defender exclusions.
public partial class MainWindow
{
    private async void ChangeExclusionsAsync(bool add)
    {
        AddExclusionsButton.IsEnabled = RemoveExclusionsButton.IsEnabled = false;
        ShowExclusionResult("Waiting for the UAC prompt…", "SecondaryTextBrush");

        string[] folders = DefenderExclusions.Folders(_paths);
        string? error = await DefenderExclusions.ChangeAsync(folders, add);
        string done = add ? "Added Defender exclusions" : "Removed Defender exclusions";
        string text = error is null ? $"{done} for {folders.Length} folders." : $"Couldn't change the exclusions: {error}.";
        ShowExclusionResult(text, error is null ? "SuccessBrush" : "ErrorBrush");
        _log.Add(text, error is null ? LogKind.Success : LogKind.Error);

        AddExclusionsButton.IsEnabled = RemoveExclusionsButton.IsEnabled = true;
    }

    private void ShowExclusionResult(string text, string brush)
    {
        ExclusionResult.Foreground = this.ThemeBrush(brush);
        ExclusionResult.Text = text;
    }

    internal void ShowSettings(LaunchSettings settings)
    {
        LaunchForm.Show(settings);
        StartBox.SelectedValue = ShownStart(settings.Start);
        CoverTaskbarBox.IsChecked = settings.CoverTaskbar;
        LogPanel.ShowInfo = settings.ShowLogInfo;
        LogPanel.ShowWarnings = settings.ShowLogWarnings;
        LogPanel.ShowErrors = settings.ShowLogErrors;
        ShowStartEnabled();
        ShowRecorder(settings);
    }

    // The Play tab's form, with what the rest of the window holds.
    internal LaunchSettings ReadSettings()
    {
        var settings = LaunchForm.Read();
        settings.Start = StartBox.SelectedValue is StartKind start ? start : StartKind.QuickStart;
        settings.CoverTaskbar = CoverTaskbar;
        settings.ShowLogInfo = LogPanel.ShowInfo;
        settings.ShowLogWarnings = LogPanel.ShowWarnings;
        settings.ShowLogErrors = LogPanel.ShowErrors;
        settings.SettingsTab = SettingsView?.ActiveTab ?? "";
        ReadRecorder(settings);
        return settings;
    }

    // Picking a configuration fills the fields it sets; its arguments are added at launch.
    private void OnConfigurationPicked(LaunchConfiguration configuration) => ShowSettings(configuration.ApplyTo(ReadSettings()));

    internal void SaveSettings()
    {
        if (_background)
        {
            return;
        }

        try
        {
            ReadSettings().Save(_paths.SettingsFile);
        }
        catch (Exception e) when (Failure.IsFile(e))
        {
            _log.Add($"Couldn't save settings: {e.Message}", LogKind.Warning);
        }
    }

    // Loading the latest save decides the start itself.
    private void ShowStartEnabled() => StartBox.IsEnabled = LaunchForm.Mode != LaunchMode.LoadSave;

    // The saved start if the game offers it, else the first it does. Starts it doesn't offer are shown disabled.
    private StartKind ShownStart(StartKind saved)
    {
        if (_paths.Profile.Starts is not { } starts)
        {
            return saved;
        }

        NormalStart.IsEnabled = starts.Has(StartKind.Normal);
        QuickStart.IsEnabled = starts.Has(StartKind.QuickStart);
        QuickloadStart.IsEnabled = starts.Has(StartKind.Quickload);
        StartKind[] order = [saved, StartKind.QuickStart, StartKind.Quickload, StartKind.Normal];
        return order.FirstOrDefault(starts.Has, saved);
    }
}
