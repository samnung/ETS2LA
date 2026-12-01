#!/bin/bash
# Start-up check: builds ETS2LA, runs it for a short while and checks that it
# stays up, finds the game and reports the overlay as unavailable.
# Prints PASS or FAIL with the reason. The app window opens while this runs.
set -uo pipefail
cd "$(dirname "$0")/.."

RUN_SECONDS=25
LOG="$(mktemp -t ets2la-smoke)"
# The app's own log file. The console output is coloured and wrapped at 80
# columns, so the checks below read this one instead.
APP_LOG="$HOME/Library/Application Support/ETS2LA/ets2la.log"

if pgrep -x ETS2LA >/dev/null; then
    echo "FAIL: ETS2LA is already running, close it first"
    exit 1
fi

if ! Mac/build.sh Debug > "$LOG.build" 2>&1; then
    echo "FAIL: build failed, see $LOG.build"
    exit 1
fi

# The app expects its output folder as the working directory.
(cd ETS2LA/bin/Debug/net10.0 && exec ./ETS2LA > "$LOG" 2>&1) &
APP_PID=$!

REASON=""
for _ in $(seq 1 "$RUN_SECONDS"); do
    sleep 1
    if ! kill -0 "$APP_PID" 2>/dev/null; then
        REASON="the app exited on its own"
        break
    fi
done

if [ -z "$REASON" ]; then
    kill "$APP_PID" 2>/dev/null
    for _ in 1 2 3 4 5; do
        kill -0 "$APP_PID" 2>/dev/null || break
        sleep 1
    done
    kill -9 "$APP_PID" 2>/dev/null
fi
wait "$APP_PID" 2>/dev/null

# Log lines can be translated, so match on the parts that never are.
if [ -z "$REASON" ] && grep -qE "fatal error|Unhandled exception" "$LOG" "$APP_LOG"; then
    REASON="the app reported a fatal error"
fi
if [ -z "$REASON" ] && ! grep -qE "Euro Truck Simulator 2.*1\.62.*steamapps/common/Euro Truck Simulator 2" "$APP_LOG"; then
    REASON="the app did not report finding Euro Truck Simulator 2 version 1.62"
fi
if [ -z "$REASON" ] && ! grep -q "The overlay is not available on macOS yet." "$APP_LOG"; then
    REASON="the app did not report the overlay as unavailable"
fi

if [ -n "$REASON" ]; then
    echo "FAIL: $REASON (console output: $LOG, app log: $APP_LOG)"
    exit 1
fi

rm -f "$LOG" "$LOG.build"
echo "PASS"
