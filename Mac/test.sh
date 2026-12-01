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

# The helper that plays the game's role in the shared-memory tests.
# Built for x86_64 so it runs under Rosetta, like the game and its plugins.
clang -arch x86_64 -O1 -o Mac/Tests/native/shm_writer Mac/Tests/native/shm_writer.c
export SHM_WRITER="$PWD/Mac/Tests/native/shm_writer"

dotnet tool restore
dotnet test Mac/Tests "$@"
