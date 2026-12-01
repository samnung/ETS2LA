# ETS2LA on macOS (unofficial fork)

This folder holds everything that is specific to running ETS2LA on a Mac.

**This is an unofficial fork.** The ETS2LA project does not accept
agent-written changes, and much of this was written with an AI agent. **Never
open a pull request or issue upstream from it.** The branch lives in the
owner's own fork (`samnung/ETS2LA`, remote `fork`) and nowhere else: only the
`macos-support` branch is pushed there, never `main`, because pushes to `main`
start the release workflows. The upstream remote's push address is set to
`DISABLED`, a `pre-push` hook refuses every push that does not go to the fork,
and the plugin sources fetched by `Mac/plugins/build.sh` and the TruckLib
submodule have their push addresses disabled too. Those settings live inside
`.git` and do not travel with a copy of the repository: set them up again if
you clone it anywhere else.
The ETS2LA team does not support this build, so please don't ask them for help
with it either.

## What works

The app itself and the two game plugins that use the official SCS SDK. See
`Mac/stage-one-results.md` for how each point was checked.

- ETS2LA builds and runs natively on Apple Silicon, as a normal Mac app
  (`/Applications/ETS2LA.app`) with a system window frame and menu bar, or
  straight from the build folder.
- It finds Euro Truck Simulator 2 in your Steam library. (American Truck
  Simulator is wired up the same way but has never been tried.)
- It installs the telemetry and controller plugins into the game.
- It reads live telemetry and map data, and can steer, accelerate and brake.
- Key bindings, with the Accessibility permission.
- The Visualization tab (map and your truck), with the Visualization Sockets
  plugin.
- Quitting in any way (window, Quit, Dock, log out, a signal) releases the
  truck's controls.
- The in-game overlay's panels, see "The overlay" below.

Not supported yet:

- The overlay's drawings on the road (lane lines, vehicle markers). They need
  the game camera, which comes from `ets2la_plugin`.
- Anything that needs `ets2la_plugin`: traffic, traffic lights, the navigation
  route, the game camera, and direct ("modern") input. That plugin reads the
  game's memory and has no macOS version. The Visualization tab therefore shows
  no traffic and no traffic lights.
- Updating from inside the app. The fork is updated with git, see below.

## Prerequisites

