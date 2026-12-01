#!/bin/bash
# Builds ETS2LA.app (signed, with .NET inside) and installs it.
#
#   Mac/app.sh               build, sign, check and install to /Applications
#   Mac/app.sh --uninstall   remove the installed app (your settings stay)
#
# The signing certificate is read from Mac/signing.local (one line: its SHA-1).
# That file is not in git: it names a certificate on this Mac.
set -euo pipefail
SELF="$(cd "$(dirname "$0")" && pwd)/$(basename "$0")"
cd "$(dirname "$SELF")/.."

APP_ID="local.ets2la.mac"
# Overridable so the checks in this folder can run against a scratch copy.
DEST="${ETS2LA_APP_DEST:-/Applications/ETS2LA.app}"
SIGNING_FILE="${ETS2LA_SIGNING_FILE:-Mac/signing.local}"
STAGE="Mac/.app-build"
APP="$STAGE/ETS2LA.app"

bundle_id() {
    /usr/bin/plutil -extract CFBundleIdentifier raw -o - "$1/Contents/Info.plist" 2>/dev/null || true
}

# The designated requirement is what macOS identifies the app by when it
# remembers permissions.
requirement() {
    /usr/bin/codesign -d -r- "$1" 2>/dev/null | sed -n 's/^designated => //p'
}

refuse_foreign_destination() {
    if [ -e "$DEST" ] && [ "$(bundle_id "$DEST")" != "$APP_ID" ]; then
        echo "$DEST is not this build of ETS2LA. Not touching it." >&2
        exit 1
    fi
}

refuse_while_running() {
    if pgrep -x ETS2LA >/dev/null; then
        echo "ETS2LA is running. Close it first." >&2
        exit 1
    fi
}

if [ "${1:-}" = "--uninstall" ]; then
    refuse_foreign_destination
    refuse_while_running
    if [ ! -e "$DEST" ]; then
        echo "ETS2LA.app is not installed at $DEST."
        exit 0
    fi
    rm -rf "$DEST"
    echo "Removed $DEST. Your settings and plugins in ~/Library/Application Support/ETS2LA are untouched."
    exit 0
fi

# --- Guards: nothing is built or touched before all of these pass. ---

IDENTITY=""
[ -f "$SIGNING_FILE" ] && IDENTITY="$(tr -d '[:space:]' < "$SIGNING_FILE")"
if [ -z "$IDENTITY" ]; then
    cat >&2 <<MSG
No signing certificate is set. macOS ties ETS2LA's permissions to its signature,
so the app has to be signed with the same certificate every time.
List yours with:   security find-identity -v -p codesigning
Then put the SHA-1 (the long hex number) of one of them, on one line, into Mac/signing.local
MSG
    exit 1
fi
if ! /usr/bin/security find-identity -v -p codesigning | grep -qi "^ *[0-9]*) $IDENTITY "; then
    echo "'$IDENTITY' (from $SIGNING_FILE) is not a valid signing identity in your keychain." >&2
    echo "List the valid ones with:   security find-identity -v -p codesigning" >&2
    exit 1
fi
refuse_foreign_destination
refuse_while_running

# The UI project's build calls bun. Use it from PATH, otherwise borrow it from nix.
if ! command -v bun >/dev/null 2>&1; then
    if ! command -v nix >/dev/null 2>&1; then
        echo "bun is not installed and nix is not available to provide it." >&2
        exit 1
    fi
    exec nix shell nixpkgs#bun --command "$SELF" "$@"
fi

# --- Build ---

Mac/build.sh Release

rm -rf "$STAGE"
mkdir -p "$STAGE"
dotnet publish ETS2LA/ETS2LA.csproj -c Release -r osx-arm64 --self-contained true -o "$STAGE/publish"
# Same as upstream's publish.sh: these two are not part of the publish output.
cp -R Assets "$STAGE/publish/"
cp -R ETS2LA.UI/wwwroot "$STAGE/publish/"

# --- Assemble ---

# The same version rule as ETS2LA/ETS2LA.csproj: upstream commits only.
BUILD="$(git rev-list --count "$(git merge-base HEAD origin/main)")"
VERSION="$(date +%Y).$((10#$(date +%m))).$BUILD"

