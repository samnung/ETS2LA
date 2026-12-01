#!/bin/bash
# Builds the game-side plugins (telemetry and controller) for macOS and puts
# them where ETS2LA's SDK installer looks for them.
#
# Usage: Mac/plugins/build.sh <game version>      e.g. Mac/plugins/build.sh 1.62
#
# The game is an x86_64 binary, so the plugins are built for x86_64 too.
set -euo pipefail

VERSION="${1:?usage: Mac/plugins/build.sh <game version>, for example 1.62}"

# The plugins replace their shared memory when they are loaded. With the game
# running and the plugins installed, the checks at the end of this script would cut ETS2LA off from
# the game until the game is restarted.
if pgrep -x eurotrucks2 >/dev/null || pgrep -x amtrucks >/dev/null; then
    echo "The game is running. Close it first." >&2
    exit 1
fi

HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
SRC="$HERE/.src"
BUILD="$HERE/.build"
OUT="$ROOT/Assets/SDKs/$VERSION/Mac"

TELEMETRY_REPO="https://github.com/truckermudgeon/scs-sdk-plugin"
TELEMETRY_COMMIT="c8910d6e9a5ca0c2fa018942054263292cab19a4"
CONTROLLER_REPO="https://github.com/ETS2LA/scs-sdk-controller"
CONTROLLER_COMMIT="27a7b0a6290b8d08be9bf1bea2de43dcf25d10e6" # branch: legacy

# Apple's own compilers, named explicitly so nothing from nix or Homebrew gets linked in.
CMAKE_ARGS=(
    -DCMAKE_BUILD_TYPE=Release
    -DCMAKE_OSX_ARCHITECTURES=x86_64
    -DCMAKE_OSX_DEPLOYMENT_TARGET=11.0
    -DCMAKE_C_COMPILER=/usr/bin/clang
    -DCMAKE_CXX_COMPILER=/usr/bin/clang++
)

# Checks out one exact commit of a repository and applies our patch on top.
fetch() {
    local name="$1" repo="$2" commit="$3"
    local dir="$SRC/$name"

    if [ ! -d "$dir/.git" ]; then
        mkdir -p "$dir"
        git -C "$dir" init -q
        git -C "$dir" remote add origin "$repo"
    fi
    # These are other people's repositories. Nothing from this fork may be pushed to them.
    git -C "$dir" remote set-url --push origin DISABLED

    git -C "$dir" fetch -q --depth 1 origin "$commit"
    git -C "$dir" checkout -q --force --detach FETCH_HEAD
    git -C "$dir" clean -q -fdx
    git -C "$dir" apply "$HERE/patches/$name.patch"
}

build() {
    local name="$1"
    rm -rf "$BUILD/$name"
    cmake -S "$SRC/$name" -B "$BUILD/$name" "${CMAKE_ARGS[@]}" > "$BUILD/$name.configure.log" 2>&1 \
        || { cat "$BUILD/$name.configure.log"; exit 1; }
    cmake --build "$BUILD/$name" --config Release > "$BUILD/$name.build.log" 2>&1 \
        || { cat "$BUILD/$name.build.log"; exit 1; }
}

mkdir -p "$SRC" "$BUILD" "$OUT"

fetch scs-telemetry "$TELEMETRY_REPO" "$TELEMETRY_COMMIT"
fetch scs-sdk-controller "$CONTROLLER_REPO" "$CONTROLLER_COMMIT"

build scs-telemetry
build scs-sdk-controller

cp "$(find "$BUILD/scs-telemetry" -name 'libscs-telemetry.dylib' | head -1)" "$OUT/libscs-telemetry.dylib"
cp "$(find "$BUILD/scs-sdk-controller" -name 'libscs_sdk_controller.dylib' | head -1)" "$OUT/libscs_sdk_controller.dylib"

# The host loads the plugins without the game, see check.sh.
/usr/bin/clang++ -arch x86_64 -std=c++17 -O1 \
    -I "$SRC/scs-telemetry/scs_sdk/include" \
    -o "$BUILD/host" "$HERE/host.cpp"

printf 'This file is used by ETS2LA to detect the installed SDK version. Please do not remove it.' > "$OUT/ets2la_$VERSION"

cat > "$OUT/sources.txt" <<SOURCES
Built locally for macOS (x86_64) with Mac/plugins/build.sh. These are not official ETS2LA builds.
The patches applied on top of each commit are in Mac/plugins/patches.

libscs_sdk_controller.dylib - $CONTROLLER_REPO (branch legacy, commit $CONTROLLER_COMMIT)
Plugin developed by mimi89999, will interface with the game to send input data with no virtual controller.

libscs-telemetry.dylib - $TELEMETRY_REPO (commit $TELEMETRY_COMMIT, forked from https://github.com/RenCloud/scs-sdk-plugin)
Plugin developed by truckermudgeon (credit to original author RenCloud), provides data from the game to the app. (stuff like speed, location etc...)
SOURCES

"$HERE/check.sh" "$OUT"
