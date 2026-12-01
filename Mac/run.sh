#!/bin/bash
# Builds and runs ETS2LA on macOS. Arguments are passed to the app.
set -euo pipefail
cd "$(dirname "$0")/.."

Mac/build.sh Debug

# The app expects its output folder as the working directory.
cd ETS2LA/bin/Debug/net10.0
exec ./ETS2LA "$@"
