# AGENTS.md

Notes for anyone, human or AI agent, changing this code. `README.md` covers playing the game, its controls and
what the tests check; this file covers how the code is put together and the rules that keep it working.

## What this is

An attack helicopter simulation in the style of MicroProse's 1986 Gunship, in C# on .NET 10 and Avalonia 12. A
career of missions in four theatres, each flown over solid 3D country. The 3D view is a software renderer
(flat-shaded polygons, a depth buffer, haze) that writes a pixel buffer, shown through a `WriteableBitmap`; the
HUD, the instrument panel and the screens are drawn with Avalonia's `DrawingContext`. Every model is built in
code (`Render/Models.cs`), and the sounds and tunes are synthesised by `tools/make_sounds.py`. Everything in it
is original, and it has no connection with any television series. One self-contained executable per platform
(Windows, macOS and Linux, x64 and ARM).

## Commands

```bash
dotnet build AVAAirWolf.slnx                 # the SDK version is in global.json (10.0.400 or later)
dotnet test AVAAirWolf.slnx                  # every test runs headless: no window opens
dotnet run --project src/AVAAirWolf          # play it; --no-audio for silence
AIRWOLF_SHOTS=$PWD/Images dotnet test tests/AVAAirWolf.Tests --filter ScreenshotTests   # refresh the README's pictures
AIRWOLF_PROBE=1 dotnet test tests/AVAAirWolf.Tests --filter Balance --logger "console;verbosity=detailed"
python3 tools/make_sounds.py                 # rebuild src/AVAAirWolf/Sounds (standard-library Python only)
```

`Directory.Build.props` sets `TreatWarningsAsErrors`, nullable reference types and implicit usings for every
project: a warning fails the build, so keep it at zero.

## Layout

- `src/AVAAirWolf/Engine/`: the game, with no Avalonia drawing in it.
  - `GameEngine.cs` runs the states (title, demonstration, duty roster, briefing, arming, the mission,
    debriefing, career over, initials, high scores) and the fixed-step loop, and plays the sounds the world
    asks for.
  - `World.cs` is a mission in flight. It places the units (the base, our forces behind the front, the two
    target sites and their guards, the scattered enemy, the gunships) and plants the trees. It flies the
    player's gunship (`Fly(Controls)`), handles touching down, crashes and what becomes of the crew, and keeps
    the goals and the waypoint.
  - `World.Combat.cs` is the fighting: the player's weapons and the camera lock, the enemy sensing, locking and
    firing, rounds and missiles in flight and their guidance, decoys, hits and damage, and the smoke and fire.
  - `Terrain.cs` is the land: a 128×128 grid of 125 m cells, each two triangles split from the south-west
    corner. `Height` answers from those same triangles. `Finish` lays the water flat at 0 and works out each
    triangle's lit colour once. `Clear` is the line of sight.
  - `Theatre.cs` holds the four theatres (land shape, colours, the enemy mix and density, points, night chance,
    skill). `Mission.cs` places the targets behind the front and writes the orders. `Units.cs` has the unit
    kinds and their `Stats`, `Unit`, `Shot`, `Decoy`, `Puff` and the player's `Heli`.
  - `Career.cs` scores a finished mission (`Debrief`) and keeps the rank and medals.
  - `Autopilot.cs` plays through `Controls` like a person: the demonstration, the tests and the balance probe.
  - `InputHandler.cs` (keys) and `ControllerManager.cs` (an SDL2 gamepad) produce `Controls`.
  - `HighScoreTable.cs`, `InitialsEntry.cs` and `SoundManager.cs` do what their names say.
- `src/AVAAirWolf/Render/`: pure pixel work, no Avalonia. `Renderer` draws a world from a `Camera` into its
  `Pixels` (the canopy view at 512×256, the camera display at 200×160 in `Look.Thermal`, the title backdrop).
  `Models` builds every model and caches it by kind and paint.
- `src/AVAAirWolf/Views/`: `GameCanvas` (split over partial files) draws the 1024×768 frame, scaled to the
  window, and runs the 60 Hz timer. `GameCanvas.Draw.cs` has the view, the canopy and the HUD;
  `GameCanvas.Panel.cs` the instrument panel and the map; `GameCanvas.Screens.cs` the screens.
- `src/AVAAirWolf/Audio/`: the OpenAL Soft audio engine, shared with the author's other AVA games.
- `tests/AVAAirWolf.Tests/`: xUnit v3 with `Avalonia.Headless.XUnit`: gameplay tests, screenshot tests, and the
  opt-in balance probe.

## Rules that keep it working

- **Fixed steps.** `GameEngine.Update` turns frame time into fixed 1/60 s steps and `World.Tick` advances the
  mission by one. Everything random comes from the world's seeded `Dice` (and `Mission.Make` uses its own), so a
  seed replays exactly; never use `Random.Shared` in the engine.
- **Space.** Metres; X east, Y north, Z up. A heading is a compass bearing (0 north, clockwise), so
  `Angle.Ahead(h)` is `(sin h, cos h)`. The gunship's pitch is positive nose down and its roll positive right
  wing down; `Camera.Of` and the renderer's `Rot` follow the same signs.
- **What's drawn is what's flown.** The land is drawn from `Terrain.Corner` as the same two triangles per cell
  that `Height` uses. Keep them together if either changes.
