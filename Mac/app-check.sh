#!/bin/bash
# Checks a built ETS2LA.app. Prints PASS, or FAIL with the reason.
#
#   Mac/app-check.sh <path to ETS2LA.app>            what is inside, and its signature
#   Mac/app-check.sh --launch <path to ETS2LA.app>   the same, then starts it three times:
#                                                    normally; with the overlay shown over
#                                                    ETS2LA's own window (this one brings
#                                                    ETS2LA to the front); and with an empty
#                                                    home folder
#
# The start checks open the app window, start a new log file and need ETS2LA
# to be closed.
set -uo pipefail
cd "$(dirname "$0")/.."

LAUNCH=0
if [ "${1:-}" = "--launch" ]; then LAUNCH=1; shift; fi
APP="${1:-}"
if [ -z "$APP" ] || [ ! -d "$APP" ]; then
    echo "Usage: Mac/app-check.sh [--launch] <path to ETS2LA.app>" >&2
    exit 2
fi
APP="$(cd "$APP" && pwd)"

SIGNING_FILE="${ETS2LA_SIGNING_FILE:-Mac/signing.local}"
# The modified macOS build must never report here (see Mac/smoke.sh).
# (Overridable only to prove that the check can fail.)
FORBIDDEN_HOST="${SMOKE_FORBIDDEN_HOST:-otel.ets2la.com}"
GAME_FOUND='Euro Truck Simulator 2.*1\.62.*steamapps/common/Euro Truck Simulator 2'

fail() { echo "FAIL: $1"; exit 1; }

plist() { /usr/bin/plutil -extract "$1" raw -o - "$APP/Contents/Info.plist" 2>/dev/null; }

# --- What is inside ---

[ "$(plist CFBundleIdentifier)" = "local.ets2la.mac" ] || fail "bundle identifier is '$(plist CFBundleIdentifier)', expected local.ets2la.mac"
[ "$(plist CFBundleExecutable)" = "ETS2LA" ] || fail "bundle executable is '$(plist CFBundleExecutable)', expected ETS2LA"
[ "$(plist LSMinimumSystemVersion)" = "13.0" ] || fail "minimum macOS is '$(plist LSMinimumSystemVersion)', expected 13.0"
[[ "$(plist CFBundleShortVersionString)" =~ ^[0-9]{4}\.[0-9]{1,2}\.[0-9]+$ ]] || fail "version '$(plist CFBundleShortVersionString)' is not <year>.<month>.<count>"
[[ "$(plist CFBundleVersion)" =~ ^[0-9]+$ ]] || fail "build number '$(plist CFBundleVersion)' is not a number"

EXECUTABLE="$APP/Contents/MacOS/ETS2LA"
[ -x "$EXECUTABLE" ] || fail "the executable is missing"
/usr/bin/file -b "$EXECUTABLE" | grep -q "Mach-O 64-bit executable arm64" || fail "the executable is not an Apple Silicon program"

[ -f "$APP/Contents/MacOS/libcoreclr.dylib" ] || fail "the .NET runtime is not inside the app (libcoreclr.dylib is missing)"
[ -f "$APP/Contents/MacOS/wwwroot/index.html" ] || fail "the web interface is not inside the app (wwwroot/index.html)"
[ -f "$APP/Contents/MacOS/Assets/SDKs/1.62/Mac/libscs-telemetry.dylib" ] || fail "the Mac game plugins are not inside the app (Assets/SDKs/1.62/Mac)"
[ -f "$APP/Contents/Resources/ETS2LA.icns" ] || fail "the app icon is missing"

# --- Signature ---

VERIFY="$(/usr/bin/codesign --verify --deep --strict "$APP" 2>&1)" || fail "the signature does not verify: $(echo "$VERIFY" | head -2 | tr '\n' ' ')"

EXPECTED="$(tr -d '[:space:]' < "$SIGNING_FILE" 2>/dev/null | tr 'a-f' 'A-F')"
[ -n "$EXPECTED" ] || fail "no signing certificate is set in $SIGNING_FILE"
CERTS="$(mktemp -d -t ets2la-certs)"
(cd "$CERTS" && /usr/bin/codesign -d --extract-certificates=cert "$APP" 2>/dev/null)
ACTUAL=""
[ -f "$CERTS/cert0" ] && ACTUAL="$(/usr/bin/shasum -a 1 "$CERTS/cert0" | cut -d' ' -f1 | tr 'a-f' 'A-F')"
rm -rf "$CERTS"
[ "$ACTUAL" = "$EXPECTED" ] || fail "the app is not signed with the certificate from $SIGNING_FILE"

# --- No telemetry address ---

# .NET stores text as UTF-16, so look for the address in that form (and plain, to be safe).
CONTAINING="$(NEEDLE="$FORBIDDEN_HOST" perl -MEncode -0777 -ne '
    BEGIN { $wide = encode("UTF-16LE", $ENV{NEEDLE}); }
    print "$ARGV\n" if index($_, $wide) >= 0 || index($_, $ENV{NEEDLE}) >= 0;
' "$APP"/Contents/MacOS/ETS2LA*.dll)"
[ -z "$CONTAINING" ] || fail "the app contains the address $FORBIDDEN_HOST in: $(echo "$CONTAINING" | xargs -n1 basename | tr '\n' ' ')"

if [ "$LAUNCH" = 0 ]; then
    echo "PASS"
    exit 0
fi

# --- Start checks ---

if pgrep -x ETS2LA >/dev/null; then
    fail "ETS2LA is already running, close it first"
fi

# Starts the app through LaunchServices, like Finder does: no shell environment.
# $1 = seconds to let it run, further arguments go to `open`. Sets PID.
start_app() {
    local seconds="$1"; shift
    /usr/bin/open -n "$@" "$APP" || return 1
    sleep "$seconds"
    PID="$(pgrep -x ETS2LA | head -1)"
    [ -n "$PID" ]
}

