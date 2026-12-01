#!/bin/bash
# Builds ETS2LA on macOS. Usage: Mac/build.sh [Debug|Release]
set -euo pipefail
# Remember where this script is before changing folder, it may have been called
# by a relative path and has to find itself again below.
SELF="$(cd "$(dirname "$0")" && pwd)/$(basename "$0")"
cd "$(dirname "$SELF")/.."

# The UI project's build calls bun. Use it from PATH, otherwise borrow it from nix.
if ! command -v bun >/dev/null 2>&1; then
    if ! command -v nix >/dev/null 2>&1; then
        echo "bun is not installed and nix is not available to provide it." >&2
        exit 1
    fi
    exec nix shell nixpkgs#bun --command "$SELF" "$@"
fi

CONFIG="${1:-Debug}"

dotnet restore ETS2LA.Mac.slnf
dotnet tool restore
dotnet build ETS2LA.Mac.slnf -c "$CONFIG" --no-restore
