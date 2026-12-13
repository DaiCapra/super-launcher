# Builds the launcher into a game's own bin\launcher folder and restarts that game's launcher. Each game runs its own
# copy, so a build never waits on another game's open launcher.
#   pwsh ..\launcher\rebuild.ps1 <game root>
param([Parameter(Mandatory)][string]$Game)
$ErrorActionPreference = 'Stop'

$Game = (Resolve-Path $Game).Path
$artifacts = Join-Path $Game 'bin\launcher'
$exe = Join-Path $artifacts 'bin\Super.Launcher\debug\Super.Launcher.exe'
$project = Join-Path $PSScriptRoot 'Super.Launcher.csproj'

# Only this game's copy: another game's launcher runs from its own folder.
$running = Get-Process Super.Launcher -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($running) {
    $running | Stop-Process -Force
    $running | Wait-Process
}

dotnet build $project --artifacts-path $artifacts
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

# The launcher makes "<Name> Launcher.lnk" on start when it's missing. Drop one that points at another copy.
$shell = New-Object -ComObject WScript.Shell
Get-ChildItem $Game -Filter '* Launcher.lnk' |
    Where-Object { $shell.CreateShortcut($_.FullName).TargetPath -ne $exe } |
    Remove-Item

Start-Process $exe -ArgumentList "`"$Game`"" -WorkingDirectory $Game