# Asks the app to end and waits for it. Returns 1 when it is still there after 10 s.
stop_app() {
    kill -TERM "$PID" 2>/dev/null
    for _ in $(seq 1 20); do
        pgrep -x ETS2LA >/dev/null || return 0
        sleep 0.5
    done
    pkill -KILL -x ETS2LA
    return 1
}

# 1. A normal start.
APP_LOG="$HOME/Library/Application Support/ETS2LA/ets2la.log"
start_app 25 || fail "the app did not stay up when started without a shell environment"
REASON=""
grep -qE "fatal error|Unhandled exception" "$APP_LOG" 2>/dev/null && REASON="the app logged a fatal error (see $APP_LOG)"
[ -z "$REASON" ] && ! grep -qE "$GAME_FOUND" "$APP_LOG" 2>/dev/null && REASON="the app did not find the game (see $APP_LOG)"
# The overlay draws one frame into a hidden window when it starts, then says this.
[ -z "$REASON" ] && ! grep -q "The overlay is ready." "$APP_LOG" 2>/dev/null && REASON="the overlay did not start (see $APP_LOG)"
stop_app || REASON="${REASON:-the app did not end within 10 seconds of being asked to}"
# Ending the app any other way than by closing its window must still let go of
# the truck's controls, or the game would keep the last steering value.
[ -z "$REASON" ] && ! grep -q "Controls released." "$APP_LOG" 2>/dev/null && REASON="the app did not release the controls when it was asked to end (see $APP_LOG)"
[ -z "$REASON" ] || fail "$REASON"

# 2. An ordinary quit, the way the Dock and logging out do it: this goes through
# AppKit, not through a signal, and must run ETS2LA's shutdown as well.
#
# The overlay only shows over the game, which is not running here. For this
# start it is told to follow ETS2LA's own window instead, so that putting it on
# screen, drawing into it, and quitting while it draws are all checked too.
start_app 20 --env ETS2LA_OVERLAY_FOLLOW=ETS2LA || fail "the app did not stay up on its second start"
# The overlay shows only while what it follows is the front app, and whoever
# is at the computer may have clicked elsewhere since the app started. So
# ETS2LA is brought to the front here, and then given time to notice (it looks
# once a second, reports visibility two seconds later, and its log is written
# every few seconds).
/usr/bin/osascript -e 'tell application id "local.ets2la.mac" to activate' >/dev/null 2>&1 || true
OVERLAY_REASON="the overlay did not show over the window it was told to follow (see $APP_LOG). ETS2LA has to stay the front app while this check runs."
for _ in $(seq 1 30); do
    if grep -qF "The overlay is showing over the game (" "$APP_LOG" 2>/dev/null; then
        OVERLAY_REASON="macOS did not report the overlay as visible (see $APP_LOG)"
        if grep -qF "The overlay is visible to macOS: yes." "$APP_LOG" 2>/dev/null; then
            OVERLAY_REASON=""
            break
        fi
    fi
    sleep 0.5
done
QUIT_ERROR="$(/usr/bin/osascript -e 'with timeout of 15 seconds' -e 'tell application id "local.ets2la.mac" to quit' -e 'end timeout' 2>&1)" || true
for _ in $(seq 1 20); do
    pgrep -x ETS2LA >/dev/null || break
    sleep 0.5
done
if pgrep -x ETS2LA >/dev/null; then
    stop_app
    fail "the app did not quit when asked to in the ordinary way (${QUIT_ERROR:-no error reported}). If macOS asked whether your terminal may control ETS2LA, allow it and run this again."
fi
grep -q "Controls released." "$APP_LOG" 2>/dev/null || fail "the app did not release the controls on an ordinary quit (see $APP_LOG)"
# Nothing can be the front app while the screen is locked.
if [ -n "$OVERLAY_REASON" ] && /usr/bin/lsappinfo info -only name "$(/usr/bin/lsappinfo front)" 2>/dev/null | grep -q '"loginwindow"'; then
    OVERLAY_REASON="the screen is locked, so the overlay could not be shown. Unlock it and run this again."
fi
[ -z "$OVERLAY_REASON" ] || fail "$OVERLAY_REASON"
# Panels keep their place between runs only if the overlay can write its layout
# file. Its default place is the working directory, which an app started from
# Finder cannot write to.
[ -s "$HOME/Library/Application Support/ETS2LA/imgui.ini" ] || fail "the overlay did not save where its panels are ($HOME/Library/Application Support/ETS2LA/imgui.ini is missing or empty)"

# 3. A start with an empty home folder: no settings, no plugins, no log folder yet.
EMPTY_HOME="$(mktemp -d -t ets2la-empty-home)"
# Every real account has these; without them .NET does not know where application data goes.
mkdir -p "$EMPTY_HOME/Library/Application Support" "$EMPTY_HOME/Library/Caches" "$EMPTY_HOME/Library/Preferences"
# Both variables are needed: .NET asks macOS for the user's folders, and macOS
# only looks elsewhere when CFFIXED_USER_HOME says so.
start_app 20 --env "HOME=$EMPTY_HOME" --env "CFFIXED_USER_HOME=$EMPTY_HOME"
ALIVE=$?
stop_app
[ "$ALIVE" = 0 ] || { rm -rf "$EMPTY_HOME"; fail "the app did not stay up with an empty home folder"; }
if [ ! -f "$EMPTY_HOME/Library/Application Support/ETS2LA/ets2la.log" ]; then
    rm -rf "$EMPTY_HOME"
    fail "the app did not create its data folder in an empty home folder"
fi
rm -rf "$EMPTY_HOME"

echo "PASS"
