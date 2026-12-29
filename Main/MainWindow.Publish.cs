using System.Diagnostics;
using System.IO;

namespace Super.Launcher;

// Build exe (see ExeBuilder) and the footer's other buttons.
public partial class MainWindow
{
    private async void BuildExe()
    {
        if (_busy)
        {
            return;
        }

        _builder.Reset();
        SetBusy(true, "Publishing");
        _log.Add("");
        _log.Add("Build exe", LogKind.Step);

        string status;
        try
        {
            status = await new ExeBuilder(_paths, _log, _builder, LaunchForm.NativeExe).BuildAsync(part => SetBusy(true, part));
        }
        catch (Exception exception) when (Failure.IsRun(exception))
        {
            _log.Add($"Couldn't build the exe: {exception.Message}", LogKind.Error);
            status = "Build exe failed";
        }

        SetBusy(false, status, failed: status is not (ExeBuilder.Built or "Stopped"));
    }

    // The published exe, started on its own: it outlives the launcher and its output isn't logged, as for a player.
    private void RunExe()
    {
        string exe = LaunchForm.NativeExe ? _paths.NativePublishedExe : _paths.PublishedExe;
        if (!File.Exists(exe))
        {
            _log.Add($"There's no {exe} yet. Build exe makes it.", LogKind.Error);
            return;
        }

        _log.Add($"Run exe: {exe}", LogKind.Step);
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
    }

    private static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Platform.OpenFolder(folder);
    }
}
