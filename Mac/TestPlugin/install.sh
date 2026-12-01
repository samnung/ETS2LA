#!/bin/bash
# Builds the Mac Output Test plugin and puts it into ETS2LA's plugin folder.
# Usage: Mac/TestPlugin/install.sh            build and install
#        Mac/TestPlugin/install.sh --remove   remove it again
# Restart ETS2LA afterwards.
set -euo pipefail
cd "$(dirname "$0")/../.."

PLUGINS="$HOME/Library/Application Support/ETS2LA/Plugins"

if [ "${1:-}" = "--remove" ]; then
    rm -f "$PLUGINS/MacOutputTest.dll" "$PLUGINS/MacOutputTest.pdb"
    echo "Removed Mac Output Test from $PLUGINS"
    exit 0
fi

dotnet tool restore
dotnet build Mac/TestPlugin/MacOutputTest.csproj -c Debug

mkdir -p "$PLUGINS"
cp Mac/TestPlugin/bin/Debug/net10.0/MacOutputTest.dll "$PLUGINS/"
echo "Installed Mac Output Test into $PLUGINS"
