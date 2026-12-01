# What was checked, and how

Results of trying the macOS port on the machine it was made for: Apple Silicon,
macOS 27.2, Euro Truck Simulator 2 1.62 (the native Mac version, which runs
under Rosetta). Recorded on 2026-12-01.

"Owner" means the person who owns this fork and drove the truck. "Automated"
means one of the scripts in this folder.

## The port itself (stage one)

| # | Point | Result | How it was checked |
|---|---|---|---|
| 1 | Builds, tests pass | Yes | `Mac/build.sh`, `Mac/test.sh` (79 tests), `Mac/plugins/check.sh`, `Mac/smoke.sh` |
| 2 | The app starts | Yes | Automated, and used by the owner all day |
| 3 | Finds the game | Yes, ETS2 1.62 in the Steam library | Automated (log line), every start |
| 4 | Installs the game plugins; the game loads them | Yes | Owner installed from Settings, SDK; the game's log shows both plugins loading and the "ETS2 Lane Assist" input device being registered |
| 5 | Reads the map and live telemetry | Yes | Map: 22334 prefabs, 53885 roads parsed. Telemetry: speed, steering, pedals and position read live from the plugin's shared memory during three drives |
| 6 | Steers, accelerates, brakes | Yes | The Mac Output Test plugin (`Mac/TestPlugin`), run twice by the owner: "the wheel did move", "the truck rolled forward and braked". After each run the controller memory was all zeros |
| 7 | Driving plugins install and load | Yes: Lane Assist, Adaptive Cruise Control, Pathfinding, PathLib, PIDLib | Installed by the owner; loaded without errors in the log |
| 8 | Nothing goes upstream | Yes | Push to the upstream remote fails; no pull request exists |

Still open from stage one:

- **Which way the wheel turns first.** The test plugin's first command is
  "steering > 0". Nobody noted whether that was left or right, so the sign
  chosen for steering through the controller plugin (the value is negated) is
  not confirmed by eye.
- **What Lane Assist does on a motorway.** The telemetry of the drives shows
  keyboard steering and a held speed, which does not tell whether Lane Assist
  was steering. If it steers away from the lane, the sign above is wrong.
- **Restarting the game while ETS2LA stays open.** The app reopens the shared
  memory every second and this is covered by tests with a stand-in for the
  game, but it has not been tried with the real game.
- **Joystick and wheel bindings.** Never tried; no such device was connected.

## ETS2LA as a Mac app

| # | Point | Result | How it was checked |
|---|---|---|---|
| 1 | `Mac/app.sh` builds, signs and installs the app | Yes | Run about ten times; `Mac/app-check.sh` passes each time |
| 2 | Starts without a terminal, own Dock icon | Yes | Automated start through LaunchServices with no shell environment; the owner starts it from Finder |
| 3 | System window frame | Yes | Owner uses it; no complaint. Not seen by the author of the change |
| 4 | Menu bar, ⌘Q asks first | Yes | Owner: answering No keeps the app open |
| 5 | Key bindings with Accessibility; permission survives rebuilds | Yes | Owner bound a key after two rebuilds without touching System Settings; macOS's permission log shows the same |
| 6 | Missing permission is named | Partly | The notice and its texts are tested; the owner granted the permission without commenting on the notice |
| 7 | Plugin install from the app | Yes | Owner: "plugin install works" |
| 8 | Restart from inside the app | Yes | Owner: "restart works" |
| 9 | Steering from the app, controls released on Dock, Quit | Partly | Dock, Quit releases the controls and runs the shutdown (log), with the game closed. Not yet tried while the truck is being steered |
| 10 | Nothing goes upstream | Yes | As above |

Also checked: the window size is remembered (owner); Visualization Sockets
installs and the Visualization tab works without the game running (owner).

## The in-game overlay, part 1 (window and panels)

