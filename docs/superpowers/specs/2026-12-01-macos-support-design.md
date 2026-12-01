# macOS support for ETS2LA (local fork), stage one

Date: 2026-12-01
Branch: `macos-support` (local only)

## Intent

Run ETS2LA natively on the owner's Mac against the native macOS Steam build of
Euro Truck Simulator 2, with ETS2LA's game-side plugins loaded into the game.

The upstream project supports Windows and Linux only and does not accept
agent-written contributions, so this is a private fork. Nothing here is ever
pushed or proposed upstream.

The repo's `CLAUDE.md` and `AGENTS.md` ask agents to make sure the user
understands that rule. The owner raised it unprompted in the original request
("the creator does not allow to create PR, so make it only local"), which is
recorded here as that understanding.

Target machine: Apple M2 Max, macOS 27.2, .NET SDK 10.0.404, Xcode 27.2,
CMake and nix available, Bun not installed. ETS2 1.62.3.3 is installed in the
default Steam library. American Truck Simulator is not installed.

## How ETS2LA works today (what a builder needs to know)

ETS2LA is a .NET 10 desktop app (Photino/Blazor window, GLFW + ImGui overlay,
SDL3 + SharpHook input, SoundFlow audio). It is not itself loaded into the
game. It talks to the game through three native plugins that the game loads
from its `plugins` folder, each exchanging data with the app over shared
memory:

| Plugin | Source | What it does | How it reaches the game |
|---|---|---|---|
| `scs-telemetry` | github.com/truckermudgeon/scs-sdk-plugin | speed, position, truck state to the app | official SCS telemetry SDK |
| `scs_sdk_controller` | github.com/ETS2LA/scs-sdk-controller, branch `legacy` | app drives the game as a virtual controller | official SCS input SDK |
| `ets2la_plugin` | gitlab.com/ETS2LA/ets2la_plugin | traffic, traffic lights, navigation route, camera, direct steering/pedal injection | scans game memory for byte patterns that exist for Windows and Linux only |

The repo ships these prebuilt for Windows and Linux under
`Assets/SDKs/<game version>/{Windows,Linux}`. The app copies them into the
game on request (`Installation.InstallSDK`).

The driving features (lane keeping, cruise control and so on) are separate
managed plugins the app downloads at runtime from `api.ets2la.com`. Their
source is not in this repo.

On a Mac the code currently compiles as "Linux", because every project defines
`LINUX` when `$(OS) == 'Unix'`, and so assumes `~/.steam/root`,
`bin/linux_x64`, `~/.local/share/<game>`, `/dev/shm/...` and X11.

Facts established on the target machine:

- The game binary is x86_64 only and runs under Rosetta.
- The game is signed with `com.apple.security.cs.disable-library-validation`
  (and `get-task-allow`), so it loads unsigned third-party dylibs. It looks for
  them in `<exe dir>/plugins` with the `.dylib` extension, and exports both
  `scs_telemetry_init` and `scs_input_init`.
- Game exe: `<library>/steamapps/common/Euro Truck Simulator 2/Euro Truck Simulator 2.app/Contents/MacOS/eurotrucks2`.
- Game documents folder: `~/Library/Application Support/Euro Truck Simulator 2`.
- Steam library list: `~/Library/Application Support/Steam/steamapps/libraryfolders.vdf`.
- macOS has no `/dev/shm`. POSIX shared memory (`shm_open`) exists but is not
  visible as files, and its names are limited to 31 characters.
- The telemetry plugin's CMake already has an Apple path (forces x86_64).
- The controller plugin's `legacy` branch has Windows and Linux code only.
- Steering is sent only through `ets2la_plugin` today
  (`ETS2LA.Game/Output/Output.cs`), and no output at all is sent unless both the
  controller memory and the `ets2la_plugin` memory are open.

## Goals (stage one)

1. The app builds and runs natively (arm64) on this Mac from the repo.
2. It finds the ETS2 installation and its version without manual setup.
3. It installs Mac builds of the telemetry and controller plugins into the
   game, and the game loads them.
4. With the game running, the app shows live telemetry and parses map data.
5. The app can steer and control throttle and brake through the controller
   plugin.
6. macOS is a distinct third platform in the code: a `MACOS` compile constant
   beside `WINDOWS` and `LINUX`, with `LINUX` no longer defined on a Mac.

## Non-goals (stage one)

- `ets2la_plugin` on Mac: traffic, traffic lights, navigation route, camera,
  parked vehicles, direct ("modern") input. This is stage two and gets its own
  design, because it depends on reverse-engineering the Mac game binary.
