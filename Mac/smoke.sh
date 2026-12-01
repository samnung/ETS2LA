#!/bin/bash
# Start-up check: builds ETS2LA, runs it for a short while and checks that it
# stays up, finds the game and starts the overlay. Also checks
# that the build does not contain the address of ETS2LA's telemetry server.
# Prints PASS or FAIL with the reason. The app window opens while this runs.
set -uo pipefail
cd "$(dirname "$0")/.."

RUN_SECONDS=25
LOG="$(mktemp -t ets2la-smoke)"
# The app's own log file. The console output is coloured and wrapped at 80
# columns, so the checks below read this one instead.
APP_LOG="$HOME/Library/Application Support/ETS2LA/ets2la.log"
# The modified macOS build must never report here. Watching the app's
# connections cannot prove that: this server and the plugin server share the
# same addresses. So we check the address is not compiled into the build at all.
# (Overridable only to prove that the check can fail.)
FORBIDDEN_HOST="${SMOKE_FORBIDDEN_HOST:-otel.ets2la.com}"

if pgrep -x ETS2LA >/dev/null; then
    echo "FAIL: ETS2LA is already running, close it first"
    exit 1
fi

if ! Mac/build.sh Debug > "$LOG.build" 2>&1; then
    echo "FAIL: build failed, see $LOG.build"
    exit 1
fi

# .NET stores text as UTF-16, so look for the address in that form (and plain, to be safe).
CONTAINING="$(NEEDLE="$FORBIDDEN_HOST" perl -MEncode -0777 -ne '
    BEGIN { $wide = encode("UTF-16LE", $ENV{NEEDLE}); }
    print "$ARGV\n" if index($_, $wide) >= 0 || index($_, $ENV{NEEDLE}) >= 0;
' ETS2LA/bin/Debug/net10.0/ETS2LA*.dll)"
if [ -n "$CONTAINING" ]; then
    echo "FAIL: the build contains the address $FORBIDDEN_HOST in: $(echo "$CONTAINING" | xargs -n1 basename | tr '\n' ' ')"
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
# The overlay draws one frame into a hidden window when it starts; this line
# follows it. The overlay itself only shows while the game is in front.
if [ -z "$REASON" ] && ! grep -q "The overlay is ready." "$APP_LOG"; then
    REASON="the overlay did not start"
fi

if [ -n "$REASON" ]; then
    echo "FAIL: $REASON (console output: $LOG, app log: $APP_LOG)"
    exit 1
fi

rm -f "$LOG" "$LOG.build"
echo "PASS"
