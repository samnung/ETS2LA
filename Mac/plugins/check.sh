#!/bin/bash
# Checks a folder of macOS game plugins without starting the game.
#
# Usage: Mac/plugins/check.sh <folder>      e.g. Mac/plugins/check.sh Assets/SDKs/1.62/Mac
set -uo pipefail

FOLDER="${1:?usage: Mac/plugins/check.sh <folder>}"

# The plugins replace their shared memory when they are loaded. With the game
# running and the plugins installed, loading them here would cut ETS2LA off from
# the game until the game is restarted.
if pgrep -x eurotrucks2 >/dev/null || pgrep -x amtrucks >/dev/null; then
    echo "The game is running. Close it first." >&2
    exit 1
fi
HERE="$(cd "$(dirname "$0")" && pwd)"
HOST="$HERE/.build/host"
FAILED=0

pass() { echo "  ok    $1"; }
fail() { echo "  FAIL  $1"; FAILED=1; }

# Starts the host for one plugin and waits for it to report the init result.
# Leaves the host running, its pid in HOST_PID and the result line in INIT_LINE.
start_host() {
    local kind="$1" dylib="$2" log
    log="$(mktemp)"
    # The host shuts the plugin down when its stdin closes, so give it one that stays open.
    "$HOST" "$kind" "$dylib" < <(sleep 60) > "$log" 2>&1 &
    HOST_PID=$!
    INIT_LINE=""
    for _ in $(seq 1 50); do
        INIT_LINE="$(grep -m1 '^init=' "$log" 2>/dev/null || true)"
        [ -n "$INIT_LINE" ] && break
        sleep 0.1
    done
    [ -n "$INIT_LINE" ] || INIT_LINE="no init line: $(head -3 "$log" | tr '\n' ' ')"
    rm -f "$log"
}

# Kills the host so it cannot clean up, like a crashed game.
crash_host() {
    kill -9 "$HOST_PID" 2>/dev/null
    wait "$HOST_PID" 2>/dev/null
}

# Lets the host shut the plugin down properly, which removes its shared memory.
# Otherwise ETS2LA would find the leftover memory and think the game is running.
stop_host() {
    kill -TERM "$HOST_PID" 2>/dev/null
    wait "$HOST_PID" 2>/dev/null
}

check_plugin() {
    local kind="$1" file="$2" init_symbol="$3" shutdown_symbol="$4"
    local dylib="$FOLDER/$file"

    echo "$file"
    if [ ! -f "$dylib" ]; then
        fail "file is missing"
        return
    fi

    if file "$dylib" | grep -q "Mach-O 64-bit dynamically linked shared library x86_64"; then
        pass "x86_64 dylib"
    else
        fail "not an x86_64 dylib: $(file -b "$dylib")"
    fi

    local symbols
    symbols="$(nm -gU "$dylib")"
    if echo "$symbols" | grep -q " _$init_symbol\$" && echo "$symbols" | grep -q " _$shutdown_symbol\$"; then
        pass "exports $init_symbol and $shutdown_symbol"
    else
        fail "does not export $init_symbol and $shutdown_symbol"
    fi

    local foreign
    foreign="$(otool -L "$dylib" | tail -n +2 | awk '{print $1}' | grep -v "^@rpath/$file\$" | grep -vE '^(/usr/lib/|/System/)' || true)"
    if [ -z "$foreign" ]; then
        pass "links only against system libraries"
    else
        fail "links against: $foreign"
    fi

    if [ ! -x "$HOST" ]; then
        fail "host is not built, run Mac/plugins/build.sh"
        return
    fi

    start_host "$kind" "$dylib"
    if [ "$INIT_LINE" = "init=0" ]; then
        pass "initialises in the host"
    else
        fail "host reported: $INIT_LINE"
    fi

    # Leave the plugin's shared memory behind, like a crashed game, and try again.
    crash_host

    start_host "$kind" "$dylib"
    if [ "$INIT_LINE" = "init=0" ]; then
        pass "initialises again after an unclean exit"
    else
        fail "after an unclean exit the host reported: $INIT_LINE"
    fi
    stop_host
}

if [ ! -d "$FOLDER" ]; then
    echo "FAIL  $FOLDER does not exist"
    exit 1
fi

check_plugin telemetry libscs-telemetry.dylib scs_telemetry_init scs_telemetry_shutdown
check_plugin input libscs_sdk_controller.dylib scs_input_init scs_input_shutdown

echo "other files"
VERSION="$(basename "$(dirname "$FOLDER")")"
[ -f "$FOLDER/ets2la_$VERSION" ] && pass "ets2la_$VERSION" || fail "ets2la_$VERSION is missing"
[ -f "$FOLDER/sources.txt" ] && pass "sources.txt" || fail "sources.txt is missing"

if [ "$FAILED" -ne 0 ]; then
    echo "FAILED"
    exit 1
fi
echo "ALL CHECKS PASSED"
