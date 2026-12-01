# ETS2LA as a Mac app — design

Date: 2026-12-01
Builds on: `2026-12-01-macos-support-design.md` (stage one, the macOS port itself)

## Why

Stage one made ETS2LA run on this Mac, but only as a program started from a
terminal with `Mac/run.sh`. In the first real session that caused three
problems for the owner:

1. **Permissions belong to the terminal, not to ETS2LA.** macOS attributes
   every permission request to the app that launched the process. Key
   bindings need Accessibility and Input Monitoring, and installing the game
   plugins needs App Management. All three had to be granted to Warp. The
   owner spent three attempts on it and key bindings still do not work,
   because the two keyboard permissions sit in separate lists and nothing in
   ETS2LA says which one is missing.
2. **It has to be started from a terminal.** No Dock icon of its own, no
   Spotlight, no Finder.
3. **The window does not behave like a Mac window.** ETS2LA draws its own
   frame, designed for Windows: no title bar, no red/yellow/green buttons,
   Windows-style minimise/maximise/close icons that appear on hover in the
   top-right corner, and moving and resizing imitated in JavaScript (laggy,
   no full screen, no tiling).

The owner's words: "convert the project into Mac app, so it has it's own
permissions and behaves more like Mac app and I do not have to run it using
terminal", and, asked what else felt un-Mac-like: "also window".

## Goals

1. `ETS2LA.app` in `/Applications`, started from Finder, Dock or Spotlight,
   with no terminal and no dependency on the owner's shell environment.
2. macOS asks for and lists permissions under **ETS2LA** itself: the
   keyboard permissions it actually needs (see Permissions) and App
   Management. Permissions granted once stay granted when the app is rebuilt.
3. A standard Mac window: system title bar with the three buttons, system
   move/resize/full screen/tiling, a normal menu bar, the app's own Dock icon
   and name.
4. When a permission is missing, ETS2LA says so in its window, names the
   exact one, and offers a button that opens the right list in System
   Settings.
5. Rebuilding after pulling upstream changes is one command.

## Non-goals

- Distributing the app to other Macs: no notarisation, no installer, no disk
  image, no Mac App Store.
- Intel Macs. The app is Apple Silicon (arm64) only, like stage one.
- Self-update. The Mac build still never updates itself (stage one rule).
- Start at login, menu-bar-only mode, notifications through Notification
  Centre.
- The in-game overlay and the Mac port of `ets2la_plugin` (stage two of the
  port, separate design).
- American Truck Simulator.
- Changing anything on Windows or Linux.

## Anti-goals

These would make it a failure even if the app starts:

- Permissions are lost on every rebuild.
- The app only starts when launched from a shell that has nix on its `PATH`.
- The app reports to ETS2LA's servers or pulls an official build over the
  local one.
- Windows or Linux behaviour changes.
- Anything is pushed upstream, or a pull request or issue is opened there.
- The game is touched beyond adding or removing files in its `plugins`
  folder.

## Constraints

Carried over from stage one, unchanged:

- **Nothing goes upstream.** The repo's `CLAUDE.md` says agent changes are
  rejected upstream: no pull request, no issue, no push to the upstream
  repository. Changed on 2026-12-01 by the owner: the `macos-support` branch
  may be pushed to the owner's own fork, `samnung/ETS2LA`, which is public.
  Because of that, nothing personal goes into committed files: no signing
  identity, no names, no home-folder paths.
- Every source change is inside a `MACOS` branch or an equivalent
  build-condition change. Windows and Linux builds are byte-for-byte
  unaffected in behaviour.
- The Mac build never sends telemetry to ETS2LA's servers and never
  self-updates.
- Tests and build steps that replace shared memory or the app must refuse to
  run while the game or ETS2LA is running.
- Changes under `ETS2LA.Translations/Localization/` are never committed.

New for this work:

- .NET on this Mac comes from nix and is visible only in a shell
  (`DOTNET_ROOT` points into `/nix/store`, there is no
  `/usr/local/share/dotnet`). A Finder-launched app cannot find it, so the
  app must carry its own .NET runtime.
- Bun is not installed globally; the existing `Mac/build.sh` already runs
  inside `nix shell nixpkgs#bun` when needed. The new script builds on that.