- The in-game overlay and anything else that opens a GLFW window (including the
  ML vision windows). It needs camera data from stage two, and on macOS GLFW
  must own the main thread, which the Photino window already holds.
- Packaging: no `.app` bundle, installer, code signing or Velopack Mac channel.
  The app is run from the repo.
- American Truck Simulator verification. Code paths are written for both games
  but only ETS2 can be tested here.
- Intel Macs. Not excluded on purpose, simply untested.
- Upstreaming anything.

## Anti-goals

- Any change in behaviour on Windows or Linux. Every change is either inside a
  `MACOS` branch, or a build-condition change that leaves those two platforms
  evaluating exactly as before.
- Anything that can end up upstream: no pushes, no pull requests, no issues.
- Touching the game beyond adding and removing files in its `plugins` folder.
- Sending usage or crash telemetry from this modified build to ETS2LA's
  servers (see Decisions, item 9).

## Constraints

- Local only. The branch is `macos-support`; the push URL of `origin` is set
  to a dummy value so an accidental `git push` fails.
- The fork must keep taking upstream updates (new game versions need new plugin
  builds and new app code), so Mac-only material lives in new files wherever
  possible, and edits to upstream files stay small and local to the spot.
- Follow the existing code style: `#if WINDOWS ... #else/#elif` branches at the
  call site, the same way the repo already separates Windows and Linux.
- The game-side plugins must be x86_64 dylibs (the game is an Intel binary).
  The app is arm64. They meet only through shared memory, which works across
  Rosetta.
- The repo has no automated tests for this code. Verification is by building,
  running, and checking against the real game.

## Approaches considered

1. **Thin Mac layer.** Keep the Mac building in the existing Linux flavour;
   one new helper file answers path questions per OS at runtime; plugins share
   data through ordinary files in a fixed folder, mirroring Linux's `/dev/shm`
   files. Smallest diff against upstream, easiest to keep merging. Costs:
   `LINUX` stays defined on a Mac, and shared data is disk-backed.
2. **Mac as a full third platform.** A `MACOS` build constant, `#if MACOS`
   branches beside the existing ones, true POSIX shared memory with a C#
   wrapper. Tidier and honest about the platform, no disk-backed files. Cost:
   more upstream files touched, so more merge conflicts on upstream updates.
3. Not pursued: running the Windows game and Windows ETS2LA under CrossOver
   (no porting, but not a native Mac setup and not what was asked); running the
   app as x64 under Rosetta (no benefit, kept only as a fallback, see Risks).

**Chosen: approach 2**, by the owner. Recommended by the author was approach 1,
for easier upstream merges; the owner preferred the cleaner platform split.

A sub-variant was considered and rejected for approach 2: defining `MACOS`
centrally in a new `Directory.Build.targets` that rewrites `LINUX` to `MACOS`.
It would avoid editing the project files, but hides the platform switch in a
file that silently rewrites constants. The per-project edit is explicit and
matches how the repo already declares `WINDOWS` and `LINUX`.

## Decisions

