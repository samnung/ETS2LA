# The in-game overlay on macOS, part 1 (window and panels): Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** On macOS, ETS2LA's existing overlay panels show on top of Euro Truck Simulator 2 in full screen, click-through, without ETS2LA losing any of its Mac-app behaviour.

**Architecture:** Under `MACOS` the overlay stops using GLFW. It makes one borderless, transparent, non-activating Cocoa panel with an OpenGL 3.2 core context through the Objective-C runtime, feeds ImGui its display size and mouse itself, and keeps ImGui, ImPlot, the OpenGL renderer backend, the panels and the road-drawing code unchanged. The existing render thread stays as the clock; every frame's body runs on the main thread. The panel covers the game's window and is shown only while the game is the front app.

**Tech Stack:** .NET 10, C#, Hexa.NET.ImGui 2.2.9 with `ImGuiImplOpenGL3`, Hexa.NET.OpenGL3, AppKit / CoreGraphics / libdispatch through P/Invoke, xunit (`Mac/Tests`), bash checks (`Mac/smoke.sh`, `Mac/app-check.sh`).

**Spec:** `docs/superpowers/specs/2026-12-01-macos-overlay-design.md` (part 1 only; part 2, the camera plugin, gets its own plan after the owner has accepted part 1).

## Global Constraints

- Every source change sits inside a `MACOS` branch or an equivalent build condition. Windows and Linux compile exactly the code they compile today.
- `ETS2LA.Networking/Plugins/classes.cs` is not edited.
- `ETS2LA.Overlay` must not reference `ETS2LA.UI`.
- Nothing of GLFW is initialised on macOS: no call into `Hexa.NET.GLFW` or `Hexa.NET.ImGui.Backends.GLFW` may execute there.
- The app's delegate and `MacAppLifecycle` are not touched. Quit from the menu, the Dock, ⌘Q, the close button and a signal behave as now and the log ends with `Controls released.`.
- The overlay window never becomes key or main and never activates ETS2LA.
- The builder never starts, stops or brings the game to the front, never closes the owner's ETS2LA, never attaches a debugger to the game, never reads its memory from outside.
- Tests and launch checks run only through `Mac/test.sh`, `Mac/smoke.sh`, `Mac/app-check.sh`, and only while neither the game nor ETS2LA is running. If one is running, ask the owner to close it; do not close it.
- The fork is public: no signing identity, real names, company names or home-folder paths in committed files or commit messages.
- Push only to remote `fork`, branch `macos-support`. Never upstream, never `main`, no pull request, no issue.
- Before every commit: `git checkout -- ETS2LA.Translations/Localization`.
- Commit messages end with the two attribution lines used on this branch.
- No telemetry, no self-update on macOS (unchanged).

## Decisions this plan makes beyond the spec

Each goes into the ledger as a `Ruling:` when its task starts.

1. `OverlayHandler` is declared `partial` on macOS only (`#if MACOS public partial class … #else public class … #endif`), so the Mac loop can live in its own file and still reach the handler's private state. Cost if wrong: none at run time; an unusual-looking declaration.
2. A development switch, environment variable `ETS2LA_OVERLAY_FOLLOW=<process name>`, makes the overlay follow that process's window instead of the game's. `Mac/app-check.sh --launch` uses it (following ETS2LA itself) so showing, drawing and quitting-while-drawing are checked without the game. Cost if wrong: a few lines of check-only code in the app.
3. The texture that world-placed panels are rendered into (`ARWindowBuffer`, fixed 1280 x 720) is left alone: it has a size of its own and assumes nothing about the screen. The spec's "Sharpness" paragraph names it; this plan treats that as a slip. Cost if wrong: world-placed panels a little soft, visible only in part 2.
4. The once-a-second check of where the game is runs on the main thread.
5. The mouse is read by polling (`NSEvent.mouseLocation`, `NSEvent.pressedMouseButtons`), the wheel through a `scrollWheel:` method on the panel's content view.

## Review Focus

