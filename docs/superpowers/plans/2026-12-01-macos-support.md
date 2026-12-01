# macOS Support (Stage One) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ETS2LA builds and runs natively on the owner's Apple Silicon Mac, finds the native Steam build of ETS2 1.62, loads Mac builds of the telemetry and controller plugins into the game, shows live telemetry, and can steer and drive through the controller plugin.

**Architecture:** macOS becomes a third compile-time platform (`MACOS`, with `LINUX` no longer defined on a Mac). Mac-only logic lives in new files (`ETS2LA.Game/Mac/`, `Mac/`), and upstream files get small `#if MACOS` branches that call into them. The app (arm64) and the game plugins (x86_64 under Rosetta) meet through POSIX shared memory.

**Tech Stack:** .NET 10 (C#), xUnit, CMake + Apple clang (x86_64 dylibs), bash, Bun via nix for the UI's Tailwind build.

**Spec:** `docs/superpowers/specs/2026-12-01-macos-support-design.md`. Read it before starting any task; this plan argues from it.

## Global Constraints

- Local only. Never push, never open a pull request or issue. Work on branch `macos-support`.
- No behaviour change on Windows or Linux. Every edit to an upstream file is either inside a `MACOS` branch or a build-condition change that leaves Windows and Linux evaluating exactly as before. Do not rename, move or reformat upstream files.
- On a Mac build `MACOS` is defined and `LINUX` is not.
- Follow the existing style: `#if WINDOWS ... #elif ... #else` at the call site.
- The game plugins are x86_64 dylibs. The app is arm64.
- POSIX shared memory names, exact: `/SCSTelemetry`, `/SCSControls`, `/ETS2LAPluginInput`, `/ETS2LACameraProps`, `/ETS2LARoute`, `/ETS2LASemaphore`, `/ETS2LATraffic`, `/ETS2LAParkedVehicles`. The app only opens existing objects; it never creates them.
- Plugin sources are pinned: `truckermudgeon/scs-sdk-plugin` at `c8910d6`; `ETS2LA/scs-sdk-controller` branch `legacy` at `27a7b0a`.
- Game paths on this Mac: Steam library list `~/Library/Application Support/Steam/steamapps/libraryfolders.vdf`; game folder `<library>/steamapps/common/Euro Truck Simulator 2`; executable `<game folder>/Euro Truck Simulator 2.app/Contents/MacOS/eurotrucks2`; documents `~/Library/Application Support/Euro Truck Simulator 2`.
- Never touch the game beyond adding and removing files in `<exe dir>/plugins`.
- The build regenerates `ETS2LA.Translations/Localization/messages.pot`. Never commit changes under `ETS2LA.Translations/Localization/`; run `git checkout -- ETS2LA.Translations/Localization` before each commit.
- New user-facing strings use the repo's `_()` helper, English only.
- If a NuGet package has to be bumped to get an arm64 macOS native library, make the bump conditional on macOS. Anything beyond a version bump: stop and report to the owner.
- Tests must never run while the game is running (they create and unlink the same shared-memory names). `Mac/test.sh` refuses to start if a process named `eurotrucks2` or `amtrucks` exists.
- Bun is not installed. Scripts use `bun` from `PATH` if present and otherwise re-run themselves inside `nix shell nixpkgs#bun`.

## Review Focus

Conditions the spec implies and a person will hit, most likely first. Each is pinned by a test or check in the task named.

1. **Game restarted while ETS2LA stays open.** Steering and pedals must resume without restarting the app. Task 4 (`Output_resumes_after_controller_memory_is_recreated`), re-checked in Task 9.
2. **Game crashed earlier and left its shared-memory objects behind.** The plugins must still initialise on the next launch. Task 5 (`check.sh` kills the host with `SIGKILL` and initialises again).
3. **A shared-memory object smaller than the app expects** (an older or different plugin build). The app must report an error, not die with a bus error. Task 3 (`OpenExisting_larger_than_object_throws_IOException`).
4. **Accessibility / Input Monitoring permission not granted.** The app must start and stay up, log one warning, and keyboard bindings simply do nothing. Task 6.
5. **Settings pages that read overlay state, opened while the overlay is off.** The Display settings page must render. Task 6, re-checked in Task 9.

## File Map

New files:

| Path | Responsibility |
|---|---|
| `ETS2LA.Mac.slnf` | solution filter for Mac builds |
| `Mac/build.sh`, `Mac/run.sh`, `Mac/test.sh`, `Mac/smoke.sh` | build, run, test, start-up check |
| `Mac/README.md` | how to build, run, update, permissions |
| `ETS2LA.Game/Mac/MacPaths.cs` | every Mac file-system location the app needs |
| `ETS2LA.Game/Mac/MacSharedMemory.cs` | open an existing POSIX shared-memory object |
| `Mac/Tests/` | xUnit project plus a small x86_64 C helper that plays the game's role |
| `Mac/plugins/` | build script, patches, and a C host that loads the dylibs without the game |
| `Assets/SDKs/1.62/Mac/` | built dylibs, marker file, `sources.txt` |
| `Mac/TestPlugin/` | local ETS2LA plugin that sends steering and pedal commands |
| `Mac/stage-one-results.md` | what worked in the game, for stage two |

Modified upstream files: ten project files (constants), `ETS2LA/ETS2LA.csproj` (version), `ETS2LA.Game/Steam/Steam.cs`, `ETS2LA.Game/Program.cs`, `ETS2LA.Game/Installation.cs`, the six readers, `ETS2LA.Game/Output/Output.cs`, `ETS2LA.Controls/Program.cs`, `ETS2LA.Controls/Linux/SDL3ControlsBackend.cs`, `ETS2LA/Program.cs`, `ETS2LA/Utils.cs`, `ETS2LA.UI/Program.cs`, `ETS2LA.UI/Utils.cs`, `ETS2LA.Overlay/Overlay.cs`, `ETS2LA.Networking/Updates/Handler.cs`, `ETS2LA.Networking/Plugins/client.cs`, `.vscode/tasks.json`, `.vscode/launch.json`.

---

### Task 1: Build foundation

Deliverable: `Mac/build.sh` builds the whole app on this Mac with `MACOS` defined, and the native-library audit is clean or reported.

**Files:**
- Modify: `ETS2LA/ETS2LA.csproj`, `ETS2LA.Backend/ETS2LA.Backend.csproj`, `ETS2LA.Controls/ETS2LA.Controls.csproj`, `ETS2LA.Game/ETS2LA.Game.csproj`, `ETS2LA.Logging/ETS2LA.Logging.csproj`, `ETS2LA.Networking/ETS2LA.Networking.csproj`, `ETS2LA.Overlay/ETS2LA.Overlay.csproj`, `ETS2LA.Telemetry/ETS2LA.Telemetry.csproj`, `ETS2LA.UI/ETS2LA.UI.csproj`, `.vscode/template/ETS2LAPlugin.csproj`
- Create: `ETS2LA.Mac.slnf`, `Mac/build.sh`, `Mac/run.sh`

**Interfaces:**
- Produces: `Mac/build.sh [Debug|Release]` (default `Debug`; exits non-zero on failure; output in `ETS2LA/bin/<config>/net10.0/`), `Mac/run.sh [args]` (builds, then runs `./ETS2LA` from the output folder, which must be the working directory).

- [ ] **Step 1: Git hygiene**

```bash
git remote set-url --push origin DISABLED
printf '.nodeterm/\n' >> .git/info/exclude
git push --dry-run 2>&1 | head -2   # Expected: a fatal error mentioning DISABLED
git status --short                  # Expected: empty
```

- [ ] **Step 2: Confirm the starting state of the constants**

Run: `dotnet msbuild ETS2LA.Game/ETS2LA.Game.csproj -getProperty:DefineConstants`
Expected: contains `LINUX`, does not contain `MACOS`.

- [ ] **Step 3: Switch the constants in all ten project files**

In each file replace the `'$(OS)' == 'Unix'` property group with these two. Leave the `Windows_NT` group alone.

```xml
  <PropertyGroup Condition="$([MSBuild]::IsOSPlatform('Linux'))">
    <DefineConstants>$(DefineConstants);LINUX</DefineConstants>
  </PropertyGroup>

  <PropertyGroup Condition="$([MSBuild]::IsOSPlatform('OSX'))">
    <DefineConstants>$(DefineConstants);MACOS</DefineConstants>
  </PropertyGroup>
```

- [ ] **Step 4: Verify the constants**

Run for each of the nine app projects: `dotnet msbuild <project> -getProperty:DefineConstants`
Expected: contains `MACOS`, does not contain `LINUX`.

- [ ] **Step 5: App version counts upstream commits only (spec item 10)**

In `ETS2LA/ETS2LA.csproj`, target `SetDynamicVersion`: keep the existing `Exec` for non-Mac with `Condition="!$([MSBuild]::IsOSPlatform('OSX'))"`, and add a Mac `Exec` with the same output mapping and this command. Use backticks; `$( )` would be read as an MSBuild expression.

```
git rev-list --count `git merge-base HEAD origin/main`
```

- [ ] **Step 6: Create `ETS2LA.Mac.slnf`** as a copy of `ETS2LA.Linux.slnf`.

- [ ] **Step 7: Write `Mac/build.sh` and `Mac/run.sh`**

`build.sh`: `set -euo pipefail`; change to the repo root; if `bun` is not on `PATH`, `exec nix shell nixpkgs#bun --command "$0" "$@"`; then `dotnet restore ETS2LA.Mac.slnf`, `dotnet tool restore`, `dotnet build ETS2LA.Mac.slnf -c "${1:-Debug}" --no-restore`.
`run.sh`: call `build.sh`, `cd ETS2LA/bin/Debug/net10.0`, `exec ./ETS2LA "$@"`.

- [ ] **Step 8: Build**

Run: `Mac/build.sh`
Expected: `Build succeeded.` with 0 errors. If a compile error comes from a file a later task owns, apply that task's change for that file now and say so in the commit message.

- [ ] **Step 9: Verify the version**

Run: `grep -h AssemblyVersion ETS2LA/obj/Debug/net10.0/ETS2LA.AssemblyInfo.cs; git rev-list --count $(git merge-base HEAD origin/main)`
Expected: the assembly version is `2026.12.<the printed count>`. If it shows `1970.1.1`, the upstream mechanism does not apply the dynamic version on this SDK: stop and report, because plugin compatibility depends on it.

- [ ] **Step 10: Native-library audit (spec risk 1)**

Run: `find ETS2LA/bin/Debug/net10.0 -name '*.dylib' | sort`
Expected: an arm64 or universal dylib (check with `file`) for each of: Photino, GLFW, cimgui/ImGui, ImPlot, SDL3, SoundFlow/miniaudio, the SoundFlow FFmpeg codec, SharpHook (`libuiohook`). Also find how TruckLib's `TruckLib.HashFs` package decompresses (managed or a native `libdeflate`) and confirm it has what it needs on Mac. Write the result as a table in the commit message. Any missing library: follow the Global Constraints rule and stop if it needs more than a conditional version bump.

- [ ] **Step 11: Commit**

```bash
git checkout -- ETS2LA.Translations/Localization
git add -A ETS2LA.Mac.slnf Mac '*.csproj' .vscode/template/ETS2LAPlugin.csproj
git commit -m "Add MACOS build constant, Mac solution filter and build scripts"
```

---

### Task 2: Mac paths and game discovery

Deliverable: the app's path logic finds the installed game on this Mac; proven by unit tests and one test against the real installation.

**Files:**
- Create: `ETS2LA.Game/Mac/MacPaths.cs`, `Mac/Tests/ETS2LA.Mac.Tests.csproj`, `Mac/Tests/MacPathsTests.cs`, `Mac/test.sh`
- Modify: `ETS2LA.Game/Steam/Steam.cs` (`GetLibraryVdfPath`), `ETS2LA.Game/Program.cs` (`GetExecutablePath`, documents path in `CreateInstallation`), `ETS2LA.Game/Installation.cs` (`IsSDKInstalled`, `InstallSDK`, `UninstallSDK`)

**Interfaces:**
- Produces, in namespace `ETS2LA.Game.Mac`, the whole file wrapped in `#if MACOS`:

```csharp
public static class MacPaths
{
    public static string SteamLibraryVdfPath();                          // ~/Library/Application Support/Steam/steamapps/libraryfolders.vdf
    public static string AppBundleName(GameType type);                   // "Euro Truck Simulator 2" | "American Truck Simulator"
    public static string ExecutablePath(string gamePath, GameType type); // <gamePath>/<AppBundleName>.app/Contents/MacOS/<eurotrucks2|amtrucks>
    public static string DocumentsPath(GameType type);                   // ~/Library/Application Support/<AppBundleName>
    public static string PluginsPath(string executablePath);             // <directory of executablePath>/plugins
}
```

- Produces: `Mac/test.sh [dotnet test args]`. Refuses to run if `pgrep -x eurotrucks2` or `pgrep -x amtrucks` finds a process; runs `dotnet tool restore`, then `dotnet test Mac/Tests "$@"`. Later tasks add to it.
- `Mac/Tests/ETS2LA.Mac.Tests.csproj`: xUnit, `net10.0`, references `..\..\ETS2LA.Game\ETS2LA.Game.csproj`. It is not added to `ETS2LA.sln`.

- [ ] **Step 1: Create the test project and write the failing tests**

```csharp
public class MacPathsTests
{
    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    [Fact] public void SteamLibraryVdfPath_is_under_application_support() =>
        Assert.Equal($"{Home}/Library/Application Support/Steam/steamapps/libraryfolders.vdf", MacPaths.SteamLibraryVdfPath());

    [Theory]
    [InlineData(GameType.EuroTruckSimulator2, "/g/Euro Truck Simulator 2.app/Contents/MacOS/eurotrucks2")]
    [InlineData(GameType.AmericanTruckSimulator, "/g/American Truck Simulator.app/Contents/MacOS/amtrucks")]
    public void ExecutablePath_points_inside_the_app_bundle(GameType type, string expected) =>
        Assert.Equal(expected, MacPaths.ExecutablePath("/g", type));

    [Fact] public void DocumentsPath_is_under_application_support() =>
        Assert.Equal($"{Home}/Library/Application Support/Euro Truck Simulator 2", MacPaths.DocumentsPath(GameType.EuroTruckSimulator2));

    [Fact] public void PluginsPath_is_beside_the_executable() =>
        Assert.Equal("/g/Euro Truck Simulator 2.app/Contents/MacOS/plugins",
            MacPaths.PluginsPath("/g/Euro Truck Simulator 2.app/Contents/MacOS/eurotrucks2"));

    [Fact] public void DetectGameType_returns_null_for_a_folder_without_a_game() =>
        Assert.Null(GameHandler.DetectGameType("/nonexistent"));

    [Fact] public void DetectGameType_finds_the_installed_ETS2()
    {
        string game = $"{Home}/Library/Application Support/Steam/steamapps/common/Euro Truck Simulator 2";
        if (!Directory.Exists(game)) return; // not installed on this machine
        Assert.Equal(GameType.EuroTruckSimulator2, GameHandler.DetectGameType(game));
    }
}
```

- [ ] **Step 2: Run to verify failure**

Run: `Mac/test.sh`
Expected: compile error, `MacPaths` does not exist.

- [ ] **Step 3: Implement `MacPaths`** as specified above.

- [ ] **Step 4: Wire the call sites**

Each gets a `MACOS` branch beside the existing ones; Windows and Linux branches keep their current text.
- `Steam.cs` `GetLibraryVdfPath`: return `MacPaths.SteamLibraryVdfPath()`.
- `Program.cs` `GetExecutablePath`: return `MacPaths.ExecutablePath(gamePath, type)`.
- `Program.cs` documents path: `MacPaths.DocumentsPath(type)`.
- `Installation.cs`, all three SDK methods: destination `MacPaths.PluginsPath(ExecutablePath)`; source folder name `"Mac"` in place of `"Linux"`; the marker check in `IsSDKInstalled` is `<PluginsPath>/ets2la_<version>`.

- [ ] **Step 5: Run to verify pass**

Run: `Mac/test.sh`
Expected: 7 passed (the theory counts twice).

- [ ] **Step 6: Commit**

```bash
git checkout -- ETS2LA.Translations/Localization
git add ETS2LA.Game Mac/Tests Mac/test.sh
git commit -m "Find Steam, the game and its plugin folder on macOS"
```

---

### Task 3: Shared-memory helper

Deliverable: the app can open, read and write a POSIX shared-memory object created by an x86_64 process, proven against a real Rosetta process.

**Files:**
- Create: `ETS2LA.Game/Mac/MacSharedMemory.cs`, `Mac/Tests/native/shm_writer.c`, `Mac/Tests/native/.gitignore` (ignores the built `shm_writer`), `Mac/Tests/MacSharedMemoryTests.cs`
- Modify: `Mac/test.sh`

**Interfaces:**
- Produces, in namespace `ETS2LA.Game.Mac`, the whole file wrapped in `#if MACOS`:

```csharp
public sealed class MacSharedMemory : UnmanagedMemoryAccessor
{
    /// Opens an existing object. Never creates one.
    /// FileNotFoundException: no object with that name.
    /// IOException: any other failure, including an object smaller than `size`.
    public static MacSharedMemory OpenExisting(string name, int size, bool writable);
    public void Flush(); // no-op, present so callers match MemoryMappedViewAccessor
}
```

`ReadArray`, `Write(long, bool|float|double)` and `Dispose` come from the base class. Reads and writes after `Dispose` throw `ObjectDisposedException`.

- Produces: `shm_writer <name> <size> [probe_offset]`, built by `Mac/test.sh` with `clang -arch x86_64`, path exported to tests as environment variable `SHM_WRITER`. Behaviour: unlink `<name>`, create it, size it, map it; write float `42.5` at offset 0 and float `-1.25` at offset `size-4`; print `ready`; every 100 ms print `in=<float at probe_offset, %f> flag=<byte at probe_offset+4>`; exit when stdin closes or after 30 s, unlinking the name. `probe_offset` defaults to 4.

Implementation notes the signature does not determine (settled by the trial recorded in the spec):
- P/Invoke `shm_open`, `mmap`, `munmap`, `close`, `fstat` from `libSystem.dylib`. Open with `O_RDONLY` (0) or `O_RDWR` (2) and mode 0. `ENOENT` is 2.
- Wrap the mapping in a private `SafeBuffer` subclass whose `ReleaseHandle` calls `munmap`, and pass it to the `UnmanagedMemoryAccessor` base constructor.
- .NET's `MemoryMappedFile.CreateFromFile(SafeFileHandle, ...)` does not work here (throws "Stream does not support seeking"). Do not use it.
- Size check: `fstat` into a 144-byte buffer; `st_size` is the 64-bit integer at byte offset 96 on Darwin. Shared-memory sizes are rounded up to a page, so a 128-byte object reports 4096 or 16384.

- [ ] **Step 1: Write `shm_writer.c` and add its build to `Mac/test.sh`**

- [ ] **Step 2: Write the failing tests**

Each test starts its own `shm_writer` with a unique name (`/ETS2LATest` plus a short suffix; names must stay under 31 characters), waits for `ready`, and kills the process in `Dispose`.

```csharp
[Fact] public void OpenExisting_missing_name_throws_FileNotFoundException() =>
    Assert.Throws<FileNotFoundException>(() => MacSharedMemory.OpenExisting("/ETS2LATestMissing", 128, false));

[Fact] public void Reads_values_written_by_an_x86_64_process()
{   // writer: size 128
    using var m = MacSharedMemory.OpenExisting(Name, 128, false);
    var buf = new byte[128]; m.ReadArray(0, buf, 0, 128);
    Assert.Equal(42.5f, BitConverter.ToSingle(buf, 0));
    Assert.Equal(-1.25f, BitConverter.ToSingle(buf, 124));
}

[Fact] public void Writes_are_seen_by_the_x86_64_process()
{
    using var m = MacSharedMemory.OpenExisting(Name, 128, true);
    m.Write(4, 0.75f); m.Write(8, true); m.Flush();
    Assert.Contains("in=0.750000 flag=1", WaitForWriterLine(l => l.StartsWith("in=0.75")));
}

[Fact] public void OpenExisting_larger_than_object_throws_IOException() =>
    Assert.Throws<IOException>(() => MacSharedMemory.OpenExisting(Name, 65536, false));

[Fact] public void Reopen_after_the_writer_is_killed_and_restarted_reads_the_new_object()
{
    using (var m = MacSharedMemory.OpenExisting(Name, 128, true)) m.Write(4, 0.75f);
    KillWriterWithSigKill(); StartWriter();              // stale object is replaced
    using var again = MacSharedMemory.OpenExisting(Name, 128, false);
    var buf = new byte[128]; again.ReadArray(0, buf, 0, 128);
    Assert.Equal(42.5f, BitConverter.ToSingle(buf, 0));
    Assert.Equal(0f, BitConverter.ToSingle(buf, 4));
}

[Fact] public void Write_after_dispose_throws_ObjectDisposedException()
{
    var m = MacSharedMemory.OpenExisting(Name, 128, true); m.Dispose();
    Assert.Throws<ObjectDisposedException>(() => m.Write(4, 1f));
}
```

- [ ] **Step 3: Run to verify failure**

Run: `Mac/test.sh --filter MacSharedMemoryTests`
Expected: compile error, `MacSharedMemory` does not exist.

- [ ] **Step 4: Implement `MacSharedMemory`**

- [ ] **Step 5: Run to verify pass**

Run: `Mac/test.sh`
Expected: all tests pass (13 so far).

- [ ] **Step 6: Commit**

```bash
git checkout -- ETS2LA.Translations/Localization
git add ETS2LA.Game/Mac Mac/Tests Mac/test.sh
git commit -m "Add POSIX shared memory helper for macOS"
```

---

### Task 4: Readers and output

Deliverable: on Mac the six readers open their shared memory by name, and output drives the controller plugin alone (spec items 3 and 4).

**Files:**
- Modify: `ETS2LA.Game/Telemetry/Program.cs`, `ETS2LA.Game/SDK/Camera.cs`, `ETS2LA.Game/SDK/Navigation.cs`, `ETS2LA.Game/SDK/Semaphores.cs`, `ETS2LA.Game/SDK/Traffic.cs`, `ETS2LA.Game/SDK/ParkedVehicles.cs`, `ETS2LA.Game/Output/Output.cs`
- Create: `Mac/Tests/MacOutputTests.cs`

**Interfaces:**
- Consumes: `MacSharedMemory.OpenExisting(string name, int size, bool writable)`, `shm_writer` and `SHM_WRITER` from Task 3.
- Produces: no new public API. On Mac, `GameOutput` works with only `/SCSControls` present.

Reader names (each reader opens read-only with its existing `mmapSize`):

| File | Mac name |
|---|---|
| `Telemetry/Program.cs` | `/SCSTelemetry` |
| `SDK/Camera.cs` | `/ETS2LACameraProps` |
| `SDK/Navigation.cs` | `/ETS2LARoute` |
| `SDK/Semaphores.cs` | `/ETS2LASemaphore` |
| `SDK/Traffic.cs` | `/ETS2LATraffic` |
| `SDK/ParkedVehicles.cs` | `/ETS2LAParkedVehicles` |

Output on Mac only:
- Controller memory `/SCSControls`, opened writable with size `legacyMapSize`. `ets2la_plugin` input memory `/ETS2LAPluginInput` (26 bytes), opened writable if it exists; a missing object leaves `modernAccessor` null and is not an error.
- `MemoryAccessAvailable` is true when the controller memory is open.
- Steering: if `modernAccessor` is open, write as upstream does. Otherwise write `-weightedValue` to the controller's `steering` offset.
- Acceleration: use the modern path only if `modernAccessor` is open and `EnableModernOutputForPedals` is on. Otherwise use the controller's `aforward` / `abackward`, as the existing legacy branch does.
- Every 1.0 s, close and re-open both mappings, as the readers do, so a game restart is picked up.
- `ToggleBool` runs on a separate task and sleeps 50 ms between its two writes. If the mapping is replaced in that window the second write throws `ObjectDisposedException`; on Mac catch it there. An unobserved task exception terminates the app (`ETS2LA/Program.cs`).

How the fields and helper parameters are typed on Mac (the accessor is a `MacSharedMemory`, not a `MemoryMappedViewAccessor`) is the implementer's choice: whichever gives the smallest diff and leaves the Windows and Linux code compiling to the same behaviour.

- [ ] **Step 1: Write the failing tests**

`MacOutputTests` is one xUnit collection (tests run one at a time; `GameOutput` is a process-wide singleton). It starts `shm_writer /SCSControls <legacyMapSize> <steering offset>`, where the size and offset are computed the way `GameOutput`'s constructor does: walk `typeof(ControlVariables).GetFields()` in order, 1 byte per `bool?`, 4 per `float?`.

```csharp
[Fact] public void Layout_matches_the_controller_plugin()
{   // 276 inputs at the pinned commit of the controller plugin
    Assert.Equal(276, typeof(ControlVariables).GetFields().Length);
}

[Fact] public void Steering_goes_to_the_controller_negated_when_plugin_input_is_absent()
{
    _ = GameOutput.Current;
    PublishFor(seconds: 10, new ControlVariables { steering = 0.5f });
    Assert.Contains("in=-0.500000", WaitForWriterLine(l => l.StartsWith("in=-0.5")));
}

[Fact] public void Output_resumes_after_controller_memory_is_recreated()
{
    _ = GameOutput.Current;
    PublishFor(seconds: 10, new ControlVariables { steering = 0.5f });
    KillWriterWithSigKill(); StartWriter();
    PublishFor(seconds: 12, new ControlVariables { steering = 0.25f });
    Assert.Contains("in=-0.250000", WaitForWriterLine(l => l.StartsWith("in=-0.25")));
}
```

`PublishFor` publishes a `ControlEvent` (channel id `MacOutputTests`, default properties) to `GameOutput.Current.EventString` through `Events.Current.Publish<ControlEvent>` every 50 ms, in the background, for the given time; `WaitForWriterLine` returns as soon as a matching line appears and fails after that time. The long windows are needed because `GameOutput` waits 5 s between attempts to open its memory, including the first.

Note: `GameOutput` reads `GameSettings.Current`, so these tests read the owner's real ETS2LA settings folder (`~/Library/Application Support/ETS2LA`). They must not write to it.

- [ ] **Step 2: Run to verify failure**

Run: `Mac/test.sh --filter MacOutputTests`
Expected: the layout test passes; the two output tests fail (nothing is written, because output still requires both memories and uses `/dev/shm` paths).

- [ ] **Step 3: Add the Mac branch to the six readers**

- [ ] **Step 4: Implement the Mac output behaviour in `Output.cs`**

- [ ] **Step 5: Run to verify pass**

Run: `Mac/test.sh`
Expected: all tests pass (16 so far; the two output tests take about half a minute).

- [ ] **Step 6: Build the whole app**

Run: `Mac/build.sh`
Expected: `Build succeeded.`

- [ ] **Step 7: Commit**

```bash
git checkout -- ETS2LA.Translations/Localization
git add ETS2LA.Game Mac/Tests
git commit -m "Read game data and send controller output over POSIX shared memory on macOS"
```

---

### Task 5: Game-side plugins

Deliverable: `Assets/SDKs/1.62/Mac/` holds x86_64 dylibs of both plugins that load and initialise outside the game, including after an unclean exit.

**Files:**
- Create: `Mac/Tests/MacControllerPluginTests.cs`, `Mac/plugins/build.sh`, `Mac/plugins/check.sh`, `Mac/plugins/host.c`, `Mac/plugins/patches/scs-telemetry.patch`, `Mac/plugins/patches/scs-sdk-controller.patch`, `Mac/plugins/.gitignore` (ignores `.src/`, `.build/`), `Assets/SDKs/1.62/Mac/libscs-telemetry.dylib`, `Assets/SDKs/1.62/Mac/libscs_sdk_controller.dylib`, `Assets/SDKs/1.62/Mac/ets2la_1.62`, `Assets/SDKs/1.62/Mac/sources.txt`

**Interfaces:**
- Produces: `Mac/plugins/build.sh <game version>` (for example `1.62`): fetches both sources at the pinned commits into `Mac/plugins/.src/`, applies the patches, builds, writes the four files into `Assets/SDKs/<game version>/Mac/`, then runs `check.sh` on the result.
- Produces: `Mac/plugins/check.sh <folder>`: exits non-zero unless every check below passes.
- Produces: `host <telemetry|input> <dylib> [--poll]`, built x86_64 from `host.c` into `Mac/plugins/.build/host` against the SCS SDK headers in the fetched sources: `dlopen` the dylib, call `scs_telemetry_init` or `scs_input_init` with stub callbacks that return `SCS_RESULT_ok` (game name "Euro Truck Simulator 2", game id `eut2`), print `init=<result code>`, wait until stdin closes, then call the matching shutdown. With `input ... --poll`, the `register_device` stub keeps the device description, and every 100 ms the host drains the device's `input_event_callback` the way the game does once per frame, printing one line per event: `event <input index> <value>` (floats as `%f`, bools as `0` or `1`).
- Consumes: `MacSharedMemory.OpenExisting` (Task 3) and `Mac/test.sh` (Task 2), for Step 5 only.

Build settings: `-DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_ARCHITECTURES=x86_64 -DCMAKE_OSX_DEPLOYMENT_TARGET=11.0 -DCMAKE_C_COMPILER=/usr/bin/clang -DCMAKE_CXX_COMPILER=/usr/bin/clang++`. The Apple compilers are named explicitly so nothing from the nix store is linked in.

Patch contents:
- **Telemetry** (`scs-telemetry/src/sharedmemory.cpp`): on Apple, `shm_unlink` the name before `shm_open`.
- **Controller** (`scs_sdk_controller.cpp`, `CMakeLists.txt`): an `__APPLE__` branch beside the `__linux__` one that includes the same POSIX headers and implements `initialize_shared_memory` / `deinitialize_shared_memory` with `shm_unlink("/SCSControls")`, `shm_open("/SCSControls", O_CREAT | O_RDWR, 0600)`, `ftruncate`, `mmap`, and unlinks on deinitialise; the unload destructor for Apple as for Linux; `input_context` in `scs_input_init` made `static`; the `-static-libstdc++ -static-libgcc` link options applied only when not Apple.

`ets2la_1.62` has the same single line as `Assets/SDKs/1.62/Linux/ets2la_1.62`. `sources.txt` follows the Linux one, lists only these two plugins, and adds the pinned commits and that they were built locally with the patches in `Mac/plugins/patches`.

- [ ] **Step 1: Write `check.sh` and `host.c`**

Checks, per dylib:
1. `file` reports `Mach-O 64-bit dynamically linked shared library x86_64`.
2. `nm -gU` lists `_scs_telemetry_init` and `_scs_telemetry_shutdown` (telemetry) or `_scs_input_init` and `_scs_input_shutdown` (controller).
3. `otool -L` lists nothing outside `/usr/lib/` and `/System/`.
4. `host` prints `init=0`.
5. Start `host`, wait for `init=0`, kill it with `SIGKILL`, start it again: it prints `init=0` again (Review Focus 2).
6. Folder contains `ets2la_<version>` and `sources.txt`.

- [ ] **Step 2: Run to verify failure**

Run: `Mac/plugins/check.sh Assets/SDKs/1.62/Mac`
Expected: fails, the folder does not exist.

- [ ] **Step 3: Write `build.sh` and the two patches**

- [ ] **Step 4: Build and check**

Run: `Mac/plugins/build.sh 1.62`
Expected: ends with every check passing, exit code 0. If the telemetry source does not build unpatched on Apple beyond the unlink change, extend its patch and note what was needed in `sources.txt`.

- [ ] **Step 5: Prove the app's layout reaches the plugin as the right input**

Add `Mac/Tests/MacControllerPluginTests.cs` and have `Mac/test.sh` export `SCS_HOST` and `SCS_CONTROLLER_DYLIB` when `Mac/plugins/.build/host` and the built controller dylib exist. The test returns early when they are not set.

```csharp
[Fact] public void Steering_written_by_the_app_reaches_the_plugin_as_the_steering_input()
{   // host: input <dylib> --poll
    var fields = typeof(ControlVariables).GetFields();
    int steeringIndex = Array.FindIndex(fields, f => f.Name == "steering");
    using var m = MacSharedMemory.OpenExisting("/SCSControls", LegacyMapSize(fields), true);
    m.Write(OffsetOf(fields, "steering"), -0.5f);
    Assert.Contains($"event {steeringIndex} -0.500000", WaitForHostLine(l => l.StartsWith($"event {steeringIndex} ")));
}
```

Run: `Mac/test.sh`
Expected: all tests pass (17). A different index in the host's output means the app and the plugin disagree about the input order: stop and report, do not adjust the expected value.

- [ ] **Step 6: Commit**

```bash
git add Mac/plugins Mac/Tests Mac/test.sh Assets/SDKs/1.62/Mac
git commit -m "Build telemetry and controller game plugins for macOS"
```

---

### Task 6: App start-up on macOS

Deliverable: `Mac/smoke.sh` passes: the app starts, stays up, finds the game, and shows no overlay.

**Files:**
- Modify: `ETS2LA.Controls/Program.cs`, `ETS2LA.Controls/Linux/SDL3ControlsBackend.cs`, `ETS2LA/Utils.cs`, `ETS2LA.UI/Program.cs`, `ETS2LA.UI/Utils.cs`, `ETS2LA.Overlay/Overlay.cs`
- Create: `Mac/smoke.sh`

**Interfaces:**
- Consumes: `Mac/build.sh` (Task 1).
- Produces: `Mac/smoke.sh`: builds, starts the app from its output folder with stdout and stderr captured to a file, waits 25 s, then checks and prints `PASS` or `FAIL: <reason>`, and stops the app. Checks: the process is still alive; the captured output contains `Found Euro Truck Simulator 2 (version: 1.62)`; it contains the overlay line below; it does not contain `fatal error` or `Unhandled exception`. Task 7 adds a network check.

Behaviour to implement:
- **Controls** (`Program.cs`): the two `#elif LINUX` sites become `#elif LINUX || MACOS`, so Mac uses `SDL3ControlsBackend`.
- **Keyboard hook** (`SDL3ControlsBackend.cs`): on Mac, observe the task returned by `_keyboardHook.RunAsync()`. If it faults (no Accessibility / Input Monitoring permission), log one warning, `Keyboard bindings are unavailable. Grant Accessibility and Input Monitoring permission to the app that launched ETS2LA.`, and carry on. An unobserved fault would terminate the app.
- **SDL on Mac**: check whether `SDL.Init` with the existing flags and the event pumping on a background thread work on macOS. If SDL refuses or asserts off the main thread, on Mac log a warning that joystick input is unavailable and continue with keyboard only; record that in `Mac/README.md` as a known limit. Do not move threads around to fix it in this stage.
- **Dialogs** (`ETS2LA/Utils.cs`), `MACOS` branches beside the `zenity` ones, using `osascript` with the message passed as an argument (`ProcessStartInfo.ArgumentList`, never interpolated into the script):
  - fatal error: `osascript -e 'on run argv' -e 'display alert "ETS2LA" message (item 1 of argv) as critical' -e 'end run' <message>`
  - yes/no: `display dialog (item 1 of argv) with title "ETS2LA" buttons {"No", "Yes"} default button "No"`; continue only if stdout contains `button returned:Yes`.
- **`IsRunningAsRoot`** on Mac: true only when `Environment.UserName == "root"`.
- **Window icon** (`ETS2LA.UI/Program.cs`): the absolute icon path used on Linux also applies on Mac. The `setenv` calls stay Linux-only.
- **`ShowMessageOnTop`** (`ETS2LA.UI/Utils.cs`): try a dialog with "stay on top" enabled on Mac; apply the Linux workaround on Mac only if the dialog is hidden behind the window.
- **Overlay** (`Overlay.cs`): at the top of `RenderLoop` on Mac, log `The overlay is not available on macOS yet.`, set `AR = new ARRenderer(null)` as the existing disabled path does, and return. On Mac no member of `OverlayHandler` may call into GLFW: `OverlayWidth` and `OverlayHeight` return 0, `OverlayMonitorRefreshRate` returns 60, `MonitorModes` is an empty list. Also check `ETS2LA.ML` and `Shutdown()` for GLFW or OpenGL calls reachable with the overlay off and guard them the same way.

- [ ] **Step 1: Write `Mac/smoke.sh`**

- [ ] **Step 2: Run to verify failure**

Run: `Mac/smoke.sh`
Expected: `FAIL` (most likely a crash in the controls backend or overlay, or the missing overlay line). Keep the captured output; it tells which of the items above bites first.

- [ ] **Step 3: Implement the behaviours above**

- [ ] **Step 4: Run to verify pass**

Run: `Mac/smoke.sh`
Expected: `PASS`.

- [ ] **Step 5: Audit for platform sites the spec's table missed**

Run: `grep -rnE "#\s*(if|elif|else)|OSPlatform\.|PlatformID\.|OperatingSystem\.Is" --include='*.cs' --include='*.razor' . | grep -v "^./TruckLib" | grep -v "^./Mac/"`
Go through every hit. For each one that behaves wrongly on a Mac and is not owned by Task 7, fix it here in a `MACOS` branch; list any you leave alone, with the reason, in the commit message.

- [ ] **Step 6: Check the two Review Focus items by hand**

Start the app with `Mac/run.sh`.
- Open Settings, Display. Expected: the page renders, with an empty monitor list (Review Focus 5).
- In System Settings, Privacy & Security, confirm whether the launching terminal has Accessibility permission. Run once without it. Expected: the app stays up and the keyboard warning appears once in the output (Review Focus 4). If the permission is already granted and cannot be tested without revoking it, say so in the commit message rather than claiming it was tested.

- [ ] **Step 7: Commit**

```bash
git checkout -- ETS2LA.Translations/Localization
git add ETS2LA ETS2LA.Controls ETS2LA.UI ETS2LA.Overlay Mac/smoke.sh
git commit -m "Start ETS2LA on macOS: controls, dialogs, overlay off"
```

---

### Task 7: Network behaviour of the Mac build

Deliverable: the Mac build identifies as macOS to the plugin catalogue, never self-updates, and never reports to ETS2LA's telemetry server.

**Files:**
- Modify: `ETS2LA.Networking/Plugins/client.cs` (two sites, around lines 129 and 151), `ETS2LA.Networking/Updates/Handler.cs`, `ETS2LA/Program.cs` (two exporter endpoints, around lines 84 and 94), `Mac/smoke.sh`

**Interfaces:**
- Consumes: `Mac/smoke.sh` (Task 6).
- Produces: `Mac/smoke.sh` additionally fails if the running app holds a connection to any address of `otel.ets2la.com` (`dig +short otel.ets2la.com` compared against `lsof -nP -i -a -p <pid>`, sampled at 10 s and 25 s).

Behaviour:
- **Catalogue**: after each existing `currentOS` assignment, on Mac set `currentOS = OperatingSystem.MacOS` (the enum in `ETS2LA.Networking/Plugins/classes.cs`, not `System.OperatingSystem`).
- **Updater**: on Mac `CheckForUpdates()` logs `Updates are disabled on the macOS build. Update with git.` once and returns null without contacting any server. `GetSelectedChannelName()` on Mac returns `"osx-" + settings.SelectedChannel`. `ETS2LA.UI/Pages/Home.razor` and `ETS2LA.UI/Pages/Settings/Updates.razor` use `Updater.Current.UpdateManager` directly: read both and make sure neither can start a download or apply an update on Mac.
- **Telemetry** (spec item 9): on Mac both OTLP exporters always use the `http://localhost:4318/...` endpoints that upstream uses when the user has telemetry switched off, whatever `IsTelemetryEnabled` says.

- [ ] **Step 1: Add the network check to `Mac/smoke.sh`**

- [ ] **Step 2: Run to verify failure**

Run: `Mac/smoke.sh`
Expected: `FAIL: connection to otel.ets2la.com`, provided the user setting is at its default (on). If it passes because the setting is off, confirm the check works by temporarily pointing it at `api.ets2la.com`, which the app does contact, then restore it.

- [ ] **Step 3: Implement the three behaviours**

- [ ] **Step 4: Run to verify pass**

Run: `Mac/smoke.sh`
Expected: `PASS`.

- [ ] **Step 5: Check the catalogue by hand**

Start the app with `Mac/run.sh` and open the plugin catalogue page.
Expected: plugins are listed, and those the catalogue marks as Mac-compatible can be selected for install. Do not install anything yet (Task 9).

- [ ] **Step 6: Commit**

```bash
git checkout -- ETS2LA.Translations/Localization
git add ETS2LA ETS2LA.Networking ETS2LA.UI Mac/smoke.sh
git commit -m "macOS build: report MacOS to the catalogue, disable self-update and telemetry export"
```

---

### Task 8: Output test plugin, editor entries, README

Deliverable: everything the owner needs to run the acceptance session and to live with the fork afterwards.

**Files:**
- Create: `Mac/TestPlugin/MacOutputTest.csproj`, `Mac/TestPlugin/Program.cs`, `Mac/TestPlugin/install.sh`, `Mac/README.md`
- Modify: `.vscode/tasks.json`, `.vscode/launch.json`

**Interfaces:**
- Consumes: the plugin base class `ETS2LA.Shared.Plugin` (`Info`, `TickRate`, `OnEnable`, `Tick`, `OnDisable`), `GameOutput.Current.EventString`, `Events.Current.Publish<ControlEvent>`, `ControlEvent` / `ControlChannelDefinition` / `ControlVariables` from `ETS2LA.Game.Output`.
- Produces: `Mac/TestPlugin/install.sh`: builds the plugin and copies `MacOutputTest.dll` into `~/Library/Application Support/ETS2LA/Plugins/`. `install.sh --remove` deletes it.

Test plugin behaviour (`MacOutputTest`, plugin name `Mac Output Test`, 20 ticks per second, channel id `MacOutputTest`). Counting from the moment it is enabled:
- 0 to 10 s: `steering = 0.3 * sin(2π t / 4)`, `aforward = 0.3`.
- 10 to 12 s: `steering = 0`, `abackward = 0.5`.
- after 12 s: publishes nothing, so the channel times out and outputs reset.
- It logs the phase changes, and logs `steering > 0` / `steering < 0` once per sign change so the owner can match what the truck does to what was commanded.

The project file follows `.vscode/template/ETS2LAPlugin.csproj` with the reference paths adjusted for `Mac/TestPlugin/`.

Editor entries: a `build-mac` task (as `build-linux`, with `ETS2LA.Mac.slnf`) and a launch entry `.NET Core Launch (console) - macOS` (as the Linux one without the `env` block, `preLaunchTask` `build-mac`).

`Mac/README.md` covers, briefly: prerequisites (.NET 10 SDK, Xcode command line tools, CMake, nix or Bun); `Mac/build.sh`, `Mac/run.sh`, `Mac/test.sh`, `Mac/smoke.sh`; installing the SDK into the game from the app and where the files land; rebuilding plugins for a new game version (`Mac/plugins/build.sh <version>`); taking upstream updates (`git fetch origin`, `git merge origin/main`, rebuild, rerun tests and smoke); granting Accessibility and Input Monitoring permission; what is not supported in stage one (overlay, traffic, traffic lights, route, self-update); that this fork must never be pushed or proposed upstream; and that tests must not run while the game is running.

- [ ] **Step 1: Write the test plugin and `install.sh`**

- [ ] **Step 2: Build and install it**

Run: `Mac/TestPlugin/install.sh && ls ~/Library/Application\ Support/ETS2LA/Plugins/`
Expected: `MacOutputTest.dll` is listed.

- [ ] **Step 3: Confirm the app loads it**

Run: `Mac/run.sh`
Expected: the output shows one manually installed plugin discovered, and `Mac Output Test` appears in the app's plugin list.

- [ ] **Step 4: Add the editor entries and write the README**

- [ ] **Step 5: Commit**

```bash
git checkout -- ETS2LA.Translations/Localization
git add Mac .vscode/tasks.json .vscode/launch.json
git commit -m "Add Mac output test plugin, editor entries and README"
```

---

### Task 9: Acceptance against the real game

Deliverable: `Mac/stage-one-results.md` with a result for each acceptance point of the spec. The owner performs every in-game step; the implementer prepares, watches the app's output, and records.

**Files:**
- Create: `Mac/stage-one-results.md`

**Interfaces:**
- Consumes: everything above.

Before starting, tell the owner what they will be asked to do: launch the game from Steam, accept the SDK notice, load a profile, sit in a parked truck on a quiet straight road, and watch the wheels. Wait for them.

- [ ] **Step 1: Clean build and tests** (acceptance 1)

Run with the game closed: `git status --short` (expect empty), `Mac/build.sh`, `Mac/test.sh`, `Mac/smoke.sh`.
Expected: build succeeds, all tests pass, `PASS`.

- [ ] **Step 2: App start and game discovery** (acceptance 2, 3)

Run `Mac/run.sh`. Expected: window opens, no overlay, the game is listed as Euro Truck Simulator 2 version 1.62.

- [ ] **Step 3: Install the SDK from the app** (acceptance 4)

In the app's SDK settings, install. Then:
Run: `ls "$HOME/Library/Application Support/Steam/steamapps/common/Euro Truck Simulator 2/Euro Truck Simulator 2.app/Contents/MacOS/plugins"`
Expected: `libscs-telemetry.dylib`, `libscs_sdk_controller.dylib`, `ets2la_1.62`, `sources.txt`.

- [ ] **Step 4: Game loads the plugins** (acceptance 4)

Owner launches the game. Expected: the game shows its SDK activation notice.
Run: `grep -iE "plugin|scs-telemetry|scs_sdk_controller|laneassist" "$HOME/Library/Application Support/Euro Truck Simulator 2/game.log.txt"`
Expected: both dylibs reported as loaded, no error lines. If the game refuses a dylib, record the exact log lines and stop: that is a finding for the owner, not something to work around.

- [ ] **Step 5: Telemetry and map** (acceptance 5)

Owner loads a profile and sits in the truck. Expected in the app: the "couldn't connect to the game" notification clears, speed and position update as the truck moves, and map parsing completes with non-zero road and prefab counts in the output.

- [ ] **Step 6: Steering and pedals** (acceptance 6)

Owner parks on a straight, empty road, engine running, and enables `Mac Output Test` in the app.
Expected: the steering wheel swings left and right in step with the logged sign changes, the truck moves forward for 10 s, then brakes. Record which physical direction a positive command produces. If it is mirrored, the sign in Task 4 is wrong: fix it there, update the test, and repeat.

- [ ] **Step 7: Game restart while the app stays open** (Review Focus 1)

Owner quits the game and launches it again without closing ETS2LA, loads the profile, and enables the test plugin again.
Expected: same behaviour as Step 6 with no app restart.

- [ ] **Step 8: A real driving plugin** (acceptance 7)

Install one Mac-compatible driving plugin from the catalogue (lane assist first) and try it on a motorway. Record: installs or not, loads or not, any errors in the output, and what it does in the game. A failure here is a result to record, not a blocker for stage one.

- [ ] **Step 9: Settings pages and push guard** (Review Focus 5, acceptance 8)

Open every settings page once; none may crash the app.
Run: `git push 2>&1 | head -2`
Expected: fails.

- [ ] **Step 10: Write the results and commit**

`Mac/stage-one-results.md`: one line per acceptance point (pass, fail, or not tested, with the reason), the steering direction finding, the native-library audit table from Task 1, the driving-plugin findings, and anything that surprised. Remove the test plugin from the app's plugin folder with `Mac/TestPlugin/install.sh --remove` unless the owner wants to keep it.

```bash
git checkout -- ETS2LA.Translations/Localization
git add Mac/stage-one-results.md
git commit -m "Record stage one acceptance results on macOS"
```