Items marked *(author's call)* were decided by the author of this document and
not explicitly by the owner.

### 1. Build constant

In every project file that defines platform constants today (`ETS2LA`,
`ETS2LA.Backend`, `ETS2LA.Controls`, `ETS2LA.Game`, `ETS2LA.Logging`,
`ETS2LA.Networking`, `ETS2LA.Overlay`, `ETS2LA.Telemetry`, `ETS2LA.UI`, and the
plugin template in `.vscode/template`):

- `LINUX` is defined only when building on Linux.
- `MACOS` is defined only when building on macOS.
- `WINDOWS` is unchanged.

Use `$([MSBuild]::IsOSPlatform('Linux'))` and
`$([MSBuild]::IsOSPlatform('OSX'))`, the form `ETS2LA.Controls.csproj` already
uses. Projects that define no platform constants today get one only if they
need Mac-specific code.

After this change, every existing `#if LINUX`, `#elif LINUX` and non-Windows
`#else` must be reviewed, because the first two no longer apply on a Mac and
the third still does. The table in item 2 lists every site found.

### 2. Per-site Mac behaviour

| Site | Mac behaviour |
|---|---|
| `ETS2LA.Game/Steam/Steam.cs` `GetLibraryVdfPath` | `~/Library/Application Support/Steam/steamapps/libraryfolders.vdf` |
| `ETS2LA.Game/Program.cs` `GetExecutablePath` | `<gamePath>/<Game Name>.app/Contents/MacOS/<eurotrucks2 or amtrucks>`, where the game name is "Euro Truck Simulator 2" or "American Truck Simulator" |
| `ETS2LA.Game/Program.cs` documents path | `~/Library/Application Support/<Game Name>` |
| `ETS2LA.Game/Installation.cs` SDK install, uninstall, installed check | destination is the `plugins` folder beside the game executable (`.../Contents/MacOS/plugins`); source is `Assets/SDKs/<version>/Mac` |
| Six shared-memory readers (`ETS2LA.Game/Telemetry/Program.cs`, `ETS2LA.Game/SDK/{Camera,Navigation,Semaphores,Traffic,ParkedVehicles}.cs`) | open POSIX shared memory by name through the helper in item 3 |
| `ETS2LA.Game/Output/Output.cs` | see item 4 |
| `ETS2LA.Controls/Program.cs` | use the existing SDL3 + SharpHook backend, as Linux does. The backend file stays where it is (`Linux/SDL3ControlsBackend.cs`); renaming upstream files would only cause merge conflicts |
| `ETS2LA/Program.cs` Wayland/X11 environment block | not applicable on Mac |
| `ETS2LA.UI/Program.cs` GTK/WebKit environment block | not applicable on Mac; the absolute icon path logic used on Linux applies on Mac too |
| `ETS2LA.UI/Utils.cs` `ShowMessageOnTop` | builder checks whether a topmost window hides dialogs on Mac and applies the Linux workaround only if it does |
| `ETS2LA/Utils.cs` fatal-error and yes/no dialogs (currently `zenity`) | `osascript` `display dialog` / `display alert` |
| `ETS2LA/Utils.cs` `IsRunningAsRoot` | true only for user `root` (on a Mac `admin` is an ordinary account name) |
| `ETS2LA.Networking/Updates/Handler.cs` update channel | the Mac build never offers or applies app updates; the fork is updated with git |
| `ETS2LA.Overlay` (`Overlay.cs`, `Classes.cs`) | overlay does not start, see item 6 |
| `ETS2LA.Networking/Plugins/client.cs` (two places) | the app tells the plugin catalogue it is running on `MacOS` (the enum value already exists) instead of `Linux`. This site uses a runtime check, not `#if` |
| `ETS2LA.Backend/PluginHandler/Handler.cs` plugin root | existing non-Windows branch already gives `~/Library/Application Support/ETS2LA`; no change expected |

The builder must also grep for sites this table misses before calling the audit
done.

### 3. Shared memory

The Mac build uses POSIX shared memory. Names, each with a leading slash and
under the 31-character limit:

- `/SCSTelemetry` (telemetry plugin, 32 KiB, app reads)
- `/SCSControls` (controller plugin, app writes)
- stage two, reserved now so the readers need no later change:
  `/ETS2LAPluginInput`, `/ETS2LACameraProps`, `/ETS2LARoute`,
  `/ETS2LASemaphore`, `/ETS2LATraffic`, `/ETS2LAParkedVehicles`

The plugins create the objects; the app only ever opens existing ones.

App side: one new helper in `ETS2LA.Game` (a new file, Mac-only) that opens an
existing object by name and hands back something the readers can use with the
least change to their code. Each reader gets a `MACOS` branch beside its
existing two that calls the helper.

- Preferred shape: P/Invoke `shm_open(name, O_RDWR, 0)`, wrap the descriptor
  in a `SafeFileHandle`, and build a normal `MemoryMappedFile` from it, so the
  readers keep their existing `MemoryMappedViewAccessor` code untouched.
- Fallback if the runtime refuses a shared-memory descriptor: the helper maps
  the memory itself with `mmap` and exposes the handful of operations the
  readers use (read a byte range, write a bool, float or double, flush).
- A missing object must surface as `FileNotFoundException`, because the
  readers' retry paths catch exactly that.
- `shm_open` is variadic in C. Opening an existing object passes no mode that
  matters, which sidesteps the arm64 variadic calling-convention problem. Do
  not add a create path on the app side.

Which shape works is unknown until tried. It is the first thing to find out,
since it decides how much reader code changes.

Plugin side: a macOS shared-memory object can be sized with `ftruncate` only
once. A plugin that re-opens an object left behind by a crashed game would fail
to size it. So on Mac each plugin unlinks the name before creating it. The
app's six readers already re-open their mappings periodically to detect game
restarts, which covers the object being replaced. `Output.cs` does not: it
opens once and keeps the mapping. On Mac it must also re-open periodically,
otherwise steering and pedals go nowhere after a game restart.

### 4. Steering and pedals without `ets2la_plugin`

On Mac only:

- Output works when the controller memory alone is available. The
  `ets2la_plugin` input memory is optional.
- When the `ets2la_plugin` input memory is absent, steering is written to the
  controller's `steering` input with the sign flipped, as upstream did when it
  last wrote steering this way (commit `f0fc3dca`). The direction is confirmed
  in the acceptance test.
- When it is absent, throttle and brake also go through the controller's
  `aforward` / `abackward` inputs, regardless of the "modern output for pedals"
  setting.
- When it is present (stage two), behaviour matches upstream.

Windows and Linux keep today's logic unchanged.

### 5. Game-side plugins

New folder `Mac/plugins/` holding a build script and patch files. The script:

1. Fetches the two plugin sources at pinned commits into a git-ignored working
   folder: `truckermudgeon/scs-sdk-plugin` at `c8910d6`, and
   `ETS2LA/scs-sdk-controller` branch `legacy` at `27a7b0a`.
2. Applies the patches.
3. Builds each with CMake as an x86_64 dylib.
4. Places the results in `Assets/SDKs/<game version>/Mac/`, together with the
   `ets2la_<version>` marker file and a `sources.txt`, the same layout as the
   Windows and Linux folders.

Patches needed:

- Telemetry: unlink before create (item 3). Otherwise expected to build as is.
- Controller: add an Apple branch that creates `/SCSControls` with
  `shm_open`; drop the GCC-only static link options on Apple; force x86_64.
  Also make the input callback's context object static: at the pinned commit
  it is a local variable of `scs_input_init` whose address is handed to the
  game and used after the function returns. It happens to work on Windows and
  Linux and should not be relied on with a different compiler.

The built dylibs are committed to the branch *(author's call)*, as upstream
commits its Windows and Linux binaries, so the app works straight after a
checkout. Only the 1.62 folder is produced now; the script takes the game
version as an argument so later versions are one command.

The controller's shared-memory layout is defined by the order of entries in the
plugin's `inputs.h`, and the app computes offsets from the order of fields in
`ControlVariables` (`ETS2LA.Game/Output/Classes.cs`). A mismatch would send
the wrong inputs to the game. The design review compared them at the pinned
commit and found them identical (276 entries, same order and types); the
builder re-checks this whenever either side changes.

### 6. Overlay and ML windows

On Mac the overlay's render loop does not start, and nothing initialises GLFW.
The overlay's public surface stays callable so the rest of the app and
downloaded plugins do not break; it simply renders nothing. One log line says
the overlay is unavailable on macOS. The builder audits `ETS2LA.ML` for the
same GLFW use and keeps it off on Mac.

### 7. Build and run on the Mac

- `ETS2LA.Mac.slnf`, mirroring `ETS2LA.Linux.slnf`.
- `Mac/build.sh` and `Mac/run.sh`: restore tools, build, run. The UI project's
  build calls `bun`; the scripts use `bun` from `PATH` if present and otherwise
  run the build inside `nix shell nixpkgs#bun` *(author's call: no permanent
  install on the owner's machine)*.
- VS Code `build-mac` task and launch entry beside the Windows and Linux ones.
- `Mac/README.md`: how to build, run, rebuild the plugins for a new game
  version, pull upstream updates, and which macOS permissions to grant.

### 8. macOS permissions

SharpHook's global keyboard hook needs the Accessibility / Input Monitoring
permission for whichever program launches ETS2LA (Terminal, Rider, VS Code).
Without it keyboard bindings do not fire. The app must not crash when the
permission is missing; the README says how to grant it.

### 9. Telemetry to ETS2LA's servers *(author's call)*

The app reports usage and crashes to `otel.ets2la.com` when the user's
telemetry setting is on, which is the default. On the Mac build that reporting
is forced off, whatever the setting says: the upstream team does not support
this build and should not receive its crashes. The plugin catalogue and account
API (`api.ets2la.com`) stay in use, since the driving plugins come from there.

### 10. App version number *(author's call)*

The app's version is `year.month.<number of commits on HEAD>`, and the plugin
catalogue decides which plugins are compatible by comparing against it. Local
commits on the fork would inflate that number and make the app claim to be
newer than the upstream code it actually contains. On Mac the count is taken at
the merge-base with `origin/main` instead, so the version always reflects the
upstream code the fork is built on.

### 11. Git hygiene

- All work on `macos-support`, committed locally.
- `git remote set-url --push origin DISABLED`.
- Upstream updates: fetch `origin`, merge `origin/main` into the branch.
- `.nodeterm/` (the owner's local tool folder) stays untracked and is not
  added to the upstream `.gitignore`; use `.git/info/exclude` instead.

## Left to the builder

- The shape of the shared-memory helper (item 3), settled by a quick trial.
- Exact file and type names for new Mac-only code.
- CMake flags and deployment target for the dylibs.
- How the scripts detect and invoke Bun through nix.
- Whether each `#if` site reads better as `#elif MACOS` or
  `#if LINUX || MACOS`, following whichever keeps the diff smallest and the
  intent clear.
- Wording of log lines and dialog text. New user-facing strings follow the
  repo's translation helper (`_()`), English only.

## Risks and unknowns

1. **A native dependency may lack an arm64 macOS build.** Photino, the Hexa.NET
   packages (GLFW, ImGui, SDL3, OpenGL), SoundFlow and its FFmpeg codec,
   SharpHook, and whatever TruckLib uses for deflate (the repo copies a
   Windows-only `libdeflate.dll`). The first build tells. If one is missing,
   options in order: a newer package version; supplying the native library
   through nix; as a last resort running the whole app as x64 under Rosetta.
   A version bump is made conditional on macOS, so Windows and Linux keep the
   versions they have. Anything beyond a version bump is reported to the owner
   before proceeding.
2. **The downloaded driving plugins may not run on Mac**, or may depend on
   stage-two data (route, traffic) to do anything useful. They are closed
   binaries fetched at runtime. An encouraging sign from the design review: the
   live catalogue marks 8 of its 12 plugins as supporting macOS, among them
   lane assist, adaptive cruise control and pathfinding. Stage one proves steering with a
   direct test through the output path first, and tries a real driving plugin
   second. What works and what does not is reported, and feeds stage two.
3. **Controller steering feel.** Through the controller plugin the game treats
   steering as joystick input and may apply its own sensitivity and
   non-linearity settings, and it competes with the owner's own wheel or
   keyboard input. This is how older ETS2LA versions drove on all platforms, so
   it is known to be workable, but may need in-game tuning.
4. **Shared memory across Rosetta.** The game process uses 4 KiB pages and the
   app 16 KiB. Mapping small objects (128 bytes for the camera) from both sides
   should work, but is unproven here. The telemetry object is the proof.
5. **Adding files inside the signed game bundle.** It invalidates the bundle
   seal in principle. The executable's own signature is unaffected and Steam
   launches are not quarantined, so the game is expected to run; this is the
   location the SCS SDK itself prescribes on macOS. A Steam file verification
   may remove the plugins, after which the app reinstalls them.
6. **Windows and Linux cannot be built or run here.** Their safety rests on
   construction (anti-goals above), not on a test.

## Acceptance (stage one)

Checked on the target Mac, with the owner doing the in-game steps:

1. `Mac/build.sh` succeeds from a clean checkout of the branch.
2. `Mac/run.sh` opens the ETS2LA window with no crash and no overlay.
3. The app lists the ETS2 installation with version 1.62, found automatically.
4. Installing the SDK from the app's settings places the two dylibs and the
   marker in `.../Contents/MacOS/plugins`. On next launch the game shows its
   SDK activation notice and `game.log.txt` lists both plugins as loaded with
   no errors.
5. With a profile loaded, the app shows live speed and position, and map
   parsing completes with non-zero road and prefab counts.
6. A steering command sent through the app's output path visibly turns the
   truck's wheels in the commanded direction, and throttle and brake commands
   move the truck. Nothing in the repo sends such commands on its own (only
   downloaded plugins do), so this uses a small local test plugin built from
   the repo's plugin template and kept under `Mac/`. It still works after the
   game is restarted while the app stays open.
7. One driving plugin from the ETS2LA catalogue is installed and tried; the
   result (works, partly works, fails and why) is written down for stage two.
8. `git push` from the branch fails.

## Stage two (not designed here)

Port `ets2la_plugin` to the Mac game binary: find the byte patterns and
structure offsets for the Mac build, add a Mac memory-utilities source, build
it as a third dylib, then enable the overlay (which needs a separate answer to
the main-thread conflict, most likely a helper process). The game's
`get-task-allow` entitlement means a debugger can attach, which helps.