1. **Game on a second display** (left of or above the primary, other scale): the overlay lands on the game's window, not on the primary screen. → Task 1 tests `ToCocoa` with negative coordinates and `ScreenFor`.
2. **The game's small launch window, then full screen**: the overlay follows the change of size and the drawing surface follows the window. → Task 1 test `GameWindow` picks the biggest on-screen window; Task 4 step 3 requires the context update on every frame change; owner check in Task 5.
3. **Interaction left switched on when the game goes away**: a hidden overlay must not swallow clicks, and must not show a dimmed screen over the desktop. → Task 1 test `AcceptsMouse`.
4. **Quitting while a frame is being drawn**: the app ends within its limit and releases the controls. → Task 4 launch check quits while the overlay is showing.
5. **The overlay following a process that owns the overlay window itself** (the development switch, and any future case where the game is ETS2LA's own process tree): the overlay must not pick its own window. → Task 1 test `GameWindow` ignores an excluded window number.

---

### Task 1: Where the overlay goes (pure logic)

**Files:**
- Create: `ETS2LA.Overlay/Mac/MacOverlayPlacement.cs` (whole file inside `#if MACOS`; uses only the base library)
- Modify: `Mac/Tests/ETS2LA.Mac.Tests.csproj` (link the file, as `MacMenuLayout.cs` is linked)
- Test: `Mac/Tests/MacOverlayPlacementTests.cs`

**Interfaces:**
- Produces (namespace `ETS2LA.Overlay.Mac`, all `internal`):
  - `readonly record struct MacRect(double X, double Y, double Width, double Height)`
  - `readonly record struct MacWindowInfo(int WindowNumber, int OwnerPid, int Layer, bool OnScreen, MacRect Bounds)` — `Bounds` in CoreGraphics coordinates (origin top-left of the primary screen, y down)
  - `static class MacOverlayPlacement` with
    - `static readonly string[] GameProcessNames = { "eurotrucks2", "amtrucks" }`
    - `const int WindowLevel = 1000`
    - `static MacRect? GameWindow(IEnumerable<MacWindowInfo> windows, IReadOnlyCollection<int> gamePids, int excludeWindowNumber = 0)` — biggest (by area) on-screen window with positive size owned by one of the pids, never `excludeWindowNumber`
    - `static bool ShouldShow(bool gameIsFrontApp, MacRect? gameWindow)`
    - `static bool AcceptsMouse(bool interacting, bool shown)`
    - `static MacRect ToCocoa(MacRect cg, double primaryScreenHeight)` — Cocoa coordinates (origin bottom-left of the primary screen, y up)
    - `static int ScreenFor(MacRect windowCocoa, IReadOnlyList<MacRect> screenFramesCocoa)` — index of the screen containing the window's centre, 0 when none does
    - `static double TopInset(MacRect windowCocoa, MacRect screenCocoa, double safeAreaTop)` — how far the window reaches into the screen's top safe area, 0…`safeAreaTop`
    - `static (float X, float Y) MouseInWindow(double mouseX, double mouseY, MacRect windowCocoa)` — ImGui coordinates (origin top-left of the window, y down)

- [ ] **Step 1: Write the failing tests**

```csharp
using ETS2LA.Overlay.Mac;

public class MacOverlayPlacementTests
{
    static MacWindowInfo W(int number, int pid, bool onScreen, double x, double y, double w, double h, int layer = 0)
        => new(number, pid, layer, onScreen, new MacRect(x, y, w, h));

    [Fact] public void The_game_window_is_the_biggest_one_on_screen()
    {
        var windows = new[] { W(1, 7, false, 0, 0, 2056, 39), W(2, 7, true, 628, 224, 800, 552), W(3, 7, true, 0, 0, 2056, 1329, 25) };
        Assert.Equal(new MacRect(0, 0, 2056, 1329), MacOverlayPlacement.GameWindow(windows, new[] { 7 }));
    }
    [Fact] public void Windows_that_are_off_screen_do_not_count()
        => Assert.Equal(new MacRect(628, 224, 800, 552), MacOverlayPlacement.GameWindow(
               new[] { W(1, 7, false, 0, 0, 2056, 1329, 25), W(2, 7, true, 628, 224, 800, 552) }, new[] { 7 }));
    [Fact] public void Windows_of_other_processes_do_not_count()
        => Assert.Null(MacOverlayPlacement.GameWindow(new[] { W(1, 8, true, 0, 0, 2056, 1329) }, new[] { 7 }));
    [Fact] public void A_window_without_a_size_does_not_count()
        => Assert.Null(MacOverlayPlacement.GameWindow(new[] { W(1, 7, true, 0, 0, 0, 0) }, new[] { 7 }));
    [Fact] public void No_game_process_means_no_game_window()
        => Assert.Null(MacOverlayPlacement.GameWindow(new[] { W(1, 7, true, 0, 0, 100, 100) }, Array.Empty<int>()));
    [Fact] public void The_overlays_own_window_is_never_the_game_window()
        => Assert.Equal(new MacRect(10, 10, 300, 200), MacOverlayPlacement.GameWindow(
               new[] { W(5, 7, true, 0, 0, 2056, 1329, 1000), W(6, 7, true, 10, 10, 300, 200) }, new[] { 7 }, excludeWindowNumber: 5));

    [Theory]
    [InlineData(true, true, true)] [InlineData(true, false, false)]
    [InlineData(false, true, false)] [InlineData(false, false, false)]
    public void The_overlay_shows_only_with_the_game_in_front_and_on_screen(bool front, bool hasWindow, bool expected)
        => Assert.Equal(expected, MacOverlayPlacement.ShouldShow(front, hasWindow ? new MacRect(0, 0, 10, 10) : null));

    [Theory]
    [InlineData(true, true, true)] [InlineData(true, false, false)] [InlineData(false, true, false)]
    public void A_hidden_overlay_never_takes_the_mouse(bool interacting, bool shown, bool expected)
        => Assert.Equal(expected, MacOverlayPlacement.AcceptsMouse(interacting, shown));

    [Fact] public void Screen_coordinates_are_flipped_for_Cocoa()
        => Assert.Equal(new MacRect(628, 553, 800, 552), MacOverlayPlacement.ToCocoa(new MacRect(628, 224, 800, 552), 1329));
    [Fact] public void A_window_on_a_display_above_and_left_of_the_primary_keeps_its_place()
        => Assert.Equal(new MacRect(-1920, 1329, 1920, 1080), MacOverlayPlacement.ToCocoa(new MacRect(-1920, -1080, 1920, 1080), 1329));

    [Fact] public void The_screen_is_the_one_holding_the_windows_centre()
    {
        var screens = new[] { new MacRect(0, 0, 2056, 1329), new MacRect(-1920, 1329, 1920, 1080) };
        Assert.Equal(1, MacOverlayPlacement.ScreenFor(new MacRect(-1920, 1329, 1920, 1080), screens));
        Assert.Equal(0, MacOverlayPlacement.ScreenFor(new MacRect(0, 0, 2056, 1329), screens));
        Assert.Equal(0, MacOverlayPlacement.ScreenFor(new MacRect(9000, 9000, 10, 10), screens));
    }

    [Theory]
    [InlineData(0, 1329, 38, 38)]     // full screen under a 38-point notch strip
    [InlineData(0, 1291, 38, 0)]      // ends exactly below the strip
    [InlineData(0, 1310, 38, 19)]     // reaches half way in
    [InlineData(0, 1329, 0, 0)]       // screen without a notch
    public void Top_edge_items_move_down_by_what_the_notch_strip_covers(double y, double height, double safeTop, double expected)
        => Assert.Equal(expected, MacOverlayPlacement.TopInset(new MacRect(0, y, 2056, height), new MacRect(0, 0, 2056, 1329), safeTop));

    [Fact] public void The_mouse_is_reported_from_the_windows_top_left()
        => Assert.Equal((100f, 50f), MacOverlayPlacement.MouseInWindow(728, 1055, new MacRect(628, 553, 800, 552)));
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `Mac/test.sh --filter MacOverlayPlacementTests`
Expected: build error, `MacOverlayPlacement` not found.

- [ ] **Step 3: Implement `MacOverlayPlacement.cs` and link it into the test project**

- [ ] **Step 4: Run to verify they pass, then the whole suite**

Run: `Mac/test.sh --filter MacOverlayPlacementTests`, then `Mac/test.sh`
Expected: all pass (79 existing tests plus the new ones).

- [ ] **Step 5: Commit** — `Mac overlay: where the overlay goes and when it shows`

---

### Task 2: Asking macOS (native calls)

**Files:**
- Create: `ETS2LA.Overlay/Mac/MacNative.cs` — the P/Invoke declarations this plan needs (`libobjc`, CoreGraphics, CoreFoundation, libdispatch, `dlsym` on the OpenGL framework). `#if MACOS`.
- Create: `ETS2LA.Overlay/Mac/MacMainThread.cs`
- Create: `ETS2LA.Overlay/Mac/MacSystem.cs`
- Modify: `Mac/Tests/ETS2LA.Mac.Tests.csproj` (link the three files)
- Test: `Mac/Tests/MacSystemTests.cs`

**Interfaces:**
- Consumes: `MacRect`, `MacWindowInfo` from Task 1.
- Produces (namespace `ETS2LA.Overlay.Mac`, `internal`):
  - `static class MacMainThread { static bool IsMainThread { get; } static void Run(Action work); }` — `Run` executes `work` on the main thread and returns when it has finished; inline when already there; an exception thrown by `work` is rethrown to the caller. It must not be called while the main thread waits for the calling thread.
  - `readonly record struct MacScreen(MacRect Frame, double SafeAreaTop, double Scale, int RefreshRate)` — `Frame` in Cocoa coordinates
  - `static class MacSystem` with
    - `static List<MacWindowInfo> ListWindows()` — every window the system lists, on screen or not
    - `static int FrontAppPid()` — 0 when unknown
    - `static List<int> PidsOf(IEnumerable<string> processNames)`
    - `static List<MacScreen> Screens()` — primary first
  - None of `MacSystem`'s members needs the main thread or a running event loop.

- [ ] **Step 1: Write the failing tests**

```csharp
using ETS2LA.Overlay.Mac;

public class MacSystemTests
{
    [Fact] public void The_window_list_has_windows_with_owners()
    {
        var windows = MacSystem.ListWindows();
        Assert.NotEmpty(windows);
        Assert.All(windows, w => Assert.True(w.OwnerPid > 0 && w.WindowNumber > 0));
        Assert.Contains(windows, w => w.OnScreen && w.Bounds.Width > 0 && w.Bounds.Height > 0);
    }
    [Fact] public void There_is_a_primary_screen_with_a_size_and_a_scale()
    {
        var screens = MacSystem.Screens();
        Assert.NotEmpty(screens);
        Assert.True(screens[0].Frame.Width > 0 && screens[0].Frame.Height > 0);
        Assert.Equal(0, screens[0].Frame.X); Assert.Equal(0, screens[0].Frame.Y);
        Assert.InRange(screens[0].Scale, 1, 3);
        Assert.InRange(screens[0].RefreshRate, 24, 480);
        Assert.InRange(screens[0].SafeAreaTop, 0, 100);
    }
    [Fact] public void Some_app_is_in_front() => Assert.True(MacSystem.FrontAppPid() > 0);
    [Fact] public void This_process_is_found_by_its_name()
        => Assert.Contains(Environment.ProcessId, MacSystem.PidsOf(new[] { System.Diagnostics.Process.GetCurrentProcess().ProcessName }));
    [Fact] public void A_name_nothing_runs_under_gives_no_pids()
        => Assert.Empty(MacSystem.PidsOf(new[] { "no-such-process-ets2la-test" }));
    [Fact] public void A_test_thread_is_not_the_main_thread() => Assert.False(MacMainThread.IsMainThread);
}
```

`MacMainThread.Run` has no unit test: the test process has no main event loop to run the work, so a call would never return. It is exercised by Task 3's launch check.

- [ ] **Step 2: Run to verify they fail** — `Mac/test.sh --filter MacSystemTests` → build error, `MacSystem` not found.
- [ ] **Step 3: Implement the three files and link them.** `Run` uses the system's main dispatch queue (`dispatch_sync_f` on the exported `_dispatch_main_q`), with the callback delegate held in a static field.
- [ ] **Step 4: Run to verify they pass, then the whole suite** — `Mac/test.sh --filter MacSystemTests`, `Mac/test.sh` → all pass.
- [ ] **Step 5: Commit** — `Mac overlay: window list, front app, screens, main thread`

---

### Task 3: The overlay starts on macOS (window, context, one hidden frame)

**Files:**
- Create: `ETS2LA.Overlay/Mac/MacOverlayWindow.cs`, `ETS2LA.Overlay/Mac/MacGLContext.cs`, `ETS2LA.Overlay/Mac/OverlayHandler.Mac.cs` (all `#if MACOS`)
- Modify: `ETS2LA.Overlay/Overlay.cs` — only inside build conditions: the class declaration (ruling 1); `OverlayWidth`, `OverlayHeight`, `OverlayMonitorRefreshRate` under `MACOS`; the `MACOS` branch of `RenderLoop`; the GLFW parts of `InitImGui`; the vision-cameras window in the constructor
- Modify: `Mac/smoke.sh`, `Mac/app-check.sh`

**Interfaces:**
- Consumes: Task 1 and Task 2.
- Produces:
  - `internal sealed class MacOverlayWindow : IDisposable` — every member main thread only:
    `static MacOverlayWindow Create()`; `int WindowNumber`; `MacRect Frame`; `void SetFrame(MacRect cocoa)` (also updates the OpenGL surface); `void Show()` (order front without activating); `void Hide()`; `bool AcceptsMouse { set; }`; `bool VisibleToSystem`; `(int Width, int Height) FramebufferSize`; `void MakeCurrent()`; `void SwapBuffers()`; `(double X, double Y) MouseLocation()`; `int PressedButtons()` (bit 0 left, bit 1 right, bit 2 middle); `float TakeScroll()` (wheel movement since the last call).
  - `internal sealed class MacGLContext : HexaGen.Runtime.IGLContext` over a `MacOverlayWindow`; function addresses come from the OpenGL framework.
  - In `OverlayHandler` (Mac partial): `private void RunMac()`; fields `macWidth`, `macHeight`, `macRefreshRate`, `macTopInset` (floats, in points) read by the three size properties.

**Window properties (exact):** `NSPanel`; style mask borderless + non-activating panel; not opaque; clear background; no shadow; level `MacOverlayPlacement.WindowLevel`; collection behaviour: can join all Spaces, full-screen auxiliary, stationary, ignores cycle; ignores mouse events; hides on deactivate = no; released when closed = no. Content view: a runtime subclass of `NSView` (`ETS2LAOverlayView`) with `scrollWheel:` and `wantsBestResolutionOpenGLSurface` on. Pixel format: OpenGL profile 3.2 core, colour 24, alpha 8, double buffer, accelerated. Context: surface opacity 0, swap interval 0.

**Log lines (exact text, English):**
- `The overlay is ready.` (Info) after the hidden frame below has been drawn
- `The overlay could not start: {reason}` (Warn)
- the existing `Overlay is disabled in settings, skipping initialization.` when "Disable overlay" is set

- [ ] **Step 1: Make the checks expect the overlay (they fail first)**

`Mac/smoke.sh`: replace the check for `The overlay is not available on macOS yet.` with one that fails unless the app log contains `The overlay is ready.` (reason text: `the overlay did not start`), and update the comment at the top. `Mac/app-check.sh`: in launch 1, add the same condition (reason: `the overlay did not start (see $APP_LOG)`).

- [ ] **Step 2: Run to verify it fails**

Run: `Mac/smoke.sh`
Expected: `FAIL: the overlay did not start`.

- [ ] **Step 3: Implement**

`RunMac()`, in this order:
0. `Monitors` and `MonitorModes` become empty lists (the Display settings page reads them), whatever happens next.
1. "Disable overlay" set → log the existing line, `AR = new ARRenderer(null)`, return.
2. On the main thread: create the window (hidden, 640 x 480 at 0,0), make its context current, build `gl = new GL(new MacGLContext(window))`, run `InitImGui()`.
3. On the main thread: draw one complete frame into the hidden window (the frame body of Task 4 step 3, with a display size of 640 x 480) and swap. This proves ImGui, the renderer backend and the context work before anything is shown. That frame also creates `AR = new ARRenderer(gl)`: plugins register their road-drawing callbacks as soon as they are enabled, which can be long before the game is in front, so `AR` must not stay null while the overlay is hidden.
4. Log `The overlay is ready.`.
5. Any exception in 2–3: log `The overlay could not start: …`, dispose what exists, `AR = new ARRenderer(null)`, `Monitors`/`MonitorModes` empty lists, return. ETS2LA carries on as it does today.

`InitImGui()` on macOS: no call into GLFW or its ImGui backend; the scale applied to style and fonts is 1 (Retina is handled by the framebuffer scale, Task 4); `ViewportsEnable` is never set; `ImGuiImplOpenGL3` is initialised exactly as on the other platforms.

Constructor on macOS: `VisionCamerasWindow` is not added.

- [ ] **Step 4: Run to verify it passes**

Run: `Mac/smoke.sh`
Expected: `PASS`.
Run: `Mac/test.sh`
Expected: all pass.

- [ ] **Step 5: Build the app and run the launch checks**

Run: `Mac/app.sh` (builds, signs, installs, runs the static check), then `Mac/app-check.sh --launch /Applications/ETS2LA.app`
Expected: passes; both quits still end with `Controls released.`; no crash report for ETS2LA appears in `~/Library/Logs/DiagnosticReports` from this run.

- [ ] **Step 6: Commit** — `Mac overlay: own window and OpenGL context instead of GLFW`

---

### Task 4: Showing over the game, following it, the mouse

**Files:**
- Modify: `ETS2LA.Overlay/Mac/OverlayHandler.Mac.cs`
- Modify: `ETS2LA.Overlay/Overlay.cs` — `OnUIRender`: under `MACOS`, the two items the overlay pins to the top edge (the "Interaction Mode" list and the frame-rate readout) use `10 + macTopInset` for their y
- Modify: `Mac/app-check.sh`

**Interfaces:**
- Consumes: everything above.
- Produces: environment variable `ETS2LA_OVERLAY_FOLLOW` (ruling 2): when set and not empty, its value replaces `MacOverlayPlacement.GameProcessNames`.

**Log lines (exact text, English, Info, once per change, never per frame):**
- `The overlay is showing over the game ({width} x {height} points, scale {scale}).`
- `The overlay is hidden: the game is not in front.`
- `The overlay is visible to macOS: {yes|no}.` — once, two seconds after each time it starts showing

- [ ] **Step 1: Make the launch check expect a showing overlay (fails first)**

In `Mac/app-check.sh`, launch 2 (the ordinary quit) starts the app with `--env ETS2LA_OVERLAY_FOLLOW=ETS2LA` and, before quitting, fails unless the log contains `The overlay is showing over the game (` and `The overlay is visible to macOS: yes.` (reasons: `the overlay did not show over the window it was told to follow`, `macOS did not report the overlay as visible`). The quit then happens while the overlay is drawing, and must still end with `Controls released.`.

- [ ] **Step 2: Run to verify it fails**

Run: `Mac/app-check.sh --launch /Applications/ETS2LA.app`
Expected: fails with `the overlay did not show over the window it was told to follow`.

- [ ] **Step 3: Implement the loop**

After `The overlay is ready.`, the render thread loops until `shutdown`:

- **About once a second, on the main thread:** pids = `MacSystem.PidsOf(names)`; `game = GameWindow(ListWindows(), pids, window.WindowNumber)`; `show = ShouldShow(pids.Contains(FrontAppPid()), game)`. When showing: frame = `ToCocoa(game, primary height)`; if it differs from the window's, `SetFrame`; screen = `Screens()[ScreenFor(frame, …)]`; set `macWidth`, `macHeight` (the frame's size in points), `macRefreshRate`, `macTopInset = TopInset(frame, screen.Frame, screen.SafeAreaTop)`. On a change of `show`: `Show()` or `Hide()` and the log line.
- **While hidden:** no frame is drawn; sleep until the next check.
- **While showing, each frame, on the main thread** (pacing as on the other platforms: the frame-limit setting, else the screen's refresh rate):
  1. `window.AcceptsMouse = AcceptsMouse(isInteracting, shown)`; set the dimming target as the shared loop does.
  2. Give ImGui: `DisplaySize` = the frame in points; `DisplayFramebufferScale` = framebuffer size ÷ points, read every frame; `DeltaTime`; when interacting, mouse position (`MouseInWindow`), the three buttons and the wheel; otherwise a mouse position of "nowhere".
  3. `ImGuiImplOpenGL3.NewFrame()`, `ImGui.NewFrame()`, viewport = framebuffer size, AR render (same conditions as the shared loop), `OnUIRender()`, `ImGui.Render()`, clear with the dimming alpha, viewport = framebuffer size again, `AR.RenderShaders()`, `RenderDrawData`, swap. The same try/catch-and-log around AR and UI rendering as the shared loop; frame-time bookkeeping as the shared loop.
- **On leaving the loop:** nothing is waited for on the main thread; if the main thread can still run work, the window is hidden and disposed there.

The first frame after showing creates `AR = new ARRenderer(gl)` if it does not exist, as the shared loop does.

- [ ] **Step 4: Run to verify it passes**

Run: `Mac/app.sh`, then `Mac/app-check.sh --launch /Applications/ETS2LA.app`
Expected: passes.
Run: `Mac/test.sh`, `Mac/smoke.sh`
Expected: all pass.

- [ ] **Step 5: Commit** — `Mac overlay: show over the game, follow its window, mouse in interaction mode`

---

### Task 5: Documents, and the owner's check in the game

**Files:**
- Modify: `Mac/README.md` (the overlay leaves "not there on macOS"; a section "The overlay": what shows, when it hides, full screen only, mouse only, the interaction control, the development switch; road drawings still missing until part 2)
- Modify: `Mac/stage-one-results.md` (a section for the overlay with the results below; the native-library table: GLFW "not used on macOS", OpenGL added)
- Modify: `ETS2LA.UI/Pages/Onboarding/Steps/OverlayStep.razor`, `ETS2LA.UI/Pages/Settings/Display.razor` only if a statement there is wrong on macOS, and then only inside a `MACOS` condition

- [ ] **Step 1: Write the README and results sections** (results filled in after step 3).

- [ ] **Step 2: Push** — `git push fork macos-support`.

- [ ] **Step 3: One session in the game, by the owner.** Ask the owner, in one message, to: start ETS2LA, then start the game and load into the truck with Lane Assist and Adaptive Cruise Control enabled, and report on the spec's acceptance points 2 to 8, each as a line they can answer: panels visible; whether the game picture has bars at any edge; anything hidden by the notch; game input and smoothness; text sharpness; switching away and back; closing and restarting the game with ETS2LA open; interaction with the game's menu open (drag, close, reopen a panel; does the game stay); quitting ETS2LA. Afterwards read `ets2la.log` for the three overlay lines and any error.

- [ ] **Step 4: Act on what came back.**
  - A defect: fix it under TDD where a test can reach it, rebuild, ask for a re-check of that point only.
  - Clicks in interaction mode bring ETS2LA to the front: apply the spec's fallback (window stays click-through, mouse from the app's global input hook, clicks swallowed while interacting); if that fails too, record it and ask the owner whether part 1 is accepted without interaction.
  - The game is noticeably less smooth: switch the framebuffer to point resolution and ask the owner to compare.
  - Record every such decision as a `Ruling:`.

- [ ] **Step 5: Fill in the results, commit, push** — `Mac overlay: results of part 1; README`
