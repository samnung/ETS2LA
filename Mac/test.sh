#!/bin/bash
# Runs the Mac test suite. Arguments are passed to `dotnet test`.
# Must not run while the game is running: the tests create and remove the
# same shared-memory names the game plugins use.
set -euo pipefail
cd "$(dirname "$0")/.."

if pgrep -x eurotrucks2 >/dev/null || pgrep -x amtrucks >/dev/null; then
    echo "The game is running. Close it before running the tests." >&2
    exit 1
fi

dotnet tool restore
dotnet test Mac/Tests "$@"
