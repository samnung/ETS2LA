#!/bin/bash
# Builds ETS2LA on macOS. Usage: Mac/build.sh [Debug|Release]
set -euo pipefail
cd "$(dirname "$0")/.."

# The UI project's build calls bun. Use it from PATH, otherwise borrow it from nix.
if ! command -v bun >/dev/null 2>&1; then
    if ! command -v nix >/dev/null 2>&1; then
        echo "bun is not installed and nix is not available to provide it." >&2
        exit 1
    fi
    exec nix shell nixpkgs#bun --command "$0" "$@"
fi

CONFIG="${1:-Debug}"

dotnet restore ETS2LA.Mac.slnf
dotnet tool restore
dotnet build ETS2LA.Mac.slnf -c "$CONFIG" --no-restore
