using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Super.Launcher;

// What the buttons and the menu do with the picked recording: open its video or folder, open its code, record it.
internal sealed partial class RecordingsView
{
    private string? VideoFile(RecordingEntry entry)
    {
        if (entry.Path is not { Length: > 0 } path || _paths is null)
        {
            return null;
        }

        string full = Path.GetFullPath(Path.Combine(_paths.Root, path));
        return File.Exists(full) ? full : null;
    }

    // The picked recording's video, selected in the file manager; for a kind or group, the first of theirs that exists;
    // with none, the folder the results are written to.
    private void OpenFolder()
    {
        if (_paths is null || _profile is null)
        {
            return;
        }

        var picked = (_tree.SelectedItem as TreeViewItem)?.Tag is Node node ? node.Ids : [];
        string? video = _entries.Where(entry => picked.Contains(entry.Id)).Select(VideoFile).FirstOrDefault(file => file is not null);
        try
        {
            if (video is not null)
            {
                Platform.Reveal(video);
            }
            else
            {
                Platform.OpenFolder(ResultsFolder());
            }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Append($"The folder didn't open: {e.Message}", LogKind.Warning);
        }
    }

    // The first source file whose text holds the id as a string literal, and the line it is on.
    internal (string File, int Line)? FindCode(string id)
    {
        string literal = $"\"{id}\"";
        foreach (string folder in _profile!.Sources)
        {
            string root = Path.GetFullPath(Path.Combine(_paths!.Root, folder));
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).OrderBy(file => file, StringComparer.Ordinal))
            {
                try
                {
                    int line = 0;
                    foreach (string text in File.ReadLines(file))
                    {
                        line++;
                        if (text.Contains(literal, StringComparison.Ordinal))
                        {
                            return (file, line);
                        }
                    }
                }
                catch (IOException)
                {
                    // Skip a file that can't be read.
                }
            }
        }

        return null;
    }

    private void OpenCode(RecordingEntry entry)
    {
        if (FindCode(entry.Id) is not { } found)
        {
            return;
        }

        try
        {
            Platform.StartEditor(_profile!.Editor, found.File, found.Line);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Append($"{_profile!.Editor} didn't start: {e.Message}", LogKind.Warning);
        }
    }

    private string ResultsFolder()
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(Path.Combine(_paths!.Root, _profile!.Results)))!;
        Directory.CreateDirectory(folder);
        return folder;
    }

    // Plays the file in the system's player. It is also what is left when this page has no video library.
    private void OpenVideo()
    {
        if (_current is { } entry && VideoFile(entry) is { } file)
        {
            try
            {
                Platform.OpenFile(file);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Append($"{file} didn't open: {e.Message}", LogKind.Warning);
            }
        }
    }

    // A double click on a recording plays its video. On a kind or group it only opens or closes the branch.
    private void OnDoubleClick(object? sender, TappedEventArgs e)
    {
        if (ItemAt(e.Source) is { Tag: Node { Entry: { } } })
        {
            e.Handled = true;
            PlayPicked();
        }
    }

    // Plays the picked recording's video from where it is, or from the start if it had ended up elsewhere.
    private void PlayPicked()
    {
        if (_current is not { } entry || VideoFile(entry) is not { } file)
        {
            return;
        }

        if (file == _loadedVideo)
        {
            PlayVideo();
        }
        else
        {
            ShowVideo(file);
        }
    }

    // A right click picks the row under it, then the menu is built for what is picked.
    private void OnRightClick(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(_tree).Properties.IsRightButtonPressed && ItemAt(e.Source) is { } item)
        {
            _tree.SelectedItem = item;
            item.Focus();
        }
    }

    // The menu is built for what is picked when it is asked for, before it opens. Away from a row there is none.
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        bool onRow = e.TryGetPosition(_tree, out var point) ? ItemAt(_tree.InputHitTest(point)) is not null : _tree.SelectedItem is not null;
        if ((_tree.SelectedItem as TreeViewItem)?.Tag is not Node node || !onRow)
        {
            e.Handled = true;
            return;
        }

        var menu = _tree.ContextMenu!;
        menu.Items.Clear();
        void Add(string header, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        bool idle = _running is null && !_starting;
        string system = Platform.Current == HostOs.Windows ? "Windows" : "the system";
        string folder = Platform.Current switch
        {
            HostOs.Windows => "Show in Explorer",
            HostOs.MacOS => "Show in Finder",
            _ => "Show in the file manager",
        };
        if (node.Entry is { } entry)
        {
            bool hasVideo = VideoFile(entry) is not null;
            Add("Play", PlayPicked, hasVideo);
            Add("Record", () => Record([entry.Id]), idle);
            menu.Items.Add(new Separator());
            Add($"Open with {system}", OpenVideo, hasVideo);
            Add(folder, OpenFolder);
            if (_profile!.Sources.Length > 0)
            {
                Add("Open code", () => OpenCode(entry), FindCode(entry.Id) is not null);
            }
        }
        else
        {
            Add($"Record {node.Ids.Count} recordings", () => Record(node.Ids), idle && node.Ids.Count > 0);
            menu.Items.Add(new Separator());
            Add(folder, OpenFolder);
        }
    }
}