- Keep the diff against upstream small and concentrated under `Mac/`, so
  upstream merges stay easy.

## Approaches considered

### How the app is put together

- **A. A build script in the repo (chosen by the owner).** `Mac/app.sh`
  publishes ETS2LA with the runtime included, assembles the bundle, signs it
  and installs it. No new tools, almost everything under `Mac/`.
- **B. Velopack, the packager upstream uses for releases.** Produces a bundle
  and installer, but it is built around the self-updater, which would pull
  official builds over the local one. Rejected: conflicts with the
  no-self-update rule.
- **C. A thin launcher app that starts the existing build output from the
  repo folder.** Rejected: breaks when the repo moves, depends on the nix
  shell, shows a second generic icon in the Dock.

### What the app is signed with

macOS ties permissions to the app's signature.

- **A. A local self-signed certificate made for this.** No tie to any Apple
  account or team. Not yet proven on this Mac to keep permissions across
  rebuilds. Recommended by me, not chosen.
- **B. An Apple Development certificate from the keychain (chosen by the
  owner).** Known to work, no setup. The owner picked which of the
  certificates in the keychain to use; its identity is deliberately not
  written in this document or anywhere else in the repository (see Signing).
- **C. Ad-hoc (no real signature).** Rejected: macOS forgets every permission
  on each rebuild.

### How the top of the window looks

- **Standard title bar (chosen by the owner).** The system title bar with the
  three buttons and the name, above the app's content. Uses only what the
  window library (Photino) officially supports.
- Unified look with the buttons sitting on the sidebar. Not chosen: needs
  native calls Photino does not offer and a layout change.
- Keep today's frameless window. Not chosen.

## Design

### 1. The app bundle

`Mac/app.sh` produces `/Applications/ETS2LA.app`:

- Built in **Release**, for `osx-arm64`, **self-contained** (the .NET runtime
  is inside the bundle), not single-file, not trimmed.
- Web assets (`wwwroot`), `Assets/` (including `Assets/SDKs/<ver>/Mac`) and
  the native libraries the app loads are inside the bundle, found relative to
  the executable. The app already resolves its files from its own location
  (`AppContext.BaseDirectory`), not from the working directory.
- User data stays where it is: `~/Library/Application Support/ETS2LA`
  (settings, downloaded plugins, log). The owner's existing setup, installed
  driving plugins included, carries over untouched.
- Bundle identity (my calls): display name `ETS2LA`, bundle identifier
  `local.ets2la.mac` (deliberately not an identifier upstream might use),
  version and build number taken from the same git-derived version the app
  already shows (`<year>.<month>.<upstream commit count>`), minimum macOS 13,
  category "Games/Utilities" as the builder sees fit, high-resolution capable.
- App icon: an `.icns` generated from the project's existing icon artwork
  (`ETS2LA.UI/wwwroot/favicon.ico` holds a 256 px image; the builder may use
  a better source if the repo has one). Generated by the script, not
  committed as a binary unless that proves simpler.
- No sandbox. The app needs POSIX shared memory shared with the game and
  write access to the game's `plugins` folder.
- No hardened runtime. It is only needed for notarisation, which is a
  non-goal, and it would require extra entitlements for .NET's JIT.

### 2. Signing

- Everything in the bundle that macOS treats as code is signed with the
  chosen identity; the bundle as a whole verifies with
  `codesign --verify --deep --strict`.
- The identity is **not** written into committed files. The script reads the
  identity's SHA-1 from a git-ignored local file (my call:
  `Mac/signing.local`, one line). If the file is missing or the identity is
  not in the keychain, the script stops and says exactly what to put where.
  The file is created on this Mac as the first step of this work, with the
  identity the owner chose in the design conversation. `Mac/signing.local` is
  ignored through a `.gitignore` inside `Mac/`, so no upstream file changes.
- The signature must be stable across rebuilds in the sense macOS cares
  about (same identifier, same certificate), so that permissions persist.
  This is acceptance point 5 and has to be proven, not assumed.

### 3. Building and installing

`Mac/app.sh`:

