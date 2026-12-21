namespace Super.Launcher.Tests;

// A temporary game folder with a fake recordings script, answering -List -Json and making a recording by copying a small
// mp4, as the real one (see erdenstone-recordings.ps1) does. Deleted with everything in it on Dispose.
//
// The recordings: tips chop-wood and fell-tree (group woodcutting) and fishing (water), demos intro and finale (story),
// and the demo "broken", which always fails. "slow" starts a child process and waits a minute, for cancelling.
internal sealed class RecordingsGame : IDisposable
{
    public const string Launcher = """
        {
          "name": "Test",
          "gameProject": "src/Test.csproj",
          "recordings": { "script": "scripts/recordings.ps1", "sources": ["src"], "editor": "no-such-editor" }
        }
        """;

    private const string Script = """
        [CmdletBinding(PositionalBinding = $false)]
        param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Ids = @(), [switch]$List, [switch]$Json, [switch]$Build)
        $root = Split-Path -Parent $PSScriptRoot
        $folder = Join-Path $root 'out/recordings'
        New-Item -ItemType Directory -Force $folder | Out-Null
        $resultsPath = Join-Path $folder 'results.json'
        $all = @(
            @{ id = 'chop-wood'; kind = 'tip'; group = 'woodcutting' },
            @{ id = 'fell-tree'; kind = 'tip'; group = 'woodcutting' },
            @{ id = 'fishing'; kind = 'tip'; group = 'water' },
            @{ id = 'intro'; kind = 'demo'; group = 'story' },
            @{ id = 'finale'; kind = 'demo'; group = 'story' },
            @{ id = 'broken'; kind = 'demo'; group = 'story' },
            @{ id = 'slow'; kind = 'demo'; group = 'story' }
        )
        $results = @{}
        if (Test-Path $resultsPath) {
            foreach ($property in (Get-Content $resultsPath -Raw | ConvertFrom-Json).PSObject.Properties) { $results[$property.Name] = $property.Value }
        }

        if ($Build) {
            Set-Content (Join-Path $folder 'built.txt') 'built'
        }

        if ($List) {
            [Console]::Error.WriteLine('listing')
            $rows = foreach ($recording in $all) {
                $result = $results[$recording.id]
                [pscustomobject][ordered]@{
                    id = $recording.id; kind = $recording.kind; group = $recording.group
                    status = if ($result) { $result.status } else { $null }
                    message = if ($result) { $result.message } else { $null }
                    finished = if ($result) { $result.finished } else { $null }
                    seconds = if ($result) { $result.seconds } else { $null }
                    path = if ($result) { $result.path } else { $null }
                }
            }
            ConvertTo-Json -InputObject @($rows) -Depth 4
            exit 0
        }

        $queue = if ($Ids.Count -gt 0) { $Ids } else { @($all | ForEach-Object { $_.id } | Where-Object { $_ -ne 'slow' }) }
        $number = 0
        $failed = 0
        foreach ($id in $queue) {
            $number++
            Write-Host "Recording ${number}/$($queue.Count): $id (up to 5 s of video)..."
            if ($id -eq 'slow') {
                $child = Start-Process pwsh -ArgumentList '-NoProfile', '-Command', 'Start-Sleep 120' -PassThru
                Set-Content (Join-Path $folder 'slow.pid') "$($PID) $($child.Id)"
                Start-Sleep 120
            }

            Start-Sleep -Milliseconds $(if ($env:RECORDINGS_PACE) { [int]$env:RECORDINGS_PACE } else { 300 })
            if ($id -eq 'broken') {
                $failed++
                $results[$id] = [ordered]@{ status = 'failed'; message = 'The goal was not reached.'; finished = (Get-Date).ToString('o'); seconds = $null; path = $null }
                Write-Host "${id}: failed, The goal was not reached."
            }
            else {
                $kind = ($all | Where-Object { $_.id -eq $id }).kind
                $relative = "out/recordings/${kind}s/$id.mp4"
                New-Item -ItemType Directory -Force (Join-Path $root "out/recordings/${kind}s") | Out-Null
                Copy-Item (Join-Path $root 'fixtures/clip.mp4') (Join-Path $root $relative) -Force
                $results[$id] = [ordered]@{ status = 'passed'; message = ''; finished = (Get-Date).ToString('o'); seconds = 2; path = $relative }
                Write-Host "${id}: passed, 2 s, $relative"
            }

            $results | ConvertTo-Json -Depth 4 | Set-Content $resultsPath
        }

        exit ([int]($failed -gt 0))
        """;

    public RecordingsGame()
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, GameProfile.FileName), Launcher);
        Directory.CreateDirectory(Path.Combine(Root, "scripts"));
        File.WriteAllText(Path.Combine(Root, "scripts", "recordings.ps1"), Script);
        Directory.CreateDirectory(Path.Combine(Root, "src"));
        File.WriteAllText(Path.Combine(Root, "src", "Tips.cs"), "class Tips\n{\n    string[] Ids = [\"intro\", \n        \"fishing\"];\n}\n");
        TestClip.WriteTo(Path.Combine(Root, "fixtures", "clip.mp4"));
    }

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "super-launcher-recordings-" + Guid.NewGuid());

    public RepoPaths Paths => new(Root, GameProfile.Load(Root));

    public RecordingsProfile Profile => Paths.Profile.Recordings!;

    public string ResultsFile => Path.Combine(Root, "out", "recordings", "results.json");

    // Whether pwsh, which the real script runs with, is installed here.
    public static bool PwshAvailable => Platform.OnPath("pwsh");

    // The entries of the table, as a script's list would give them (nothing made yet).
    public static IReadOnlyList<RecordingEntry> Entries(params (string Id, string Kind, string Group, RecordingStatus Status)[] rows) =>
        [.. rows.Select(row => new RecordingEntry(row.Id, row.Kind, row.Group, row.Status, row.Status == RecordingStatus.Failed ? "It failed." : "", null, null, null))];

    public void Dispose()
    {
        // A cancelled run's game may still be going down; the folder goes when it lets go.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                Directory.Delete(Root, recursive: true);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(100);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