- .NET 10 SDK (`global.json` pins it)
- Xcode command line tools (`clang`, for the game plugins and test helpers)
- CMake (only to rebuild the game plugins)
- [Bun](https://bun.sh), or nix. The UI's build needs Bun; if it is not
  installed, the scripts borrow it through `nix shell nixpkgs#bun`.

## Scripts

Run them from anywhere, they change to the repository root themselves.

| Script | What it does |
|---|---|
| `Mac/build.sh [Debug\|Release]` | Builds the app. |
| `Mac/app.sh` | Builds `ETS2LA.app` and installs it to `/Applications`. `--uninstall` removes it. See "The app". |
| `Mac/app-check.sh [--launch] <app>` | Checks a built `ETS2LA.app`: contents and signature; with `--launch` it also starts and ends it three ways. |
| `Mac/run.sh` | Builds and runs from the terminal, for development. |
| `Mac/test.sh` | Runs the Mac tests. **Close the game and ETS2LA first**, see below. |
| `Mac/smoke.sh` | Builds, starts the app for 25 seconds and checks it stays up, finds the game, and that the build does not contain the telemetry server's address. The app window opens while it runs. |
| `Mac/plugins/build.sh <version>` | Builds the game plugins for a game version, for example `1.62`. |
| `Mac/plugins/check.sh <folder>` | Checks a folder of built plugins without the game. |
| `Mac/TestPlugin/install.sh` | Installs a small plugin that steers and drives for a few seconds, to check output. `--remove` removes it. |

In VS Code there is a `build-mac` task and a `.NET Core Launch (console) -
macOS` launch entry. They call `dotnet` directly, so Bun has to be on your
`PATH` for those.

### Tests and the game

The tests create and remove the same shared memory names the game plugins use
(`/SCSControls`, for example). Running them while the game is running with the
plugins installed would cut ETS2LA off from the game until the game is
restarted. `Mac/test.sh` refuses to start while `eurotrucks2` or `amtrucks` is
running. `Mac/plugins/build.sh` and `Mac/plugins/check.sh` refuse for the same
reason: they load the real plugins, which replace the shared memory.

A test run also empties ETS2LA's log file
(`~/Library/Application Support/ETS2LA/ets2la.log`), like every start of the
app does. Copy it first if you want to keep the log of a driving session.
For that reason, and because the tests use the same controller memory as the
app, `Mac/test.sh` also refuses to start while ETS2LA is running.

## The app

`Mac/app.sh` turns the build into a normal Mac app: `/Applications/ETS2LA.app`,
started from Finder, the Dock or Spotlight, with the .NET runtime inside, so it
does not depend on your shell. macOS then lists **ETS2LA** itself in its
permission lists, instead of the terminal you started it from.

**Signing.** macOS remembers permissions by the app's signature, so the app is
signed with the same certificate every time. Which one is your choice and is
not stored in git:

```
security find-identity -v -p codesigning     # lists your certificates
echo <the SHA-1 of one of them> > Mac/signing.local
```

`Mac/app.sh` stops with these instructions if the file is missing or the
certificate is not in your keychain. When the certificate is renewed under the
same name, put the new SHA-1 into the file; permissions should carry over. If
the app's identity does change, the script says so before installing: macOS
will then ask for the permissions once more.

**What the script does.** It builds a Release, self-contained app for Apple
Silicon in `Mac/.app-build/`, signs it, checks it (`Mac/app-check.sh`) and only
then replaces the installed app. A failed run leaves the installed app as it
was. It refuses to run while ETS2LA is open, and it never touches an
`ETS2LA.app` that is not this build.

**Uninstalling.** `Mac/app.sh --uninstall` removes the app. Settings, plugins
and the log in `~/Library/Application Support/ETS2LA` stay.

`Mac/run.sh` still runs ETS2LA straight from the build folder. Use it while
changing code; permissions then belong to your terminal again.

`Mac/app-check.sh --launch` opens the app window three times for about twenty
seconds each (ended by a signal, quit the ordinary way, started with an empty
home folder) and starts a new log file, like any start of the app. The ordinary
quit is requested from the terminal; if macOS asks whether the terminal may
control ETS2LA, allow it.

## The overlay

The overlay is the transparent layer ETS2LA draws on top of the game: the
panels that plugins such as Lane Assist and Adaptive Cruise Control add, and a
frame-rate readout in the top-right corner.

On macOS it behaves a little differently from the other platforms:

- **It covers the game's window, not a monitor,** and it is shown only while
  the game is the front app. Switch to another app and it hides; switch back
  and it returns within a second. The "Monitor" choice in Settings, Display has
  no effect.
- **Full screen is what was tried.** With the game in a window, panels may sit
  offset by the height of the title bar.
- **The mouse goes through it** to the game. Holding or toggling the *Overlay
  Interaction* control (right Option by default) lets you drag, close and
  reopen panels with the mouse. Use it while the game shows its own pointer,
  for example with the game's menu open. There is no typing into the overlay.
- **Nothing is drawn on the road yet.** Panels work; lines and markers placed
  in the game world need the game camera (see "What works").
- "Disable Overlay" in Settings, Display switches it off after a restart.

Under the hood: the other platforms use the GLFW library for the overlay's
window. On macOS that library cannot be a guest in an app whose main thread
already belongs to another window, so the overlay makes its own window and
OpenGL context there (`ETS2LA.Overlay/Mac`). Each frame is drawn on the main
thread, which also means plugin panel code runs on the main thread on macOS.

The log says what the overlay is doing: `The overlay is ready.` at start-up,
`The overlay is showing over the game (…)` and `The overlay is hidden: the
game is not in front.` on every change.

For development, `ETS2LA_OVERLAY_FOLLOW=<process name>` makes the overlay
follow that process's window instead of the game's. `Mac/app-check.sh --launch`
uses it to check the overlay without the game:

```bash
open -n --env ETS2LA_OVERLAY_FOLLOW=ETS2LA /Applications/ETS2LA.app
```

## Installing the plugins into the game

In ETS2LA, open Settings, SDK, and install. The files are copied from
`Assets/SDKs/<game version>/Mac` to the `plugins` folder beside the game's
executable:

```
~/Library/Application Support/Steam/steamapps/common/Euro Truck Simulator 2/
    Euro Truck Simulator 2.app/Contents/MacOS/plugins/
```

The game shows an SDK notice the next time it starts. If Steam verifies the
game files it may remove the plugins; install them again from the app.

## Permissions

macOS asks for two permissions, both in System Settings, Privacy & Security.
With the installed app the entry is called **ETS2LA**; when you run from the
build folder (`Mac/run.sh`) it is the program that launched it, your terminal
or editor.

- **Accessibility**, for key bindings. They use a global keyboard hook, so that
  keys work while the game has the focus. Without it ETS2LA still runs; a
  notice in the window names the permission and has a button that opens the
  list. **Restart ETS2LA after switching it on**: a running instance does not
  notice. Input Monitoring is not needed.
- **App Management**, to put the plugins into the game's app bundle. Without
  it the install fails with a message that names the permission.

Permissions are remembered by the app's signature, so they survive
`Mac/app.sh` rebuilds (see "The app").

## Plugins that do not list macOS

Plugin authors list the systems a plugin supports, and several plugins only
list Windows and Linux. This build installs a plugin that supports Linux even
when macOS is not on its list, and says so when it does. A version that is
marked for macOS is always preferred. If such a plugin misbehaves, uninstall
it; the ETS2LA team and the plugin's author do not support this combination.

## A new game version

The game plugins are built per game version. When the game updates (say to
1.63):

1. Pull upstream so the app knows the new version (next section).
2. Run `Mac/plugins/build.sh 1.63`. It fetches the two plugin sources at the
   commits pinned in the script, applies the patches in `Mac/plugins/patches`,
   builds them, and writes `Assets/SDKs/1.63/Mac`.
3. If upstream moved to newer plugin commits, update the commit ids in
   `Mac/plugins/build.sh`. A patch that no longer applies has to be adjusted
   by hand.
4. Run `Mac/test.sh`. One test sends a steering value through the real
   controller plugin and fails if the app and the plugin disagree about the
   order of the inputs.

## Taking upstream updates

```
git fetch origin
git merge origin/main
Mac/build.sh
Mac/test.sh        # with the game and ETS2LA closed
Mac/smoke.sh
Mac/app.sh         # rebuilds and reinstalls ETS2LA.app
```

Changes to upstream files are kept small and sit in `#if MACOS` branches, but a
merge can still conflict where upstream edits the same lines.

After a merge, look for new platform-specific code upstream added. On a Mac
`LINUX` is **not** defined, so anything inside `#if LINUX` does not run here:

```
git diff ORIG_HEAD HEAD | grep -nE "^\+.*(#\s*(if|elif).*(LINUX|WINDOWS)|OSPlatform\.|IsLinux|IsWindows)"
```

The build regenerates `ETS2LA.Translations/Localization/messages.pot`. Don't
commit that; run `git checkout -- ETS2LA.Translations/Localization` first.

## How it differs from the other platforms

- **Build flag.** `MACOS` is defined on a Mac, and `LINUX` is not.
- **Shared memory.** macOS has no `/dev/shm`. The plugins create POSIX shared
  memory objects (`/SCSTelemetry`, `/SCSControls`) and the app opens them
  through `ETS2LA.Game/Mac/MacSharedMemory.cs`. The app is arm64 and the game
  runs as x86_64 under Rosetta; shared memory works across the two.
- **Steering.** Without `ets2la_plugin`, steering and pedals go through the
  controller plugin, which the game sees as a controller.
- **Version number.** The app's version counts upstream commits only, so local
  commits don't make it claim to be newer than the upstream code it contains.
  The plugin catalogue uses that number to decide which plugins fit.
- **Telemetry.** This build never reports usage or crashes to ETS2LA's servers,
  whatever the setting in the app says. It still uses the plugin catalogue.
- **Updates.** The app never offers or installs updates.
- **Window.** The system draws the window frame, and the window does not stay
  on top unless switched on (Settings, Display).
- **Quitting.** On macOS the process ends inside the window's event loop, so
  ETS2LA's shutdown runs from a hook on the way out
  (`ETS2LA.UI/Mac/MacAppLifecycle.cs`) instead of after the window closes.
- **Plugins.** See "Plugins that do not list macOS".
