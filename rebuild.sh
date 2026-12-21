#!/bin/sh
# Builds the launcher into a game's own bin/launcher folder and restarts that game's launcher. The Linux and macOS
# version of rebuild.ps1.
#   ../launcher/rebuild.sh <game root>
set -e
if [ -z "$1" ]; then
    echo "usage: rebuild.sh <game root>" >&2
    exit 2
fi

game=$(cd "$1" && pwd)
artifacts="$game/bin/launcher"
exe="$artifacts/bin/Super.Launcher/debug/Super.Launcher"
project="$(cd "$(dirname "$0")" && pwd)/Super.Launcher.csproj"

# Only this game's copy: another game's launcher runs from its own folder.
running() { ps -A -o pid= -o args= | awk -v exe="$exe" '{ pid = $1; sub(/^ *[0-9]+ /, "") } index($0, exe) == 1 { print pid }'; }
pids=$(running)
if [ -n "$pids" ]; then
    kill $pids
    while [ -n "$(running)" ]; do sleep 0.2; done
fi

dotnet build "$project" --artifacts-path "$artifacts"

cd "$game"
nohup "$exe" "$game" >/dev/null 2>&1 &