- Refuses to run while ETS2LA is running (it replaces the app).
- Reuses `Mac/build.sh`'s environment handling (nix shell for Bun).
- Builds into a scratch location under the repo's ignored build folders,
  then replaces `/Applications/ETS2LA.app` only when the build, the signing
  and the bundle check all succeeded. A failed run leaves the installed app
  as it was.
- Ends by running the bundle check (below) and printing where the app is.
- `Mac/app.sh --uninstall` removes `/Applications/ETS2LA.app` and nothing
  else (user data stays).

`Mac/run.sh` stays as the development way to run from the terminal; the
README says which is which.

Updating from upstream becomes: `git fetch`, `git merge origin/main`,
`Mac/test.sh`, `Mac/app.sh`.

### 4. Window (Mac build only)

- The window uses the system frame: title bar with close/minimise/zoom
  buttons and the title "ETS2LA". Moving, resizing, full screen and tiling
  are the system's.
- ETS2LA's own frame pieces are not shown on Mac: the hover buttons and the
  draggable strip (`ETS2LA.UI/Shared/Overlays/Titlebar.razor`), and the
  JavaScript resize edges (`ResizeHandles` in `MainLayout.razor`). The
  rounded border the layout draws around the whole page is adjusted so it
  does not look doubled inside a system frame.
- Size is still remembered between starts (existing window settings).
- Closing: the red button, ⌘W and ⌘Q all end ETS2LA, after the confirmation
  the app already shows on close ("Are you sure? This will disconnect ETS2LA
  from the game…"). My call: keep the confirmation, because quitting while
  driving releases the controls. The existing release-on-exit behaviour from
  stage one must still run on every one of these paths.
- Windows and Linux keep the frameless window exactly as today.

### 5. Menu bar (Mac build only)

Photino already creates a minimal menu on macOS (Quit, Copy, Paste, Select
All). The Mac build ends up with the standard set:

- **ETS2LA**: About ETS2LA (name, version, a line saying this is an
  unofficial local macOS build), Hide ETS2LA (⌘H), Hide Others, Show All,
  Quit ETS2LA (⌘Q).
- **Edit**: Undo, Redo, Cut, Copy, Paste, Select All, with the usual
  shortcuts, working in the app's text fields.
- **Window**: Minimise (⌘M), Zoom, Close (⌘W), Enter Full Screen.

How the missing items are added (native calls from the Mac build, or
anything else that works with Photino) is the builder's choice.

### 6. Permissions

- Requests are attributed to ETS2LA itself, so System Settings shows
  **ETS2LA** in the permission lists instead of the terminal.
- ETS2LA asks only for what it needs (my call). What is known from the
  terminal session: with Input Monitoring allowed and Accessibility denied,
  the keyboard hook does not start. The opposite case was never seen. The
  builder tests it with the app: if Accessibility alone makes key bindings
  work, ETS2LA requires and names only Accessibility, never asks for Input
  Monitoring, and does not appear in that list. If both turn out to be
  needed, it names whichever is missing. Messages, tests and acceptance
  follow the result of that test.
- Keyboard: when the keyboard hook cannot start, ETS2LA
  - logs the real reason (today the exception is swallowed),
  - names the permission that is actually missing instead of listing every
    keyboard permission every time,
  - shows it in the app window as a notification that stays until dismissed,
    with a button that opens that exact list in System Settings, and says
    that ETS2LA has to be restarted afterwards.
  Joystick and wheel bindings keep working without the keyboard permissions,
  as in stage one.
- Game plugins: when installing or removing the plugins fails because macOS
  denies access to the game's bundle, the message says to allow ETS2LA under
  App Management (today: a bare "access denied"), with the same kind of
  button.
- ETS2LA never changes permission settings itself; it only opens the right
  place.

### 7. Restart from inside the app

The in-app restart (`ETS2LA.UI/Utils.cs`, `Restart()`) currently re-runs the
raw executable. In the bundled Mac app it must reopen the bundle as a new
instance, so the restarted app is still "ETS2LA" to macOS (one Dock icon,
same permissions). The existing hand-over (`--restart-parent-process-id`,
the new instance waits for the old one to exit) keeps working. When run
unbundled through `Mac/run.sh`, restart behaves as today.

### 8. Things that must keep holding inside the bundle

- No telemetry to ETS2LA's servers: the bundle's assemblies do not contain
  the telemetry server's address (stage one's build-content check, applied
  to the bundle).
