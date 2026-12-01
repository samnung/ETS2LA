# ETS2LA as a Mac App Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn the terminal-started macOS port into a signed `/Applications/ETS2LA.app` with its own permissions, a system window frame and a normal menu bar.

**Architecture:** A script under `Mac/` publishes ETS2LA self-contained for `osx-arm64`, assembles and signs a bundle, checks it and installs it. Small `#if MACOS` changes switch the window to the system frame, add the standard menus through the Objective-C runtime, report missing permissions in the app window and make the in-app restart reopen the bundle. Logic that can be tested without a window lives in `ETS2LA.Game/Mac/`, where the existing Mac tests already reach.

**Tech Stack:** .NET 10 (SDK from nix), Photino.Blazor 4.0.13, SharpHook 7.1.1, Velopack 0.0.1298, xUnit, bash, `codesign`, `sips`, `iconutil`, `plutil`.

**Spec:** `docs/superpowers/specs/2026-12-01-macos-app-bundle-design.md` (builds on `docs/superpowers/specs/2026-12-01-macos-support-design.md`).

## Global Constraints

- Nothing goes upstream: no pull request, no issue, no push to `origin`. Only `macos-support` is pushed, only to the remote `fork`, never to its `main`.
- The fork is public: no signing identity, real names, company names or home-folder paths in committed files or commit messages.
- Every source change is inside a `MACOS` branch or an equivalent build condition. Windows and Linux behaviour does not change.
- The Mac build never sends telemetry to ETS2LA's servers and never self-updates.
- The game is touched only by adding or removing files in its `plugins` folder.
- `Mac/test.sh`, `Mac/app.sh` and anything that starts or replaces the app refuse to run while ETS2LA is running; `Mac/test.sh` also while the game is running.
- Never commit changes under `ETS2LA.Translations/Localization/` (run `git checkout -- ETS2LA.Translations/Localization` before each commit).
- Bundle identifier `local.ets2la.mac`, display name `ETS2LA`, install path `/Applications/ETS2LA.app`, minimum macOS `13.0`, `osx-arm64` only, Release, self-contained, no sandbox, no hardened runtime.
- The signing identity is read from the git-ignored file `Mac/signing.local` (one line, the certificate's SHA-1). If permissions do not survive a rebuild with it, stop and tell the owner; do not switch identities.
- User data stays in `~/Library/Application Support/ETS2LA`.
- Commit messages end with the two attribution lines used on this branch.

**Before starting:** the owner's ETS2LA (started from a terminal) and the game must be closed. The implementer does not close them; ask the owner.

## Review Focus

1. **Quit paths that bypass the window** (Dock → Quit, log out): the controls must still be released, as on a normal close. Pinned in Task 4, step 8.
2. **`/Applications/ETS2LA.app` exists but is not this build** (different bundle identifier): the script must refuse to replace or remove it. Pinned in Task 2, step 2.
3. **Signing identity missing, mistyped or expired:** the script stops before touching the installed app and says what to put in `Mac/signing.local`. Pinned in Task 2, step 2.
4. **First start with no user data** (empty home folder): the app must create its folders and stay up. Pinned in Task 2, step 6.
5. **A rebuild changes what macOS identifies the app by:** the script must notice and warn that permissions will be asked again. Pinned in Task 2, step 7.

---

## File Structure

| File | Responsibility |
|---|---|
| `Mac/.gitignore` (new) | Ignores `signing.local` and `.app-build/`. |
| `Mac/signing.local` (new, not committed) | SHA-1 of the signing certificate. |
| `Mac/app/Info.plist.in` (new) | Bundle metadata template with `@VERSION@` and `@BUILD@`. |
| `Mac/app.sh` (new) | Build, assemble, sign, check, install; `--uninstall`. |
| `Mac/app-check.sh` (new) | Static bundle check; `--launch` start checks. |
| `ETS2LA.Networking/Updates/MacUpdateLocator.cs` (new) | The inert Velopack locator the Mac build always uses. |
| `ETS2LA.Game/Mac/MacBundle.cs` (new) | Bundle path detection and the restart command. |
| `ETS2LA.Game/Mac/MacPermissions.cs` (new) | Which permission is missing, its Settings link, the notices. |
| `ETS2LA.UI/WindowChrome.cs` (new) | One constant: does this build use the system frame. |
| `ETS2LA.UI/Mac/MacMenuLayout.cs` (new) | The menus as data (no native code, no dependencies). |
| `ETS2LA.UI/Mac/MacMenuBar.cs` (new) | Builds the native menu bar from the layout. |
| `ETS2LA/Program.cs`, `ETS2LA.UI/Program.cs`, `ETS2LA.UI/IPC.cs`, `ETS2LA.UI/Utils.cs`, `ETS2LA.UI/Shared/Layouts/MainLayout.razor`, `ETS2LA.Controls/Linux/SDL3ControlsBackend.cs`, `ETS2LA.Game/Installation.cs`, `ETS2LA.Game/Output/Output.cs` | Small `MACOS` branches wiring the above in. |
| `Mac/Tests/*` | New test files per task; `Mac/Tests/ETS2LA.Mac.Tests.csproj` gains the `MACOS` constant and a linked copy of `MacMenuLayout.cs`. |
| `Mac/README.md` | How to build, install, update, uninstall; permissions; certificate expiry. |

---

### Task 1: The Mac build starts cleanly in Release without the updater

Stage one only ran Debug, where `ETS2LA/Program.cs` gives Velopack a test locator with the relative folder `./Releases/Portable`. A Finder-launched Release app has neither.

**Files:**
- Create: `ETS2LA.Networking/Updates/MacUpdateLocator.cs`
- Modify: `ETS2LA/Program.cs:40-49`
- Test: `Mac/Tests/MacUpdateLocatorTests.cs`

**Interfaces:**
- Produces: `ETS2LA.Networking.Updates.MacUpdateLocator.Create(string version) : Velopack.Locators.IVelopackLocator` (inside `#if MACOS`).

- [ ] **Step 1: Write the failing test**

```csharp
public class MacUpdateLocatorTests
{
    [Fact]
    public void Locator_reports_the_given_version_and_keeps_packages_in_the_user_data_folder()
    {
        var locator = MacUpdateLocator.Create("2026.12.5315");

        Assert.Equal("ETS2LA", locator.AppId);
        Assert.Equal("2026.12.5315", locator.CurrentlyInstalledVersion!.ToString());
        Assert.True(Path.IsPathRooted(locator.PackagesDir));
        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ETS2LA", "Releases"),
            locator.PackagesDir);
    }

    [Fact]
    public void A_version_that_is_not_a_version_falls_back_instead_of_throwing()
    {
        var locator = MacUpdateLocator.Create("unknown");
        Assert.Equal("0.0.0", locator.CurrentlyInstalledVersion!.ToString());
    }
}
```

- [ ] **Step 2: Run it to see it fail**

Run: `Mac/test.sh --filter MacUpdateLocatorTests`
Expected: build error, `MacUpdateLocator` does not exist.

- [ ] **Step 3: Implement `MacUpdateLocator.Create`**

Returns a `Velopack.Locators.TestVelopackLocator` with `appId: "ETS2LA"`, the given version (or `0.0.0` when it does not parse as a semantic version) and the absolute packages folder from the test. No folder is created.

- [ ] **Step 4: Use it in `ETS2LA/Program.cs`**

Inside `#if MACOS`, in every configuration, `VelopackApp.Build()` gets `.SetLocator(MacUpdateLocator.Create(<entry assembly version, three parts>))`. The existing `#if DEBUG` locator stays for the other platforms (`#if MACOS … #elif DEBUG … #endif`).

- [ ] **Step 5: Run the tests**

Run: `Mac/test.sh`
Expected: all pass (28 existing + 2 new).

- [ ] **Step 6: Release build starts from an unrelated working directory**

Run: `Mac/build.sh Release`, then from `/` start `ETS2LA/bin/Release/net10.0/ETS2LA`, wait 25 s, read `~/Library/Application Support/ETS2LA/ets2la.log`, stop it with SIGTERM.
Expected: process still alive at 25 s; the log matches the game-found pattern `Mac/smoke.sh` uses (`Euro Truck Simulator 2.*1\.62.*steamapps/common/Euro Truck Simulator 2`) and neither `fatal error` nor `Unhandled exception`; no `Releases` folder appeared in `/`.

- [ ] **Step 7: Commit** (`Mac: updater stays inert in every configuration`), push to `fork`.

---

### Task 2: A signed, self-contained bundle that starts from Finder

**Files:**
- Create: `Mac/.gitignore`, `Mac/signing.local` (not committed), `Mac/app/Info.plist.in`, `Mac/app.sh`, `Mac/app-check.sh`
- Modify: `Mac/README.md`

**Interfaces:**
- Produces:
  - `Mac/app.sh` — builds and installs. `Mac/app.sh --uninstall` removes the installed app only.
  - `Mac/app-check.sh <app>` — static check, prints `PASS` or `FAIL: <reason>`, exit 0/1.
  - `Mac/app-check.sh --launch <app>` — static check plus the two start checks.
  - Environment overrides, for checks only: `ETS2LA_APP_DEST` (install path, default `/Applications/ETS2LA.app`), `ETS2LA_SIGNING_FILE` (default `Mac/signing.local`).
  - Staging folder `Mac/.app-build/` (`publish/`, `ETS2LA.app/`).

- [ ] **Step 1: Local set-up**

`Mac/.gitignore` with `signing.local` and `.app-build/`. Write the SHA-1 the owner chose (it is in the git-ignored ledger, never in a committed file) into `Mac/signing.local`.
Check: `git status --short` does not list `Mac/signing.local`; `security find-identity -v -p codesigning | grep -c "$(cat Mac/signing.local)"` prints `1`.

- [ ] **Step 2: Write `Mac/app.sh` up to its guards, and watch each guard refuse**

Guards, in this order, each with its own message and exit 1, all before anything is built or touched:

| Condition | Message contains |
|---|---|
| `pgrep -x ETS2LA` finds a process | `ETS2LA is running. Close it first.` |
| signing file missing or empty | `Mac/signing.local` and how to list identities (`security find-identity -v -p codesigning`) |
| identity not in the keychain or not valid | `is not a valid signing identity in your keychain` |
| destination exists and its `CFBundleIdentifier` is not `local.ets2la.mac` | `is not this build of ETS2LA. Not touching it.` |

Run each with an override and confirm the message:
`ETS2LA_SIGNING_FILE=/nonexistent Mac/app.sh`; a signing file holding forty zeros; `ETS2LA_APP_DEST=<scratch>/Other.app` where that folder has an `Info.plist` with identifier `com.example.other`; the same three for `--uninstall` where they apply.
Expected: the four messages above, exit 1, the scratch folder unchanged.

- [ ] **Step 3: Build and assemble**

`Mac/app.sh` continues:
1. `Mac/build.sh Release` (brings the nix/Bun handling with it).
2. `dotnet publish ETS2LA/ETS2LA.csproj -c Release -r osx-arm64 --self-contained true -o Mac/.app-build/publish` into an emptied folder, then copy `Assets/` and `ETS2LA.UI/wwwroot/` into it, as upstream's `publish.sh` does.
3. Assemble `Mac/.app-build/ETS2LA.app`: the publish output becomes `Contents/MacOS/`; `Contents/Info.plist` from `Mac/app/Info.plist.in`; `Contents/Resources/ETS2LA.icns` made with `sips` and `iconutil` from the 256 px image in `ETS2LA.UI/wwwroot/favicon.ico`.

`Info.plist` values: `CFBundleName` and `CFBundleDisplayName` `ETS2LA`; `CFBundleIdentifier` `local.ets2la.mac`; `CFBundleExecutable` `ETS2LA`; `CFBundlePackageType` `APPL`; `CFBundleIconFile` `ETS2LA`; `CFBundleShortVersionString` `<year>.<month>.<count>` and `CFBundleVersion` `<count>`, where count is `git rev-list --count $(git merge-base HEAD origin/main)`, the same rule as `ETS2LA/ETS2LA.csproj`; `LSMinimumSystemVersion` `13.0`; `NSHighResolutionCapable` true; `NSPrincipalClass` `NSApplication`; `LSApplicationCategoryType` `public.app-category.utilities`; `NSHumanReadableCopyright` `Unofficial local macOS build of ETS2LA. Not supported by the ETS2LA team.`

- [ ] **Step 4: Sign**

Sign every regular file under `Contents/MacOS` individually (`codesign --force --timestamp=none --sign <sha1>`), then the bundle itself. No `--options runtime`, no entitlements.
Run: `codesign --verify --deep --strict Mac/.app-build/ETS2LA.app`
Expected: no output, exit 0. If strict verification cannot be made to pass with this layout, that is a plan defect: rule on the smallest layout change that passes (the spec's first risk) and ledger it.

- [ ] **Step 5: Write `Mac/app-check.sh` (static part) and watch it fail on a broken bundle**

Checks, each with its own `FAIL:` reason:
- `Info.plist` has the identifier, executable, minimum system and version keys from step 3 (`plutil -extract`).
- `Contents/MacOS/ETS2LA` is a Mach-O `arm64` executable.
- The runtime is inside: `Contents/MacOS/libcoreclr.dylib` exists.
- `Contents/MacOS/wwwroot/index.html`, `Contents/MacOS/Assets/SDKs/1.62/Mac/libscs-telemetry.dylib` and `Contents/Resources/ETS2LA.icns` exist.
- `codesign --verify --deep --strict` passes and the signing certificate's SHA-1 equals the one in the signing file.
- No `ETS2LA*.dll` in the bundle contains `otel.ets2la.com` (same UTF-16 and plain search as `Mac/smoke.sh`, overridable with `SMOKE_FORBIDDEN_HOST` to prove it can fail).

Run against copies of the staged bundle with one thing broken each time (a byte appended to a DLL; `libcoreclr.dylib` removed; `SMOKE_FORBIDDEN_HOST=api.ets2la.com`).
Expected: `FAIL:` naming the signature, the runtime and the address respectively. Against the intact staged bundle: `PASS`.

- [ ] **Step 6: The start checks (`--launch`)**

Both refuse while ETS2LA is running, start the app with `open -n` (LaunchServices, so no shell environment), and stop it with SIGTERM.

1. **Normal start:** wait 25 s. Pass when the process is alive, `~/Library/Application Support/ETS2LA/ets2la.log` matches the same game-found pattern as `Mac/smoke.sh` and neither `fatal error` nor `Unhandled exception`, and the process is gone within 10 s of SIGTERM.
2. **Empty home folder (Review Focus 4):** `open -n --env HOME=<fresh scratch folder>`, wait 20 s. Pass when the process is alive and `<scratch>/Library/Application Support/ETS2LA/ets2la.log` exists.

Run: `Mac/app-check.sh --launch Mac/.app-build/ETS2LA.app`
Expected: `PASS`. This is the check that catches a dependency on nix.

- [ ] **Step 7: Install, and warn when the app's identity changed (Review Focus 5)**

`Mac/app.sh` finishes: run `Mac/app-check.sh` on the staged bundle; compare `codesign -d -r-` (the designated requirement) of the staged bundle with the installed one if there is one, and print `macOS will ask for ETS2LA's permissions again: the app's signature identity changed.` when they differ; move the old app aside, copy the new one in with `ditto`, delete the old one; print the installed path. A failure at any earlier point leaves the installed app untouched. If replacing the app is refused by macOS (App Management), stop with a message that says to allow the terminal under Privacy & Security → App Management.

Run: `Mac/app.sh` twice.
Expected: both end with `PASS` and the installed path; the second run prints no identity warning. Then with `ETS2LA_APP_DEST=<scratch>/ETS2LA.app` holding a copy re-signed ad hoc (`codesign --force --deep --sign -`): the warning is printed.

- [ ] **Step 8: `--uninstall`**

Run: `ETS2LA_APP_DEST=<scratch>/ETS2LA.app Mac/app.sh --uninstall`, then with nothing installed.
Expected: the scratch app is gone and `~/Library/Application Support/ETS2LA` is untouched; the second run says nothing is installed and exits 0.

- [ ] **Step 9: Start it the real way**

Run: `Mac/app-check.sh --launch /Applications/ETS2LA.app`
Expected: `PASS`.

- [ ] **Step 10: README, commit, push**

`Mac/README.md`: `Mac/app.sh` in the scripts table and a section "The app" (build and install, update after pulling upstream, uninstall, where `Mac/signing.local` comes from, what happens when the certificate is renewed, `Mac/run.sh` is for development). Commit (`Mac: build and install ETS2LA.app`), push to `fork`.

---

### Task 3: System window frame

**Files:**
- Create: `ETS2LA.UI/WindowChrome.cs`
- Modify: `ETS2LA.UI/Program.cs:62-66`, `ETS2LA.UI/IPC.cs:53-56`, `ETS2LA.UI/Shared/Layouts/MainLayout.razor:37-39`

**Interfaces:**
- Produces: `ETS2LA.UI.WindowChrome.UsesSystemFrame` (`const bool`, `true` only when `MACOS` is defined); `ETS2LA.UI.IPC.ConfirmClose(PhotinoWindow window) : bool` (shows today's "Are you sure?" question, returns true for Yes).

No unit test: the UI project cannot be loaded by the test project (its build runs Bun), and the result is something to look at. The check is the running app.

- [ ] **Step 1: Frame**

`ETS2LA.UI/Program.cs`: `.SetChromeless(!WindowChrome.UsesSystemFrame)`. Nothing else in the builder chain changes.

- [ ] **Step 2: Hide ETS2LA's own frame pieces**

`MainLayout.razor`: `<ResizeHandles />` and `<Titlebar />` render only when `!WindowChrome.UsesSystemFrame`; the `border border-border rounded-md` classes on `<main>` are applied only in that case too.

- [ ] **Step 3: Closing asks first**

Move the existing question out of the `"window:close"` case into `IPC.ConfirmClose` and call it from there. On Mac, `UserInterface.Start` registers a window-closing handler (`RegisterWindowClosingHandler`) that cancels the close when `ConfirmClose` returns false.

- [ ] **Step 4: Check in the running app**

Run: `Mac/app.sh`, then `open /Applications/ETS2LA.app`.
Expected, checked by hand or from a screenshot (`screencapture`, if the terminal is allowed to record the screen; otherwise this point waits for the owner in Task 6): a system title bar with the three buttons and the title `ETS2LA`; no hover buttons in the top-right corner; the window can be dragged by the title bar and resized from its edges; the red button asks "Are you sure?" and No keeps the app open.
Also: `ETS2LA.Linux.slnf` contains no change that is outside a `MACOS` condition (`git diff` of the three files).

- [ ] **Step 5: Commit** (`Mac: system window frame`), push.

---

### Task 4: Menu bar

**Files:**
- Create: `ETS2LA.UI/Mac/MacMenuLayout.cs`, `ETS2LA.UI/Mac/MacMenuBar.cs`
- Modify: `ETS2LA.UI/Program.cs`, `ETS2LA.Game/Output/Output.cs` (one log line, see step 8), `Mac/Tests/ETS2LA.Mac.Tests.csproj`
- Test: `Mac/Tests/MacMenuLayoutTests.cs`

**Interfaces:**
- Produces (all inside `#if MACOS`):
  - `enum MacMenuTarget { FirstResponder, Application, Window }`
  - `record MacMenuItem(string Title, string Selector, string Key = "", bool Shift = false, bool Option = false, bool Control = false, MacMenuTarget Target = MacMenuTarget.FirstResponder)` with `static MacMenuItem Separator`
  - `record MacMenu(string Title, IReadOnlyList<MacMenuItem> Items)`
  - `MacMenuLayout.Build(string appName) : IReadOnlyList<MacMenu>`
  - `MacMenuBar.Install(string appName)` — must be called on the main thread after the window exists.

`MacMenuLayout.cs` uses nothing but the base library, so the test project compiles it directly: add `<DefineConstants>$(DefineConstants);MACOS</DefineConstants>` and `<Compile Include="..\..\ETS2LA.UI\Mac\MacMenuLayout.cs" Link="Linked\MacMenuLayout.cs" />` to `Mac/Tests/ETS2LA.Mac.Tests.csproj`.

- [ ] **Step 1: Write the failing test**

```csharp
public class MacMenuLayoutTests
{
    static MacMenuItem Item(string menu, string title) =>
        MacMenuLayout.Build("ETS2LA").Single(m => m.Title == menu).Items.Single(i => i.Title == title);

    [Fact]
    public void There_are_exactly_the_app_edit_and_window_menus() =>
        Assert.Equal(new[] { "ETS2LA", "Edit", "Window" }, MacMenuLayout.Build("ETS2LA").Select(m => m.Title));

    [Theory]
    [InlineData("ETS2LA", "About ETS2LA", "orderFrontStandardAboutPanel:", "")]
    [InlineData("ETS2LA", "Hide ETS2LA", "hide:", "h")]
    [InlineData("ETS2LA", "Show All", "unhideAllApplications:", "")]
    [InlineData("Edit", "Undo", "undo:", "z")]
    [InlineData("Edit", "Cut", "cut:", "x")]
    [InlineData("Edit", "Copy", "copy:", "c")]
    [InlineData("Edit", "Paste", "paste:", "v")]
    [InlineData("Edit", "Select All", "selectAll:", "a")]
    [InlineData("Window", "Minimize", "performMiniaturize:", "m")]
    [InlineData("Window", "Zoom", "performZoom:", "")]
    [InlineData("Window", "Close", "performClose:", "w")]
    public void Item_has_its_selector_and_shortcut(string menu, string title, string selector, string key)
    {
        var item = Item(menu, title);
        Assert.Equal(selector, item.Selector);
        Assert.Equal(key, item.Key);
    }

    [Fact]
    public void Redo_is_shift_z() { var i = Item("Edit", "Redo"); Assert.Equal(("redo:", "z", true), (i.Selector, i.Key, i.Shift)); }

    [Fact]
    public void Hide_others_is_option_h() { var i = Item("ETS2LA", "Hide Others"); Assert.Equal(("hideOtherApplications:", "h", true), (i.Selector, i.Key, i.Option)); }

    [Fact]
    public void Full_screen_is_control_f() { var i = Item("Window", "Enter Full Screen"); Assert.Equal(("toggleFullScreen:", "f", true), (i.Selector, i.Key, i.Control)); }

    [Fact]
    public void Quit_closes_the_window_so_it_asks_first_and_shuts_down_cleanly()
    {
        var quit = Item("ETS2LA", "Quit ETS2LA");
        Assert.Equal(("performClose:", "q", MacMenuTarget.Window), (quit.Selector, quit.Key, quit.Target));
    }
}
```

Quit goes through the window on purpose: that is the path that asks "Are you sure?" and lets `Main` run its normal shutdown. `terminate:` would end the process from inside the window library.

- [ ] **Step 2: Run it to see it fail**

Run: `Mac/test.sh --filter MacMenuLayoutTests`
Expected: build error, `MacMenuLayout` does not exist.

- [ ] **Step 3: Implement `MacMenuLayout.Build`**

- [ ] **Step 4: Run the tests**

Run: `Mac/test.sh`
Expected: all pass.

- [ ] **Step 5: Implement `MacMenuBar.Install`**

Through the Objective-C runtime (`objc_getClass`, `sel_registerName`, `objc_msgSend` from `/usr/lib/libobjc.dylib`): build an `NSMenu` per `MacMenu`, an `NSMenuItem` per item with its key equivalent and modifier mask (Command always; Shift, Option, Control as flagged), target `nil` for `FirstResponder`, `NSApp` for `Application`, the app's first window for `Window`; replace the menu the window library created with `setMainMenu:`; hand the Window menu to `setWindowsMenu:`.

- [ ] **Step 6: Call it**

`ETS2LA.UI/Program.cs`, inside `#if MACOS`: register a window-created handler (`RegisterWindowCreatedHandler`) that calls `MacMenuBar.Install("ETS2LA")`.

- [ ] **Step 7: Check in the running app**

Run: `Mac/app.sh`, `open /Applications/ETS2LA.app`.
Expected (by hand, a screenshot, or the owner in Task 6): the three menus with the items from the test; ⌘Q and ⌘W ask "Are you sure?"; ⌘M minimises; ⌘H hides; copy and paste work in a text field of the app; About shows the name, the version and the "Unofficial local macOS build" line.

- [ ] **Step 8: Quit paths that bypass the window (Review Focus 1)**

`ETS2LA.Game/Output/Output.cs`, inside `#if MACOS`: `ReleaseOutputs()` logs `Controls released.` once when it runs.
Check: start the app, `kill -TERM` it, read the log.
Expected: the log ends with `Controls released.` This proves the process-exit hook runs for a signal. Dock → Quit goes through `terminate:` instead and cannot be triggered from a script without extra permissions, so it is acceptance point 4 in Task 6: if the line is missing there, register the release with the C runtime's `atexit` as well and repeat.

- [ ] **Step 9: Commit** (`Mac: standard menu bar`), push.

---

### Task 5: Permissions are named, and restart reopens the app

**Files:**
- Create: `ETS2LA.Game/Mac/MacPermissions.cs`, `ETS2LA.Game/Mac/MacBundle.cs`
- Modify: `ETS2LA/Program.cs` (after the backend objects are created), `ETS2LA.Controls/Linux/SDL3ControlsBackend.cs:80-88`, `ETS2LA.Game/Installation.cs:462-475` and `:526-539`, `ETS2LA.UI/Utils.cs:83-97`
- Test: `Mac/Tests/MacPermissionsTests.cs`, `Mac/Tests/MacBundleTests.cs`, `Mac/Tests/MacSdkInstallTests.cs`

**Interfaces** (all inside `#if MACOS`, namespace `ETS2LA.Game.Mac`):

```csharp
public enum MacPermission { Accessibility, InputMonitoring, AppManagement }

public static class MacPermissions
{
    // Decided by the test in Task 6, step 3. Accessibility alone is expected to be enough.
    public const bool InputMonitoringRequired = false;

    public static IReadOnlyList<MacPermission> MissingForKeyboard(bool accessibilityGranted, bool inputMonitoringGranted, bool inputMonitoringRequired);
    public static string DisplayName(MacPermission permission);
    public static string SettingsUrl(MacPermission permission);
    public static Notification? KeyboardNotice(IReadOnlyList<MacPermission> missing);   // null when nothing is missing
    public static bool IsAppManagementDenial(Exception exception, string destinationPath);
    public static Notification AppManagementNotice(string gameName);
    public static bool IsAccessibilityGranted();     // AXIsProcessTrusted
    public static bool IsInputMonitoringGranted();   // CGPreflightListenEventAccess
    public static void OpenSettings(MacPermission permission);   // /usr/bin/open <SettingsUrl>
}

public static class MacBundle
{
    public static string? PathFromExecutable(string? executablePath);
    public static ProcessStartInfo RestartCommand(string executablePath, int parentProcessId);
}
```

- [ ] **Step 1: Write the failing tests**

```csharp
public class MacPermissionsTests
{
    [Theory]
    [InlineData(true,  true,  false, new MacPermission[0])]
    [InlineData(true,  false, false, new MacPermission[0])]
    [InlineData(false, true,  false, new[] { MacPermission.Accessibility })]
    [InlineData(false, false, false, new[] { MacPermission.Accessibility })]
    [InlineData(true,  false, true,  new[] { MacPermission.InputMonitoring })]
    [InlineData(false, true,  true,  new[] { MacPermission.Accessibility })]
    [InlineData(false, false, true,  new[] { MacPermission.Accessibility, MacPermission.InputMonitoring })]
    public void Missing_keyboard_permissions(bool accessibility, bool inputMonitoring, bool inputMonitoringRequired, MacPermission[] expected) =>
        Assert.Equal(expected, MacPermissions.MissingForKeyboard(accessibility, inputMonitoring, inputMonitoringRequired));

    [Theory]
    [InlineData(MacPermission.Accessibility,   "Accessibility",    "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")]
    [InlineData(MacPermission.InputMonitoring, "Input Monitoring", "x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent")]
    [InlineData(MacPermission.AppManagement,   "App Management",   "x-apple.systempreferences:com.apple.preference.security?Privacy_AppBundles")]
    public void Each_permission_has_its_name_and_its_settings_list(MacPermission permission, string name, string url)
    {
        Assert.Equal(name, MacPermissions.DisplayName(permission));
        Assert.Equal(url, MacPermissions.SettingsUrl(permission));
    }

    [Fact]
    public void Nothing_missing_means_no_notice() => Assert.Null(MacPermissions.KeyboardNotice(Array.Empty<MacPermission>()));

    [Fact]
    public void The_notice_names_only_what_is_missing_stays_up_and_has_a_button_per_permission()
    {
        var notice = MacPermissions.KeyboardNotice(new[] { MacPermission.Accessibility })!;

        Assert.Equal("ETS2LA.Mac.KeyboardPermission", notice.Id);
        Assert.Contains("Accessibility", notice.Content);
        Assert.DoesNotContain("Input Monitoring", notice.Content);
        Assert.Contains("restart ETS2LA", notice.Content);
        Assert.Equal(0, notice.CloseAfter);                       // stays until dismissed
        Assert.Equal(NotificationLevel.Warning, notice.Level);
        Assert.Single(notice.Actions);
        Assert.Equal("Open Accessibility settings", notice.Actions[0].Label);
    }

    [Fact]
    public void Both_missing_gives_two_buttons()
    {
        var notice = MacPermissions.KeyboardNotice(new[] { MacPermission.Accessibility, MacPermission.InputMonitoring })!;
        Assert.Equal(new[] { "Open Accessibility settings", "Open Input Monitoring settings" }, notice.Actions.Select(a => a.Label));
    }

    [Theory]
    [InlineData(typeof(UnauthorizedAccessException), "/Games/Euro Truck Simulator 2.app/Contents/MacOS/plugins", true)]
    [InlineData(typeof(UnauthorizedAccessException), "/tmp/plugins", false)]
    [InlineData(typeof(IOException),                 "/Games/Euro Truck Simulator 2.app/Contents/MacOS/plugins", false)]
    public void Only_a_refused_write_inside_an_app_is_an_app_management_denial(Type exception, string path, bool expected) =>
        Assert.Equal(expected, MacPermissions.IsAppManagementDenial((Exception)Activator.CreateInstance(exception)!, path));
}

public class MacBundleTests
{
    [Theory]
    [InlineData("/Applications/ETS2LA.app/Contents/MacOS/ETS2LA", "/Applications/ETS2LA.app")]
    [InlineData("/Users/x/My Apps/ETS2LA.app/Contents/MacOS/ETS2LA", "/Users/x/My Apps/ETS2LA.app")]
    [InlineData("/repo/ETS2LA/bin/Debug/net10.0/ETS2LA", null)]
    [InlineData("/a/b.app/Contents/MacOS/sub/ETS2LA", null)]
    [InlineData(null, null)]
    public void Bundle_path_comes_from_the_executable_path(string? executable, string? expected) =>
        Assert.Equal(expected, MacBundle.PathFromExecutable(executable));

    [Fact]
    public void A_bundled_app_restarts_by_reopening_the_bundle_as_a_new_instance()
    {
        var info = MacBundle.RestartCommand("/Applications/ETS2LA.app/Contents/MacOS/ETS2LA", 42);
        Assert.Equal("/usr/bin/open", info.FileName);
        Assert.Equal(new[] { "-n", "/Applications/ETS2LA.app", "--args", "--restart-parent-process-id=42" }, info.ArgumentList);
        Assert.False(info.UseShellExecute);
    }

    [Fact]
    public void An_unbundled_build_restarts_the_executable_as_before()
    {
        var info = MacBundle.RestartCommand("/repo/ETS2LA/bin/Debug/net10.0/ETS2LA", 42);
        Assert.Equal("/repo/ETS2LA/bin/Debug/net10.0/ETS2LA", info.FileName);
        Assert.Equal(new[] { "--restart-parent-process-id=42" }, info.ArgumentList);
        Assert.True(info.UseShellExecute);
    }
}
```

Added to `MacSdkInstallTests` (it already builds a fake game folder in its constructor: `_installation`, `_plugins`, `Version`):

```csharp
[Fact]
public void A_refused_install_says_to_allow_ETS2LA_under_App_Management()
{
    // A read-only executable folder gives the same exception type as macOS's App Management refusal.
    string executableFolder = Path.GetDirectoryName(_plugins)!;
    File.SetUnixFileMode(executableFolder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    try
    {
        Assert.False(_installation.InstallSDK(Version));

        var notice = NotificationHandler.Current.GetActiveNotifications().Single(n => n.Id == "ETS2LA.Game.SDK.Install.Error");
        Assert.Contains("App Management", notice.Content);
        Assert.Equal("Open App Management settings", notice.Actions.Single().Label);
    }
    finally
    {
        File.SetUnixFileMode(executableFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
```

- [ ] **Step 2: Run them to see them fail**

Run: `Mac/test.sh --filter "MacPermissionsTests|MacBundleTests|MacSdkInstallTests"`
Expected: build errors for the missing types; after stubbing, the new SDK test fails because the content is the bare "Access to the path … is denied".

- [ ] **Step 3: Implement `MacPermissions` and `MacBundle`**

Notice texts: keyboard — title `Keyboard bindings are off`, content `ETS2LA needs the <names joined with " and "> permission to see key presses. Switch on ETS2LA in that list, then restart ETS2LA.` App Management — title `SDK Installation Failed`, content `macOS did not let ETS2LA change <gameName>'s files. Allow ETS2LA under Privacy & Security → App Management, then try again.`, level `Danger`, `CloseAfter = 0`, one action `Open App Management settings`. Every action calls `OpenSettings` for its permission. All user-facing strings go through the translation function like the rest of the file's project.

- [ ] **Step 4: Wire them in (each inside `#if MACOS`)**

- `ETS2LA/Program.cs`, in the backend start-up task: send `MacPermissions.KeyboardNotice(MacPermissions.MissingForKeyboard(IsAccessibilityGranted(), IsInputMonitoringGranted(), InputMonitoringRequired))` when it is not null.
- `ETS2LA.Controls/Linux/SDL3ControlsBackend.cs`: the hook's failure handler logs `Keyboard bindings are unavailable: <base exception message>` instead of the fixed sentence naming both permissions.
- `ETS2LA.Game/Installation.cs`, both `catch` blocks: when `MacPermissions.IsAppManagementDenial(ex, SDKDestinationPath)`, send `AppManagementNotice` (with the install block's notification id, respectively the uninstall block's) and log the same sentence; otherwise today's behaviour.
- `ETS2LA.UI/Utils.cs`, `Restart()`: start `MacBundle.RestartCommand(<current executable path>, <current process id>)`.

- [ ] **Step 5: Run the tests**

Run: `Mac/test.sh`
Expected: all pass.

- [ ] **Step 6: Check in the installed app**

Run: `Mac/app.sh`, `open /Applications/ETS2LA.app`, then read the log and macOS's permission log (`/usr/bin/log show --last 2m --predicate 'subsystem == "com.apple.TCC"'`, lines for the new process).
Expected: the permission requests name `local.ets2la.mac` as the subject, not a terminal. If Accessibility is not granted yet, the log has `Keyboard bindings are unavailable: …` with the real reason, and (by hand, screenshot or the owner in Task 6) the notice is in the window.

- [ ] **Step 7: Commit** (`Mac: name the missing permission; restart reopens the app`), push.

---

### Task 6: Acceptance with the owner, and the write-ups

**Files:**
- Modify: `Mac/README.md`, `ETS2LA.Game/Mac/MacPermissions.cs` (only if step 3 says so)
- Create: `Mac/stage-one-results.md`

- [ ] **Step 1: Everything automated, once more**

Run: `Mac/test.sh`, `Mac/plugins/check.sh Assets/SDKs/1.62/Mac`, `Mac/smoke.sh`, `Mac/app.sh`, `Mac/app-check.sh --launch /Applications/ETS2LA.app`.
Expected: all pass.

- [ ] **Step 2: Owner starts the app from Finder (spec acceptance 1–4)**

Owner checks: Dock icon and name; system title bar, dragging, resizing, full screen; no Windows-style buttons; the three menus; ⌘Q, ⌘W, ⌘M, ⌘H; copy and paste in a text field.

- [ ] **Step 3: Permissions (spec acceptance 5–7)**

1. With nothing granted: the notice names Accessibility and its button opens that list.
2. Owner switches on **only** Accessibility for ETS2LA, restarts from the app's own restart (spec acceptance 8: it comes back as the same app, one Dock icon), binds a key.
   - Works → `InputMonitoringRequired` stays `false`.
   - Does not work → set it to `true`, rebuild; the notice must now name Input Monitoring; owner grants it; binding works. Ledger the outcome either way.
3. Implementer runs `Mac/app.sh` again; owner binds a key again without granting anything. If macOS asks again, **stop and tell the owner** (global constraint).
4. Owner installs the game plugins from the app: before App Management is granted the message names it; after granting, the install succeeds.

- [ ] **Step 4: In the game (spec acceptance 9, Review Focus 1)**

Owner runs the Mac Output Test plugin from the app: the truck steers, drives and brakes as in stage one. During a second run the owner quits from the Dock (right-click → Quit): the wheel centres, and the log ends with `Controls released.` If not, apply the `atexit` fallback from Task 4, step 8.
Then the stage-one points still open: lane assist on a motorway, restarting the game while ETS2LA stays open, opening every settings page.

- [ ] **Step 5: Write-ups**

- `Mac/README.md`: "What works" matches what was actually seen; the permissions section describes the app (one entry named ETS2LA, which lists, restart after granting).
- `Mac/stage-one-results.md`: one line per stage-one acceptance point with how it was verified (key bindings: through the app), the steering direction, the driving-plugin findings, surprises (App Management, the two keyboard lists).
- `Mac/TestPlugin/install.sh --remove` unless the owner wants to keep the test plugin.

- [ ] **Step 6: Commit** (`Mac: acceptance results and README for the app`), push. Confirm `git push origin` still fails and no pull request exists upstream (spec acceptance 10).