- **Up means forward.** `Controls.Pitch` +1 is the cyclic forward (nose down, faster), `Roll` +1 right, `Yaw` +1
  right, `Lift` +1 climb. On the menus the same up moves up the list. `Pick` is 1 to 4, and 0 means no choice,
  because a `default` `Controls` must change nothing. Test the keys through `InputHandler`.
- **The collective is governed.** `Lift` asks for a climb rate and the governor works the collective to get it;
  centred, it holds the height. Hover torque is half the weight factor, so a heavier load shows on the gauge.
- **Guidance needs sight.** A Hellfire flies only while the player's lock is on its target and the camera can see
  it; a radar missile only while its launcher sees the gunship; a heat seeker only while it sees the gunship
  itself. Lost missiles fly on and can still go off near something. Decoys must outlast the missile's flight to
  them, or the missile comes back through the gunship.
- **Radar and the ground.** Radar units can't see the gunship below `World.RadarFloor` above the ground; eyes
  can. Keep tree heights under the autopilot's `LowAgl`, or it flies into them.
- **Every mission can be flown.** A test has the `Autopilot` fly a mission in every theatre, unbreakable, and it
  must destroy the primary and land back at base. Target sites go on dry ground well behind the front; keep the
  base's hangar and tower clear of the approach to the pad.
- **Pure renderer.** `Render/` and `Engine/` never touch Avalonia; `Views/` only reads the game and draws it.
- **SDL under one lock.** `ControllerManager` starts, polls and stops SDL only inside `lock (Sdl)`. The tests
  create many handlers in parallel, and unlocked SDL calls corrupt its heap.
- **Audio.** OpenAL Soft through Silk.NET. `Directory.Build.targets` swaps in the official Windows `soft_oal.dll`
  from `Audio/native/`, which needs no Visual C++ runtime. In a virtual machine `OpenAlConfig` writes a larger
  mixing period to `ALSOFT_CONF` so the sound doesn't break up. The rotor loops on the ambience channel. Every
  `Sfx` (but the two stop signals) needs a WAV of the same name.
- **Tests never touch the player's files.** High scores live in the app-data folder
  (`SpecialFolder.ApplicationData`, `AVAAirWolf`); tests load the table from a fresh temporary folder and run
  with `Silent = true`.
- **Line endings.** The sources are LF; `app.manifest` is CRLF. Keep each file's existing line endings.
- **The icon** is drawn in `src/AVAAirWolf/Assets/AppIcon.svg` (and `AppIcon-small.svg`, simpler shapes for 16 to
  24 px): an original attack helicopter flying low over hills at dusk, a target box on the ground ahead.
  It is original: never the arcade game's logo, lettering, sprites or characters.
  `Assets/make-icons.sh` renders them into `AppIcon.ico` (the .exe's `ApplicationIcon`, and the window's `Icon`),
  `AppIcon.png` and `AppIcon.icns`; commit what it writes. A new window needs `Icon="/Assets/AppIcon.ico"`. On
  macOS the build puts the program in `AVAAirWolf.app` with `AppIcon.icns` and `packaging/macos/Info.plist`, then
  `codesign --force --sign -` seals the whole bundle ad hoc and `codesign --verify --deep --strict` checks it; the
  arm64 build must start there (`--version`). There's no developer ID, so users click **Open Anyway** in System
  Settings › Privacy & Security, with `xattr -dr com.apple.quarantine AVAAirWolf.app` as the fallback. On Linux,
  `install-desktop` (`Desktop/DesktopEntry.cs`, run by `Program` before any window) writes
  `~/.local/share/applications/avaairwolf.desktop` and the PNG; its `StartupWMClass` is the window's X11 class,
  the assembly name `AVAAirWolf`.
- **One self-extracting file.** Publish with both `IncludeNativeLibrariesForSelfExtract` and
  `IncludeAllContentForSelfExtract`: the second makes `AppContext.BaseDirectory` the folder it unpacks to, where
  Silk.NET finds OpenAL, SDL2-CS finds SDL2 and `SoundManager` finds the sounds.

## Making a change

- Add or update tests with every gameplay change. `dotnet test` must pass, with no warnings.
- If the change shows on screen, refresh the screenshots with the command above, and look at them.
- If it changes how hard the game is, run the balance probe before and after.
- Update `README.md` (features, controls, the test list) to match.
- New sounds go into `tools/make_sounds.py`, not as hand-edited WAV files.

## CI and releases

`.github/workflows/build.yml` builds and tests every push. It then publishes self-contained single-file builds for
win-x64/x86/arm64, linux-x64/arm64/arm and osx-x64/arm64 (the macOS ones on a `macos-15` runner, as a sealed
`.app`), checks each is one file with its native libraries inside (`tools/check_single_file.py`) and that it starts
(`--version`). Each publish job uploads its download straight to the release (the run's artifacts are only a
one-day convenience copy). Only pushes to `main` replace the assets of the `latest` pre-release, and a `v*` tag
makes a proper release, whose notes start with `packaging/release-install.md`. The version is `<Version>` in
`src/AVAAirWolf/AVAAirWolf.csproj`; `--version` prints it and CI checks that it does.
A release also asks the portfolio site to rebuild, if the `SITE_REFRESH_TOKEN` secret is set.