mkdir -p "$APP/Contents/Resources"
/usr/bin/ditto "$STAGE/publish" "$APP/Contents/MacOS"
# Data folders live in Resources, with a link from beside the executable where
# the app looks for them. Left beside the executable, macOS's signing takes
# folders such as Assets/SDKs/1.62 for nested bundles and refuses the app.
for folder in Assets wwwroot Localization; do
    if [ -d "$APP/Contents/MacOS/$folder" ]; then
        mv "$APP/Contents/MacOS/$folder" "$APP/Contents/Resources/$folder"
        ln -s "../Resources/$folder" "$APP/Contents/MacOS/$folder"
    fi
done
sed -e "s/@VERSION@/$VERSION/" -e "s/@BUILD@/$BUILD/" Mac/app/Info.plist.in > "$APP/Contents/Info.plist"
/usr/bin/plutil -lint "$APP/Contents/Info.plist" >/dev/null

ICONSET="$STAGE/ETS2LA.iconset"
mkdir -p "$ICONSET"
/usr/bin/sips -s format png ETS2LA.UI/wwwroot/favicon.ico --out "$STAGE/icon-256.png" >/dev/null
icon() { /usr/bin/sips -z "$1" "$1" "$STAGE/icon-256.png" --out "$ICONSET/$2" >/dev/null; }
icon 16 icon_16x16.png
icon 32 icon_16x16@2x.png
icon 32 icon_32x32.png
icon 64 icon_32x32@2x.png
icon 128 icon_128x128.png
icon 256 icon_128x128@2x.png
icon 256 icon_256x256.png
/usr/bin/iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/ETS2LA.icns"

# --- Sign ---

# Everything beside the executable counts as code to macOS, so every file gets
# signed, then the app as a whole. No hardened runtime: that is only needed to
# distribute the app, and it would need extra entitlements for .NET.
echo "Signing..."
SIGN_LOG="$STAGE/sign.log"
# Everything except the app's own executable first: signing that one seals the
# whole app, so it has to come last and is done by signing the app itself.
# The game plugins in Assets are programs too, so they are signed as well.
if ! { find "$APP/Contents/MacOS" -type f ! -path "$APP/Contents/MacOS/ETS2LA" -print0;
       find "$APP/Contents/Resources" -type f -name "*.dylib" -print0; } \
    | xargs -0 -n 40 /usr/bin/codesign --force --timestamp=none --sign "$IDENTITY" > "$SIGN_LOG" 2>&1; then
    grep -v ": replacing existing signature$" "$SIGN_LOG" | tail -20 >&2
    echo "Signing failed, see $SIGN_LOG" >&2
    exit 1
fi
/usr/bin/codesign --force --timestamp=none --sign "$IDENTITY" "$APP"

# --- Check ---

ETS2LA_SIGNING_FILE="$SIGNING_FILE" Mac/app-check.sh "$APP"

# --- Install ---

if [ -e "$DEST" ] && [ "$(requirement "$DEST")" != "$(requirement "$APP")" ]; then
    echo "macOS will ask for ETS2LA's permissions again: the app's signature identity changed."
fi

# Again, right before replacing: the build above takes a while, and an app
# opened in the meantime would have its files replaced under it.
refuse_while_running

OLD=""
if [ -e "$DEST" ]; then
    OLD="$(dirname "$DEST")/.ETS2LA-previous-$$.app"
    if ! mv "$DEST" "$OLD" 2>/dev/null; then
        echo "macOS did not allow replacing $DEST." >&2
        echo "Allow your terminal under System Settings > Privacy & Security > App Management, then run this again." >&2
        exit 1
    fi
fi
if ! /usr/bin/ditto "$APP" "$DEST"; then
    rm -rf "$DEST"
    [ -n "$OLD" ] && mv "$OLD" "$DEST"
    echo "Could not copy the app to $DEST. The previous app, if any, was put back." >&2
    exit 1
fi
[ -n "$OLD" ] && rm -rf "$OLD"

echo "Installed ETS2LA $VERSION at $DEST"