- No self-update: in a Release build inside a bundle, Velopack is initialised
  without the debug-only test locator stage one relied on. The Mac build must
  still start cleanly, show a sensible version, and never find or apply an
  update. How to guarantee that is the builder's choice; it must be covered
  by a check.
- Finding the game, reading telemetry, steering through the installed
  plugins: unchanged from stage one.

## Checks

Automated, runnable without the game:

- **Bundle check** (`Mac/app-check.sh <path to .app>`, also run by
  `Mac/app.sh`): required Info.plist keys and values; main executable is
  arm64; the .NET runtime is inside; signature verifies and is made with the
  identity from `Mac/signing.local`; the telemetry address is absent; the
  Mac SDK files are inside.
- **Clean-environment start**: the installed app is launched the way Finder
  launches it (no shell environment), stays up for a short while, writes its
  log, finds the game, and exits cleanly when told to. This is the check that
  catches a dependency on nix.
- Unit tests (in `Mac/Tests`) for the logic that can be tested without a
  window: which permission message is produced for which failure, the
  restart command for bundled versus unbundled, the plugin-install error
  message on a read-only folder.
- The existing 28 tests, plugin check and smoke check still pass.

## Acceptance (with the owner)

1. `Mac/app.sh` finishes and `/Applications/ETS2LA.app` exists and verifies.
2. Double-clicking it starts ETS2LA with no terminal; the Dock shows the
   ETS2LA icon and name.
3. The window has the system title bar; dragging, resizing, full screen and
   the three buttons behave like any Mac window; no Windows-style buttons.
4. The menu bar has the ETS2LA, Edit and Window menus described above; ⌘Q,
   ⌘W, ⌘M, ⌘H and copy/paste work.
5. After granting ETS2LA the keyboard permission(s) it asks for once,
   binding a key works. After running `Mac/app.sh` again, it still works
   without granting anything again.
6. With a required keyboard permission switched off, ETS2LA shows which one
   is missing and the button opens that list.
7. Installing the game plugins from the app works once ETS2LA has App
   Management; before that, the message says so.
8. Restart from inside the app comes back as the same app.
9. In the game: the stage-one output test plugin still steers, drives and
   brakes when ETS2LA runs as the app.
10. A push to upstream still fails; the branch exists only locally and in
    the owner's fork, and no pull request was opened.

## Risks and open points

- **Signing a .NET bundle.** A self-contained publish has several hundred
  files, native libraries for other platforms among them. Getting every
  code file signed so the bundle verifies strictly may need the layout or
  the file set adjusted (for example leaving out other platforms' native
  libraries). First thing to prove.
- **Release build under Velopack on macOS** has not been run in stage one
  (Release was a non-goal there). See section 8.
- **Permissions surviving a rebuild** with the Apple Development identity is
  expected but unproven on this Mac. If it fails, stop and tell the owner;
  do not switch identities silently.
- **Certificate expiry.** The chosen certificate expires in under a year. A renewed certificate with the same
  name should keep the permissions; if not, they are granted again once.
  Documented in the README, not engineered around.
- **Self-contained publish under nix's .NET SDK** needs the osx-arm64 runtime
  pack from NuGet. Expected to work; unproven here.
- **System title bar with Photino on macOS 27.** Photino's non-chromeless
  mode is its default and best-trodden path, but the app has only ever been
  run chromeless here.
- **Window size remembered from the frameless window** may be off by the
  title bar height on first start. Cosmetic.

## Left to the builder

- Bundle layout details, how the icon is generated, the exact Info.plist.
- How menu items and the system frame are reached from Photino.
- How the missing permission is detected, as long as the message names
  exactly what is missing in every case the test above shows can occur.
- How Velopack is kept inert in the bundled Release build.
- Script structure, as long as `Mac/app.sh`, `Mac/app.sh --uninstall` and
  `Mac/app-check.sh` behave as described.

## Order of work

1. Prove the risky parts first: a signed, self-contained Release bundle that
   starts from Finder with no shell environment.
2. Window and menu bar.
3. Permission messages and restart.
4. Acceptance with the owner, then the stage-one results write-up that is
   still open (it will record that key bindings were finally verified through
   the app rather than through Warp).