| # | Point | Result | How it was checked |
|---|---|---|---|
| 1 | Tests and start-up checks pass with the overlay on | Yes | `Mac/test.sh` (107 tests), `Mac/smoke.sh`, `Mac/app-check.sh --launch` |
| 2 | The overlay starts: window, OpenGL context, one hidden frame | Yes | Automated: the log line "The overlay is ready." |
| 3 | It shows over a window, at that window's size, and macOS reports it visible | Yes, over ETS2LA's own window (1410 x 802 points, scale 2) | Automated, with the overlay told to follow ETS2LA instead of the game |
| 4 | It hides when what it follows is no longer in front | Yes | Seen in the log when another app was brought to the front |
| 5 | Quitting while the overlay draws still releases the controls | Yes | Automated: ordinary quit during point 3 |
| 6 | Over the game in full screen: panels, corners, notch, sharpness, smoothness, switching away and back, interaction, quitting | Not checked yet | Needs the owner in the game |

Before building, a throwaway test showed which kind of window macOS puts over
the game's full screen at all: a plain floating window stays hidden behind it;
a window at a high level that joins all Spaces shows, also from an app with a
Dock icon. The game's full screen turned out to be one borderless window at
level 25, not a separate Space, and the game takes it off the screen when
another app comes to the front.

## Surprises worth knowing

- **App Management.** macOS refuses to let one app change another app's
  bundle, and the game's `plugins` folder is inside its bundle. The refusal
  arrives as a plain "access denied". ETS2LA now names the permission.
- **Two keyboard permission lists.** Accessibility and Input Monitoring sit in
  separate lists. Only Accessibility is needed, and it only takes effect after
  ETS2LA is restarted.
- **Permissions belong to whoever launched the program.** Started from a
  terminal, every permission had to be given to the terminal. That is the
  reason for the app bundle.
- **Quitting never ran ETS2LA's shutdown on macOS.** After the last window
  closes, the process ends inside the window's event loop. The controls were
  not released, plugins were not shut down and the window size was not saved,
  and a signal skipped .NET's process-exit event as well. Fixed with hooks on
  the way out; `Mac/app-check.sh --launch` checks both paths.
- **"Are you sure?" could not say no.** The window library only reports a
  window that is already closing. Fixed with a hook that can refuse.
- **Signing.** Folders with a dot in their name beside the executable
  (`Assets/SDKs/1.62`) are taken for nested bundles. Data folders therefore
  live in the app's Resources, with links from beside the executable.
- **A plugin's list of systems.** Visualization Sockets, which the
  Visualization tab needs, lists only Windows and Linux. See the README.
- **One quit took longer than the three seconds the shutdown is given.** It
  happened once and did not reproduce. The warning in the log now names the
  step that was still running.
- **Two copies of the overlay's window library.** The Mac build carries GLFW
  twice, in two versions: one for the bindings, one inside ImGui's GLFW
  backend. A window made by one is unknown to the other, so the overlay as
  written for the other platforms could not have worked on macOS even with
  the main-thread problem solved. The overlay has its own window there now.
- **Map loading logs failures before the game is ready.** "Failed to load map"
  repeats while the game is still starting, then the map parses. That is the
  app retrying, not an error.

## Native libraries the Mac build loads

All ship as Apple Silicon builds in their packages; none had to be built here.

| Library | Used for | Status on macOS |
|---|---|---|
| Photino (WebKit window) | The app window | Works |
| SharpHook (libuiohook) | Key bindings | Works with Accessibility |
| SDL3 | Joysticks and wheels | Loads; not tried with a device |
| SoundFlow (miniaudio, ffmpeg) | Sounds | Loads; sounds not specifically checked |
| ImGui, ImPlot, OpenGL (the system's) | The in-game overlay | Works: starts, draws, shows over a window |
| GLFW | The overlay's window on other platforms | Shipped but never loaded on macOS: the overlay makes its own window there |
| SQLite | Local data | Works |
