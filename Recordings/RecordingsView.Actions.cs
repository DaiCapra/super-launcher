using Avalonia.Controls;
using Avalonia.Input;

namespace Super.Launcher;

// What the buttons and the menu do with the picked recording: open its video or folder, open its code, record it.
internal sealed partial class RecordingsView
{
    private string ResultsFile => _paths!.FromRoot(_profile!.Results);

    private string? VideoFile(RecordingEntry entry)
    {
        if (entry.Path is not { Length: > 0 } path || _paths is null)
        {
            return null;
        }

        string full = _paths.FromRoot(path);
        return File.Exists(full) ? full : null;
    }

    private string? PickedVideo() => _tree.Picked?.Entry is { } entry ? VideoFile(entry) : null;

    // The picked recording's video, selected in the file manager; for a kind or group, the first of theirs that exists;
    // with none, the folder the results are written to.
    private void OpenFolder()
    {
        if (_paths is null)
        {
            return;
        }

        var picked = _tree.PickedIds;
        string? video = _entries.Where(entry => picked.Contains(entry.Id)).Select(VideoFile).FirstOrDefault(file => file is not null);
        TryOpen("The folder didn't open", () =>
        {
            if (video is not null)
            {
                Platform.Reveal(video);
                return;
            }

            string folder = Path.GetDirectoryName(ResultsFile)!;
            Directory.CreateDirectory(folder);
            Platform.OpenFolder(folder);
        });
    }

    // The first source file whose text holds the id as a string literal, and the line it is on.
    internal (string File, int Line)? FindCode(string id)
    {
        string literal = $"\"{id}\"";
        foreach (string folder in _profile!.Sources)
        {
            string root = _paths!.FromRoot(folder);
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
        if (FindCode(entry.Id) is { } found)
        {
            string editor = _profile!.Editor;
            TryOpen($"{editor} didn't start", () => Platform.StartEditor(editor, found.File, found.Line));
        }
    }

    // Plays the file in the system's player. It is also what is left when this page has no video library.
    private void OpenVideo()
    {
        if (PickedVideo() is { } file)
        {
            TryOpen($"{file} didn't open", () => Platform.OpenFile(file));
        }
    }

    // Starts another program, or says in the log why it didn't.
    private void TryOpen(string failure, Action open)
    {
        try
        {
            open();
        }
        catch (Exception e) when (Failure.IsProcess(e))
        {
            Append($"{failure}: {e.Message}", LogKind.Warning);
        }
    }

    // A double click on a recording plays its video. On a kind or group it only opens or closes the branch.
    private void OnDoubleClick(object? sender, TappedEventArgs e)
    {
        if (RecordingsTree.NodeOf(RecordingsTree.ItemAt(e.Source)) is { Entry: not null })
        {
            e.Handled = true;
            PlayPicked();
        }
    }

    // Plays the picked recording's video from where it is, or from the start if it had ended up elsewhere.
    private void PlayPicked()
    {
        if (PickedVideo() is { } file)
        {
            _video.Play(file);
        }
    }

    // The menu is built for what is picked when it is asked for, before it opens. Away from a row there is none.
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        bool onRow = e.TryGetPosition(_tree, out var point) ? RecordingsTree.ItemAt(_tree.InputHitTest(point)) is not null : _tree.SelectedItem is not null;
        if (_tree.Picked is not { } node || !onRow)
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
            Add("Record", () => Record([entry.Id]), IsIdle);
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
            Add($"Record {node.Ids.Count} recordings", () => Record(node.Ids), IsIdle && node.Ids.Count > 0);
            menu.Items.Add(new Separator());
            Add(folder, OpenFolder);
        }
    }
}
