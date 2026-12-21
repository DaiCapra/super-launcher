using System.Diagnostics;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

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

        Dispatcher.UIThread.InvokeAsync(FocusGameIfSelected, DispatcherPriority.Input);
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
            Directory.CreateDirectory(Path.GetDirectoryName(video)!);
            Directory.CreateDirectory(Path.GetDirectoryName(_paths.GameRecordFile)!);
            // The video, its frame rate and its height (0 for the window's): what the game reads.
            File.WriteAllText(_paths.GameRecordFile, $"{video}\n{(RecordFpsBox.SelectedItem is int rate ? rate : 60)}\n{RecordHeight()}");
        }
        catch (Exception exception) when (IsFileError(exception) || exception is ArgumentException or NotSupportedException)
        {
            _log.Add($"Couldn't start recording: {exception.Message}", LogKind.Warning);
            return;
        }

        _recordingVideo = video;
        GameRecordButton.IsChecked = true;
        _recordWatch.Start();
        _log.Add($"Recording {video}", LogKind.Step);
    }

    // Takes the marker away, which the game finishes its video on. Also with no recording on, to clear a marker left behind.
    private void EndRecording()
    {
        _recordWatch.Stop();
        GameRecordButton.IsChecked = false;
        try
        {
            File.Delete(_paths.GameRecordFile);
        }
        catch (DirectoryNotFoundException)
        {
            // The folder is made by the first save: no folder, no marker.
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            _log.Add($"Couldn't stop recording: {exception.Message}", LogKind.Warning);
        }

        if (_recordingVideo is { } video)
        {
            _recordingVideo = null;
            _log.Add($"Recorded {video}", LogKind.Success);
        }
    }

    // The game deletes the marker when its video ends by itself, as it does when the game's window changes size.
    private void WatchRecording()
    {
        if (_recordingVideo is { } video && !File.Exists(_paths.GameRecordFile))
        {
            _recordingVideo = null;
            EndRecording();
            _log.Add($"The game ended the recording, as it does when its window changes size: {video}", LogKind.Warning);
        }
    }

    // The marker's companion, which a launcher that was killed mid-recording leaves behind.
    private void DeleteOpenMarker()
    {
        try
        {
            File.Delete(_paths.GameRecordFile + ".open");
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            // Nothing to clear, or nothing that can be.
        }
    }

    // Waits for a game that was told to stop recording to finish its video: killed before, it would leave a broken
    // file. The game keeps a second file beside the marker for as long as it has a video open.
    private async Task VideoSavedAsync(RunningProcess game)
    {
        string open = _paths.GameRecordFile + ".open";
        var limit = Stopwatch.StartNew();
        while (File.Exists(open) && !game.HasExited && limit.Elapsed < TimeSpan.FromSeconds(15))
        {
            await Task.Delay(50);
        }
    }

    // The video a recording started now would be saved as, from the Recorder tab.
    private string RecordVideo(Func<string, bool> exists) => RecorderOutput.File(
        RecorderOutput.Folder(RecordFolderBox.Text ?? "", _paths.Root, _paths.GameRecordFolder!),
        RecorderOutput.Name(RecordNameBox.Text ?? "", _paths.Profile.Name, DateTime.Now), exists);

    private int RecordHeight() => RecordHeightBox.SelectedIndex is >= 0 and var index ? RecorderOutput.Heights[index] : 0;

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
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            RecordPreview.Foreground = this.ThemeBrush("ErrorBrush");
            RecordPreview.Text = $"That folder can't be used: {exception.Message}";
        }
    }

    private void OnRecorderEdited(object? sender, TextChangedEventArgs e)
    {
        if (!_showingRecorder && RecordPreview is not null)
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
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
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
            string folder = RecordFolder();
            Directory.CreateDirectory(folder);
            Platform.OpenFolder(folder);
        }
        catch (Exception exception) when (IsRunError(exception) || exception is ArgumentException or NotSupportedException)
        {
            _log.Add($"The folder didn't open: {exception.Message}", LogKind.Warning);
        }
    }

    private string RecordFolder() => RecorderOutput.Folder(RecordFolderBox.Text ?? "", _paths.Root, _paths.GameRecordFolder!);
}
