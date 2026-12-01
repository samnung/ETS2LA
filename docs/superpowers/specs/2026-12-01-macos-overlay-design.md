# The in-game overlay on macOS: design

Date: 2026-12-01. Follows `2026-12-01-macos-support-design.md` (the port) and
`2026-12-01-macos-app-bundle-design.md` (ETS2LA as a Mac app). This is an
unofficial fork for one person's own use; nothing here goes upstream.

Decisions marked **(author's call)** were made by the author of this document,
not by the owner. The owner sees them listed when the document is handed over.

## What the owner asked for

"it would be great if the game overlay works", and, asked what they want to
see on top of the game: "i want to see the overlay that plugin already
offers". So: the overlay as it exists on Windows and Linux, not a Mac
substitute. Between the options for the drawings on the road the owner chose
"C": a Mac build of the game-side `ets2la_plugin`, camera part only.

## What the overlay is today

`ETS2LA.Overlay` opens one transparent, undecorated, always-on-top GLFW window
over a monitor and draws into it with ImGui on OpenGL 3.2 from its own thread
(`OverlayHandler.RenderLoop`). Two kinds of content go into it:

- **Panels.** Flat ImGui windows. Built in: console, state, demo, a frame-rate
  readout. Plugins add their own with `OverlayHandler.Current.RegisterWindow`
  and draw them by calling ImGui directly, in ETS2LA's process.
- **Drawings on the road.** Plugins register a callback with
  `OverlayHandler.Current.AR` and draw lines, shapes and text at world
  positions. `ARRenderer` projects them to the screen with the game camera's
  position, rotation and projection matrix, which `CameraProvider` reads from
  128 bytes of shared memory written by `ets2la_plugin` inside the game.

Of the plugins installed on the owner's machine, Lane Assist and Adaptive
Cruise Control each register a panel and a road-drawing callback. None of the
installed plugins uses GLFW or OpenGL directly, and no panel, built in or from
a plugin, takes keyboard input.

The overlay normally lets the mouse through. The "Overlay Interaction" control
(default: right Alt, a toggle by default) makes it take the mouse so panels can
be moved, opened and closed.

On macOS none of this runs today: `RenderLoop` returns at once under `MACOS`,
with the log line "The overlay is not available on macOS yet.", and `AR` is a
renderer without a graphics context, so plugin calls are accepted and ignored.
There is no Mac build of `ets2la_plugin`, so the camera memory does not exist.

## Goals

1. With the game in front in full screen, the overlay's panels are visible on
   top of it, and the game keeps reacting to mouse and keyboard as if the
   overlay were not there.
2. The drawings on the road are visible and sit where they belong, in every
   game camera, as on Windows.
3. ETS2LA stays an ordinary Mac app: Dock icon, menus, quit and its
   "Are you sure?" question, restart, permissions, all as they are now.
4. The overlay interaction control works at least while the game shows its
   own pointer (menus, pause), without the game dropping out of view.

## Non-goals

- The rest of `ets2la_plugin` on macOS: traffic, traffic lights, navigation
  route, parked vehicles, direct ("modern") steering and pedal input. That is
  the remainder of stage two of the port and stays a separate project.
- The game in a window instead of full screen. Not checked, and panels and
  drawings may be offset by the title bar there. The rule for when the overlay
  shows (below) still keeps it off other apps in that case. **(author's call)**
- Typing into the overlay. Mouse only. **(author's call)**
- The ML vision camera windows (`MLSettings.RenderVisionCameras`). They are
  left as they are and are not checked.
- ImGui's extra operating-system windows (`SupportMultipleViewports`). Off on
  macOS whatever the setting says.
- American Truck Simulator. Nothing may be written so that it could not work
  there, but only Euro Truck Simulator 2 1.62 is tried.
- Choosing a monitor for the overlay on macOS (see "Where the window goes").

## Anti-goals

These make the work a failure even if the overlay shows:

- The game crashes, hangs or misbehaves because of the camera plugin.
- Steering stops working. (`GameOutput` switches to the "modern" path as soon
  as the shared memory `/ETS2LAPluginInput` exists; see the camera section.)
- Any change in behaviour on Windows or Linux.
- The overlay floating over the desktop or other apps when the game is not in
  front.
- ETS2LA can no longer be quit normally, or quits without releasing the
  controls.
- Anything written into the game other than files in its `plugins` folder.

## Constraints

- Every source change sits inside a `MACOS` branch or an equivalent build
  condition. `ETS2LA.Networking/Plugins/classes.cs` is not edited at all.
- The fork is public: no signing identity, real names, company names or
  home-folder paths in committed files or commit messages.
- Nothing is pushed anywhere except the `macos-support` branch of the fork.
  No pull request or issue upstream, ever.
- The game is an x86_64 program running under Rosetta; plugins loaded into it
  are x86_64. ETS2LA itself is arm64.
- Tests and the launch checks never run while the game or ETS2LA is running,
  and only through `Mac/test.sh`, `Mac/app-check.sh` and `Mac/smoke.sh`.
- Plugin authors' built files and the game's own files are not modified.
- The Mac build still sends no telemetry and does not update itself.

## Who runs the game while this is built

**(author's call)** The owner does, every time. The builder:

- never starts, stops or brings the game to the front, and never closes the
  owner's ETS2LA;
- never attaches a debugger to the game and never reads the game's memory
  from outside it. The game binary on disk may be read;
- may put trial builds of the camera plugin into the game's `plugins` folder
  while the game is closed, and reads the game's log afterwards.

So everything that needs the running game is arranged to learn as much as
possible from one session: the builder prepares, asks the owner to start the
game and do a named thing, and reads logs afterwards. The plan should aim for
few such sessions (two or three for part 1, two or three for part 2) and say
before each one what the owner is asked to do.

## What was tried before designing

**The window.** A throwaway program (not kept) showed six kinds of
transparent, click-through window over the game on the owner's machine and
recorded what macOS reported. Game: ETS2 1.62, `r_fullscreen 1`. Screen:
built-in display at 2056 x 1329 points, scale 2, with a notch 38 points high.

| Window | From | macOS: visible over the game | Owner |
|---|---|---|---|
| Plain floating window (level 3), what GLFW's "floating" gives | Dock app | No, hidden behind the game | "i did not see 1 in the game" |
| Level 1000, joins all Spaces | Dock app | Yes | not contradicted |
| Non-activating panel, level 1000, joins all Spaces | Dock app | Yes | not contradicted |
| Above the shielding level, joins all Spaces | Dock app | Yes | not contradicted |
| Level 1000 / above shielding | App without Dock icon | Yes | not contradicted |

Also found:

- The game's "full screen" is not a separate Space. It is one borderless
  window at level 25 covering the whole screen, origin 0,0, including the
  strip beside the notch. The display mode is not changed.
- When another app comes to the front, the game takes that window off the
  screen entirely.
- Showing the test windows never took the front position away from the game,
  and the owner found the game "normaly responsive" underneath.
- Not established: whether the game's picture fills that window. The game's
  config names a resolution of another shape (2100 x 1184) than the window
  (2056 x 1329), so bars or stretching are possible. See "Lining up".

**The window library.** The app as built for macOS carries two different
copies of GLFW: `libglfw.dylib` (3.5.0), which the GLFW bindings load, and a
3.4.0 copy linked into `ImGuiImplGLFW.dylib`, which ImGui's GLFW backend
uses. A window made by one is unknown to the other. Besides that, `glfwInit`
on macOS replaces the app's delegate with its own (whose answer to "may I
quit?" is no), changes the working directory, and its windows cannot take
clicks without activating the app.

**The camera.** The source of `ets2la_plugin`
(`gitlab.com/ETS2LA/ets2la_plugin`, MIT licence) already documents the camera
structures for three platforms ("W|L|A" offsets, and `__APPLE__` in its size
checks: `core_camera_u` is 0x3E0 bytes on Linux and Apple). What it lacks for
macOS is the byte pattern that locates the camera manager, the code that finds
the game's own code in memory, and the shared-memory code. None of its eleven
Linux patterns occurs in the Mac game binary. The binary is not encrypted, the
same constants are in it with different registers, and a loosened form of the
camera pattern (`48 8b ?? ?? ?? ?? ?? 8b 4? ?? 85 c0` with any register) has
four matches. The class names `camera_manager` and `core_camera` are present
as strings; function names are stripped.

## Approaches

**Where the overlay lives.** Three were considered.

1. *Keep the overlay's drawing code in ETS2LA's process and give it a window
   that works on macOS.* Chosen. Plugins draw with ImGui inside ETS2LA's
   process, so the overlay has to live there.
2. *A separate helper app that owns the overlay window.* Dropped: plugin
   drawing code cannot cross a process boundary without rewriting the plugins,
   which are other people's and are downloaded as built files.
3. *Redraw the overlay in the web interface in a transparent web window.*
   Dropped for the same reason, and it would not be "the overlay that plugin
   already offers".

**What makes the window on macOS.** **(author's call)**

- a. *GLFW, as on the other platforms.* Would need the bindings pointed at the
  3.4.0 copy inside the ImGui backend, GLFW's take-over of the app delegate
  undone after every start, and a GLFW window turned into one that does not
  activate the app. Three workarounds against a library used as a guest.
- b. *A window and OpenGL context made directly with Cocoa, with ImGui fed its
  input by the overlay itself.* Chosen. More code of our own (roughly what
  GLFW and its ImGui backend did: window, context, size, time, mouse), but
  nothing fights Photino, the window is the kind the test showed working, and
  it can take clicks without activating ETS2LA. ImGui, ImPlot, the OpenGL
  renderer backend, the panels and the road-drawing code are unchanged.
  GLFW stays exactly as it is on Windows and Linux.

**The drawings on the road.** Three were put to the owner.

- A. *Panels only.* Smallest; half the overlay missing.
- B. *Estimate the camera from telemetry* (truck position, cabin and head
  offsets). No code inside the game, but right only from the driver's seat,
  wrong in outside cameras, and the field of view would be set by hand.
- C. *Mac build of `ets2la_plugin`, camera part only.* Exact in every camera.
  Costs: a third file in the game's `plugins` folder, running inside the game;
  it may need re-finding after a game update.

The owner chose C.

## The design

It is built in two parts, as two plans, each ending with a check by the owner
in the game. Part 2 is planned after part 1 has passed, because the road
drawings are only right if the window sits exactly on the game's window, and
because part 2 can fail on its own (see Risks) without taking part 1 with it.

### Part 1: the window and the panels

**The window.** Under `MACOS` the overlay makes its own window instead of a
GLFW one: a borderless, transparent, shadowless panel of the non-activating
kind, level 1000, joining all Spaces and allowed beside full-screen windows,
left out of the window cycle and Mission Control, with an OpenGL 3.2 core
context whose surface is transparent. It is created on the main thread once
the app has finished launching. It never becomes the key or main window and
never brings ETS2LA to the front. ETS2LA keeps its Dock icon.

Nothing of GLFW is initialised on macOS. The app's delegate and the fork's
quit hook (`MacAppLifecycle`) are not touched, and quitting must behave
exactly as it does now.

**Who owns the main thread.** Windows may only be handled on the main thread,
and Photino's `[NSApp run]` holds it for good. So under `MACOS`:

- The existing render thread stays as the clock (frame pacing, frame-limit
  setting). Each frame's body, from ImGui's new frame to the buffer swap, runs
  on the main thread, and the render thread waits for it. Plugin panel and
  road-drawing callbacks therefore run on the main thread on macOS.
- How work is sent to the main thread is the builder's choice (the system's
  main dispatch queue is enough). `ETS2LA.Overlay` does not reference the UI
  project and must not start to.
- Shutting down never waits on the main thread for the render thread: quitting
  runs on the main thread, and the render thread may be waiting for it.

**What ImGui is given.** In place of ImGui's GLFW backend, the overlay sets,
each frame: the display size in points, the framebuffer scale, the time step,
and, in interaction mode only, the mouse position, buttons and wheel. No
keyboard, no gamepad, no cursor shapes. The OpenGL renderer backend
(`ImGuiImplOpenGL3`) is used as on the other platforms. `OverlayHandler`'s
public surface (`RegisterWindow`, `AR`, `Fonts`, `OverlayWidth`, …) keeps its
shape; `Monitors` and `MonitorModes` stay empty lists as they are today.

**When the overlay shows.** **(author's call)** The overlay is shown only
while both hold: the game is the front app, and the game has a window on
screen. Otherwise the overlay window is hidden and nothing is drawn. Checked
about once a second and on the system's "front app changed" notice if that is
cheap to use. This covers: game not running, another app in front, game
minimised, game closed and started again while ETS2LA stays open.

**Where the window goes.** On macOS the overlay covers the game's window, not
a monitor:

- The game's window is found in the system's window list by the game's process
  (position, size and level are available without any extra permission). The
  biggest on-screen window of that process counts.
- The overlay takes that window's position and size and follows changes.
- `OverlayWidth` and `OverlayHeight` are the overlay window's size in points,
  so plugin code that positions panels by them keeps working. The refresh rate
  comes from the screen the game is on.
- **(author's call)** Things the overlay itself pins to the top edge (the
  "Interaction Mode" list at top centre, the frame-rate readout) are moved
  down by the screen's safe-area inset when the window reaches under the
  notch, so the notch cannot hide them. Plugin panels are not moved.
- The monitor picker in Settings, Display has no effect on macOS. Whether to
  hide it there is the builder's call.

**Sharpness.** **(author's call)** The overlay is drawn at the display's full
resolution. The places that assume one pixel per point (the explicit viewport,
the shader pass for gradient lines, the texture that panels placed in the
world are rendered into) use the framebuffer size on macOS. If full resolution
costs the game noticeable frame rate, the fallback is a framebuffer at point
resolution; the owner decides by look in acceptance.

**Mouse and interaction.** Normally the window ignores the mouse entirely. In
interaction mode it accepts the mouse; being a non-activating panel, a click
on it must leave the game as the front app. The dimmed background and the
"Interaction Mode" list appear as on other platforms. If clicks turn out to
activate ETS2LA anyway, the fallback is to leave the window click-through and
feed ImGui the mouse from the global input hook the app already has,
swallowing the clicks while interacting. Interaction while driving, when the
game hides and holds the pointer, is not required. If neither way works, the
builder says so plainly; part 1 can still be accepted without interaction, on
the owner's say.

**Settings that already exist keep their meaning.** "Disable overlay" stops
the overlay from starting, as elsewhere (today the macOS branch returns before
looking at it). Frame limit, font size, "render AR", "don't render when
paused" and the interaction toggle setting apply unchanged.

**When it cannot start.** If the window, the OpenGL context or ImGui fails to
initialise, ETS2LA logs why, carries on without an overlay exactly as it does
today, and stays quittable. A failure in a plugin's drawing callback is
caught and logged as it is now and must not take the app's window down with
it, now that both share a thread.

**What the user is told.** The warning "The overlay is not available on macOS
yet." goes away (`Mac/smoke.sh` currently expects it and is changed to expect
the overlay to start). The onboarding step about the overlay and the Display
settings are read through once for statements that are wrong on macOS.

### Part 2: the camera

**The plugin.** A third game-side plugin, `libets2la_plugin.dylib`, built for
x86_64 from `ets2la_plugin` at one pinned commit plus a patch file in
`Mac/plugins/patches`, by `Mac/plugins/build.sh`, into
`Assets/SDKs/1.62/Mac`, exactly as the telemetry and controller plugins are.
`sources.txt` there names the repository, commit and authors. The existing SDK
installer copies every file in that folder, so installing and uninstalling
from Settings picks it up without change; `Mac/plugins/check.sh` and
`Mac/app-check.sh` learn about the third file.

On macOS the plugin does one thing: every frame it writes the current camera
into the shared memory `/ETS2LACameraProps`, 128 bytes, in the layout
`CameraProvider` already reads (field of view, position, sector, rotation,
projection matrix, truck position and rotation at the camera's timestamp).
Everything else in it is compiled out or switched off on macOS:

- It creates **no other shared memory**. In particular not
  `/ETS2LAPluginInput`: its existence would move ETS2LA's steering onto a path
  this plugin does not serve.
- It **never writes into the game's memory**. On macOS it only reads.

The truck position and rotation fields need the truck's physics object, which
is found by other patterns. If those are not found on macOS, the builder fills
the two fields from what the telemetry interface gives the plugin and notes
the consequence (possible slight jitter of drawings anchored to the truck).

**Finding the camera.** The address of the camera manager is found by a byte
pattern for the Mac game binary, kept in a `patterns.macos` file beside the
Windows and Linux ones. The builder derives it from the game binary on disk,
starting from the four candidates above and the class-name strings, and
confirms it with a diagnostic build of the plugin that, in one game session
started by the owner, checks every candidate with the safe reads described
next and writes what it found to the game's log.

**Not harming the game.** A wrong address must not be followed blindly.

- Every pointer on the way from the pattern to the camera is checked to point
  at readable memory with the system's memory-query calls before it is read,
  every frame. Nothing is found out by trying.
- **Permanent failures**: the pattern is not found, is found more than once,
  or the address it yields is not readable. The plugin writes one line to the
  game's log, publishes nothing and stays idle until the game is restarted.
- **"No camera right now"** (expected in the main menu, on loading screens and
  between cameras): the camera manager pointer is null, the camera list is
  empty, the index is outside the list, the current camera is null, or its
  values do not look like a camera (field of view outside a sane range,
  position not finite, rotation not of unit length, projection matrix not
  finite). The plugin writes zeros to the shared memory for that frame and
  tries again next frame. A change between "camera" and "no camera" is logged
  once per change, never once per frame.

ETS2LA already draws nothing when the camera memory is missing or all zeros:
the projection then yields no on-screen points.

**After a game update.** A changed game binary most likely means "pattern not
found": road drawings disappear, panels and driving stay. The README says what
happened and how to re-derive the pattern.

**On ETS2LA's side.** `CameraProvider` already opens `/ETS2LACameraProps` on
macOS. The only expected change is whatever part 1 left switched off for road
drawings. The page-size difference between the x86_64 game and the arm64 app
for small shared objects was handled in the port and is re-checked for this
128-byte object.

**Lining up.** Road drawings are right only if the game's picture fills the
overlay the way the projection matrix assumes. With the camera available, the
picture's shape is known from the projection matrix. If it differs from the
window's (bars or stretching), the builder corrects for it on macOS, for road
drawings only, and records how. Panels stay relative to the window.

## Acceptance

Checked by the owner in the game unless marked otherwise.

Part 1:

1. (automated, game and ETS2LA closed) `Mac/test.sh`, `Mac/plugins/check.sh`,
   `Mac/smoke.sh` and `Mac/app-check.sh --launch` pass. The launch check shows
   the overlay initialised, and both ways of quitting still end with
   "Controls released.".
2. With the game in front in full screen, the frame-rate readout and the Lane
   Assist and Adaptive Cruise Control panels are visible on top of it.
3. A panel dragged into each corner reaches the corner of the screen; nothing
   the overlay shows is hidden by the notch. The owner says whether the game's
   picture has bars at any edge.
4. The game reacts to mouse and keyboard as before. Text in panels is sharp.
   The owner notices no drop in the game's smoothness.
5. Switching to another app: no overlay over the desktop. Switching back: it
   returns. Closing the game: it goes; starting the game again with ETS2LA
   still open: it returns.
6. Interaction: with the game's menu open, the interaction control dims the
   screen, a panel can be dragged, closed and reopened, the game stays on
   screen, and leaving interaction gives the mouse back to the game.
   (May be accepted as "not working" by the owner; see above.)
7. Quit from the Dock, ⌘Q with "No" then "Yes", and the red button all behave
   as before the overlay. Key bindings still work; no new permission prompt.
8. "Disable overlay" in Settings, after a restart: no overlay.

Part 2:

9. (automated, game closed) the plugin builds and `Mac/plugins/check.sh`
   passes with three plugins. (read from the game's log after a session by the
   owner) the plugin loaded and found the camera.
10. Steering by ETS2LA still works with the third plugin installed (the Mac
    Output Test plugin, as in stage one).
11. Driving with Lane Assist on: its line lies on the lane, stays there through
    curves and when looking around, from the driver's seat and from an outside
    camera.
12. An Adaptive Cruise Control marker sits on the vehicle ahead.
13. The plugin's file removed from the game's `plugins` folder: the game and
    the panels work, no road drawings, no errors beyond one log line.
14. Nothing went upstream; no personal details in what was committed.

## Left to the builder

- How work reaches the main thread.
- The exact Cocoa calls, through the Objective-C runtime helpers the fork
  already has (`ETS2LA.UI/Mac`) or new ones in `ETS2LA.Overlay`; how OpenGL
  functions are looked up for the bindings' context object.
- How the game's process is identified (the app already detects the game).
- The Mac pattern itself, the readable-memory check, the sane ranges, and how
  much of the upstream plugin's source is compiled on macOS.
- Whether pure logic (which window counts as the game's, coordinate
  conversion, when to show, where top-edge items go, camera sanity checks) is
  tested through files linked into `Mac/Tests`, as was done for the menu
  layout. It should be wherever it can.
- Whether the unused GLFW libraries are left out of the Mac app.
- Updating `Mac/README.md` and `Mac/stage-one-results.md`, and renaming the
  latter if it no longer fits.

## Risks

- **A platform layer of our own.** Window, context and mouse handling that
  GLFW did elsewhere is now the fork's code on macOS. Kept small on purpose:
  one window, mouse only.
- **Drawing on the main thread.** A slow plugin callback now delays ETS2LA's
  own window. Accepted; the web content runs in a separate process.
- **Cost to the game.** A full-screen transparent window composited over the
  game at Retina resolution may cost frames. The frame limit is on (30) by
  default.
- **OpenGL on macOS** has been deprecated for years. It is present on
  macOS 27.2 and the overlay needs 3.2 core, which macOS provides.
- **The pattern may resist.** If the camera cannot be found reliably, part 2
  stops and the owner is told; option B (estimate from telemetry) is the
  fallback to discuss, not to build unasked.
- **Interaction** may not be achievable without the game dropping out.
- **A game update** can silently remove the road drawings until the pattern
  is found again.
- **Each in-game check costs the owner a game start.** The plan keeps them few.
