#!/bin/bash
# Runs the Mac test suite. Arguments are passed to `dotnet test`.
# Must not run while the game is running: the tests create and remove the
# same shared-memory names the game plugins use.
# Must not run while ETS2LA is running either: the tests start a new log file
# in the folder the app is logging to, and use the same controller memory.
set -euo pipefail
cd "$(dirname "$0")/.."

if pgrep -x ETS2LA >/dev/null; then
    echo "ETS2LA is running. Close it before running the tests." >&2
    exit 1
fi

if pgrep -x eurotrucks2 >/dev/null || pgrep -x amtrucks >/dev/null; then
    echo "The game is running. Close it before running the tests." >&2
    exit 1
fi

# The helper that plays the game's role in the shared-memory tests.
# Built for x86_64 so it runs under Rosetta, like the game and its plugins.
clang -arch x86_64 -O1 -o Mac/Tests/native/shm_writer Mac/Tests/native/shm_writer.c
export SHM_WRITER="$PWD/Mac/Tests/native/shm_writer"

# The real controller plugin in its stand-in host, if Mac/plugins/build.sh has been run.
if [ -x Mac/plugins/.build/host ] && [ -f Mac/plugins/.build/scs-sdk-controller/libscs_sdk_controller.dylib ]; then
    export SCS_HOST="$PWD/Mac/plugins/.build/host"
    export SCS_CONTROLLER_DYLIB="$PWD/Mac/plugins/.build/scs-sdk-controller/libscs_sdk_controller.dylib"
fi

dotnet tool restore
dotnet test Mac/Tests "$@"
