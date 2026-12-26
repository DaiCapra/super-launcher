using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Super.Launcher;

// The Record button and the Recorder tab: where and how the running game saves a video of itself.
public partial class MainWindow
{
    // The Record button writes the marker file, naming a new video, and the running game records until the file goes.
    private void OnGameRecordChanged()
    {
        if (GameRecordButton.IsChecked == true)
        {
            StartRecording();
        }
        else
        {
            EndRecording();
        }

        FocusGameSoon();
    }

    private void StartRecording()
    {
        GameRecordButton.IsChecked = false;
        if (_game is null || _paths.GameRecordFolder is null)
        {
            return;
        }

        if (!Platform.OnPath("ffmpeg"))
        {
            _log.Add("Recording needs ffmpeg on the PATH. Install it with: winget install Gyan.FFmpeg", LogKind.Error);
            return;
        }

        string video;
        try
        {
            video = RecordVideo(File.Exists);
            _recording.Start(video, RecordFrameRate, RecordHeight);
        }
        catch (Exception exception) when (Failure.IsFile(exception) || Failure.IsPath(exception))
        {
            _log.Add($"Couldn't start recording: {exception.Message}", LogKind.Warning);
            return;
        }

        GameRecordButton.IsChecked = true;
        _recordWatch.Start();
        _log.Add($"Recording {video}", LogKind.Step);
    }

    // Also with no recording on, to clear a marker left behind.
    private void EndRecording(bool byGame = false)
    {
        string? video = _recording.Video;
        _recordWatch.Stop();
        GameRecordButton.IsChecked = false;
        try
        {
            _recording.End();
        }
        catch (Exception exception) when (Failure.IsFile(exception))
        {
            _log.Add($"Couldn't stop recording: {exception.Message}", LogKind.Warning);
        }

        if (byGame)
        {
            _log.Add($"The game ended the recording, as it does when its window changes size: {video}", LogKind.Warning);
        }
        else if (video is not null)
        {
            _log.Add($"Recorded {video}", LogKind.Success);
        }
    }

    private void WatchRecording()
    {
        if (_recording.EndedByGame)
        {
            EndRecording(byGame: true);
        }
    }

    // What the Recorder tab's fields say.
    private string RecordFolder() => RecorderOutput.Folder(RecordFolderBox.Text ?? "", _paths.Root, _paths.GameRecordFolder!);

    private int RecordFrameRate => RecordFpsBox.SelectedItem is int rate ? rate : 60;

    private int RecordHeight => RecordHeightBox.SelectedIndex is >= 0 and var index ? RecorderOutput.Heights[index] : 0;

    // The video a recording started now would be saved as.
    private string RecordVideo(Func<string, bool> exists) => RecorderOutput.File(
        RecordFolder(), RecorderOutput.Name(RecordNameBox.Text ?? "", _paths.Profile.Name, DateTime.Now), exists);

    private void ShowRecorder(LaunchSettings settings)
    {
        _showingRecorder = true;
        RecordFolderBox.Text = settings.RecordFolder;
        RecordNameBox.Text = settings.RecordFileName;
        RecordHeightBox.ItemsSource = RecorderOutput.Heights.Select(RecorderOutput.HeightName).ToArray();
        RecordHeightBox.SelectedIndex = Array.IndexOf(RecorderOutput.Heights, RecorderOutput.Height(settings.RecordHeight));
        RecordFpsBox.ItemsSource = RecorderOutput.FrameRates;
        RecordFpsBox.SelectedItem = RecorderOutput.FrameRate(settings.RecordFramesPerSecond);
        _showingRecorder = false;
        ShowRecordPreview();
    }

    private void ReadRecorder(LaunchSettings settings)
    {
        settings.RecordFolder = (RecordFolderBox.Text ?? "").Trim();
        settings.RecordFileName = (RecordNameBox.Text ?? "").Trim();
        settings.RecordFramesPerSecond = RecordFrameRate;
        settings.RecordHeight = RecordHeight;
    }

    internal void ShowRecordPreview()
    {
        if (_paths.GameRecordFolder is null)
        {
            return;
        }

        try
        {
            RecordPreview.Foreground = this.ThemeBrush("SecondaryTextBrush");
            RecordPreview.Text = RecordVideo(_ => false);
        }
        catch (Exception exception) when (Failure.IsPath(exception) || exception is IOException)
        {
            RecordPreview.Foreground = this.ThemeBrush("ErrorBrush");
            RecordPreview.Text = $"That folder can't be used: {exception.Message}";
        }
    }

    private void OnRecorderEdited(object? sender, TextChangedEventArgs e)
    {
        if (!_showingRecorder)
        {
            ShowRecordPreview();
        }
    }

    // Saved as a field is left or the rate picked: a launcher that's killed never gets to save on closing.
    private void OnRecorderChanged(object? sender, RoutedEventArgs e)
    {
        if (!_showingRecorder && IsLoaded)
        {
            SaveSettings();
        }
    }

    private async Task BrowseRecordFolderAsync()
    {
        var options = new FolderPickerOpenOptions { Title = "Where to save recordings", AllowMultiple = false };
        try
        {
            string current = RecordFolder();
            if (Directory.Exists(current))
            {
                options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(current);
            }
        }
        catch (Exception exception) when (Failure.IsPath(exception) || exception is IOException)
        {
            // What is typed isn't a folder: the dialog opens where the system puts it.
        }

        var picked = await StorageProvider.OpenFolderPickerAsync(options);
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } folder)
        {
            // Inside the repo the path stays relative, so the setting reads the same wherever the repo is.
            string relative = Path.GetRelativePath(_paths.Root, folder);
            RecordFolderBox.Text = relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? folder : relative;
            SaveSettings();
        }
    }

    private void OpenRecordFolder()
    {
        try
        {
            OpenFolder(RecordFolder());
        }
        catch (Exception exception) when (Failure.IsRun(exception) || Failure.IsPath(exception))
        {
            _log.Add($"The folder didn't open: {exception.Message}", LogKind.Warning);
        }
    }
}
