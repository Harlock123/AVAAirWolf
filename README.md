# AVA Air Wolf

[![Build](https://github.com/Harlock123/AVAAirWolf/actions/workflows/build.yml/badge.svg)](https://github.com/Harlock123/AVAAirWolf/actions/workflows/build.yml)

An attack helicopter simulation in the style of MicroProse's 1986 game **Gunship**, built with .NET 10 and
Avalonia UI. Report for duty, pick a theatre, read the orders and arm the gunship. Then fly out low over
solid 3D country to destroy the primary and secondary targets, and get back to land on the pad.

You lock targets with the nose camera, guide Hellfires in on its laser and fire rockets along the nose.
The 30 mm gun follows the camera. Radar missiles get chaff and heat seekers get flares. Fly below the
radar and keep the hills between you and the guns.

A career runs mission to mission, with points, medals and promotions. It ends when you're killed or
captured, or when you retire.

## Features

- **Solid, flat-shaded 3D**, drawn a pixel at a time by a software renderer.
  - Polygons are filled nearest-first through a depth buffer, lit by the sun and faded into the haze with
    distance.
  - The land is a 16 km square of low-polygon terrain. It's flown over and drawn from the same triangles,
    so what you see is what you hit.
  - Every vehicle, building, tree and helicopter is a model built in code from boxes, beams, prisms and
    cones.
- **Four theatres**, each with its own land, colours, enemy and points multiplier:
  - **Training Range**, rolling hills at home. The targets don't fire back, and points count for a quarter.
  - **River Delta**, flat paddies and channels. Trucks, infantry with shoulder missiles and light flak.
  - **High Desert**, terraced mesas and dry washes. Tank columns, radar missiles and long sight lines.
  - **Northern Front**, farmland, pine forest and snow on the ridges. Heavy armour, layered air defence
    and enemy gunships. Points count double.
- **Missions:**
  - Each has a primary and a secondary target.
  - Targets include a headquarters, a fuel depot, a radar station, a SAM battery, an ammunition dump, a
    command post, a bunker line, an armoured column or a supply convoy.
  - Each target is guarded, deep behind a front line that wanders across the map. More units are
    scattered over enemy country, and our own forces sit behind the line.
  - Some missions are at night.
- **Flying:**
  - **Cyclic:** tips the rotor. Nose down to go faster, back to slow; bank to turn. A stability system
    levels the gunship when you let go.
  - **Pedals:** swing the nose round in a hover.
  - **Collective:** works through a governor, so the lever asks for a rate of climb and holding it centred
    holds your height.
  - **Weight and lift:** a heavier load needs more torque to hover, and moving forward gives a little extra
    lift.
  - **Fuel:** burns with the torque you pull.
  - **Losing the engine:** with no engine the rotor autorotates, so you can still crash-land.
  - **Landing:** land gently. Land hard and you take damage. Land fast, tilted or in the water and you
    crash.
- **Weapons:**
  - **Hellfires:** laser-guided. They need a target locked and kept in the camera's view. Lock another
    target and the ones in flight go wild.
  - **Rockets:** unguided, fired along the nose and aimed with a sight that shows where they'll fall.
  - **30 mm gun:** slaved to the camera, so it leads a locked target anywhere in its arc.
  - **Stingers:** for enemy gunships.
  - **Loadout:** you choose what goes on the four pylons, including a fuel tank.
- **The enemy:**
  - **Detection:** units see the gunship only in line of sight, and the hills hide you. Radar can't pick
    you out of the ground clutter below 25 m. A radar station passes your track to the batteries nearby.
  - **Radar weapons:** flak tracks and SAM launchers lock on before they fire, and the warning receiver
    tells you when they do. A radar missile is steered by its launcher, so break the line and it goes
    astray.
  - **Other fire:** tanks fire at low, close helicopters. APCs and gunships use guns. Infantry and
    gunships fire heat seekers.
  - **Damage:** hits wear down your armour and can knock out the engine, the camera, the gun, the fuel
    tank or the warning receiver.
- **The cockpit:**
  - **Head-up display:** heading tape with the waypoint, airspeed, radar altitude, climb rate, torque,
    the sight for the weapon in hand, the target box and the warnings.
  - **Instrument panel:** the camera display, a threat display out to 8 km, stores and countermeasures,
    system lights, and gauges for torque, fuel and armour.
  - **Camera display (TADS):** a zoomed black-and-white thermal picture that names what it's locked on.
    At night it sees what the canopy can't.
  - **Map:** a full map of the theatre with the front, the base, the targets and your track.
  - **Outside view:** look at the gunship from outside.
- **A career:**
  - **Debrief:** after each mission, the targets destroyed, the bonuses (primary, secondary, landing back
    at base), the theatre's multiplier and an evaluation.
  - **Medals:** from the Air Medal to the Medal of Honor, plus the Purple Heart.
  - **Rank:** promotion from second lieutenant up to brigadier general.
  - **The end:** shot down over our lines, you're rescued. Over enemy country, you may evade or be
    captured. A career ends when you're killed or captured, or retire. The best careers go on the
    squadron's table.
- **The attract mode** has the computer pilot fly a real mission.

## Screenshots

| The title | The duty roster | The briefing |
|:---------:|:---------------:|:------------:|
| ![The title](Images/AVAAirWolf-title.png) | ![The duty roster](Images/AVAAirWolf-duty.png) | ![The briefing](Images/AVAAirWolf-briefing.png) |
| Over the Northern Front. | Pick a theatre. | Orders and the map. |

| Arming | Low over the desert | A Hellfire away |
|:------:|:-------------------:|:---------------:|
| ![Arming](Images/AVAAirWolf-arming.png) | ![Low over the desert](Images/AVAAirWolf-cockpit.png) | ![A Hellfire](Images/AVAAirWolf-hellfire.png) |
| Four pylons, four choices. | Heading for the primary. | Its smoke trail, and the target in the camera. |

| A hit | Missile! | From outside |
|:-----:|:--------:|:------------:|
| ![A hit](Images/AVAAirWolf-strike.png) | ![Missile](Images/AVAAirWolf-missile.png) | ![From outside](Images/AVAAirWolf-outside.png) |
| A flak track goes up. | A heat seeker coming in. | Flares away. |

| Night | The map | The debriefing |
|:-----:|:-------:|:--------------:|
| ![Night](Images/AVAAirWolf-night.png) | ![The map](Images/AVAAirWolf-map.png) | ![The debriefing](Images/AVAAirWolf-debrief.png) |
| The camera sees in the dark. | The delta, the front and the targets. | A medal and a promotion. |

| The squadron's best |
|:-------------------:|
| ![The high scores](Images/AVAAirWolf-high-scores.png) |

The screenshots are made by the tests, which play the game in a real (headless) window; see
[Tests](#tests).

## Download and run

Ready-to-run builds for Windows, macOS and Linux, on both Intel/AMD and ARM, are on the
[Releases page](https://github.com/Harlock123/AVAAirWolf/releases/tag/latest). **Latest build** is
rebuilt on every push to `main`. Each download is one self-contained executable: no .NET install is
needed.

| Platform | Archive |
|---|---|
| Windows | `AVAAirWolf-win-x64.zip`, `AVAAirWolf-win-x86.zip`, `AVAAirWolf-win-arm64.zip` |
| macOS | `AVAAirWolf-osx-arm64.tar.gz` (Apple silicon), `AVAAirWolf-osx-x64.tar.gz` (Intel) |
| Linux | `AVAAirWolf-linux-x64.tar.gz`, `AVAAirWolf-linux-arm64.tar.gz`, `AVAAirWolf-linux-arm.tar.gz` |

- **Windows**: unzip and run `AVAAirWolf.exe`.
- **macOS**: untar and open `AVAAirWolf.app` (drag it to Applications if you like). It isn't signed with an Apple
  developer ID, so the first time macOS won't open it: choose **Done**, then open **System Settings › Privacy &
  Security**, scroll down to the note about AVAAirWolf and click **Open Anyway**. After that it opens like any other
  app. If macOS says instead that the app "is damaged and can't be opened", it isn't: clear the download mark
  once, in Terminal in the folder the app is in, then open it:
  ```bash
  xattr -dr com.apple.quarantine AVAAirWolf.app
  ```
- **Linux**: untar and run it; `install-desktop` puts it in the app launcher with its icon (`uninstall-desktop`
  takes it out again; after moving the game, install again):
  ```bash
  tar -xzf AVAAirWolf-linux-x64.tar.gz     # or linux-arm64, linux-arm
  ./AVAAirWolf
  ./AVAAirWolf install-desktop
  ```

Run with `--no-audio` for silence; `AVAAirWolf --version` prints the version.

**Sound** comes through OpenAL Soft, built in for every platform. In a virtual machine the game
detects it and uses a larger audio buffer, so the sound doesn't break up.

**Gamepads** use SDL2, which is bundled for Windows, macOS and Intel/AMD Linux. ARM Linux builds need it
installed; without it the keyboard still works:

```bash
sudo apt install libsdl2-dev            # Debian / Ubuntu / Raspberry Pi OS
sudo pacman -S --needed sdl2-compat     # Arch / Omarchy
```

## Controls

| Action | Keyboard | Gamepad |
|---|---|---|
| Cyclic: nose down (faster) / back (slower) | Up / down arrows | Left stick |
| Cyclic: bank left / right | Left / right arrows | Left stick |
| Pedals: turn left / right | A / D (or Z / X) | Right stick, left and right |
| Collective: climb / let down | W / S (or Page Up / Page Down) | Right stick, up and down, or the triggers |
| Fire | Space or Ctrl | A |
| Pick a weapon: gun, rockets, Hellfire, Stinger | 1, 2, 3, 4 (Q steps through them) | X steps |
| Lock the next target in view | T | Y |
| Flare / chaff | F / C | Left / right bumper |
| Next waypoint | N | D-pad down |
| Map | Tab | B |
| Outside view | V | |
| Pause | P or Esc | Start or Back |
| Sound on/off | M | |
| Screenshot | Ctrl+S (to your Pictures folder) | |

On the menus, up and down choose, left and right change a pylon's load, Enter (or Space) goes on, and Esc
goes back. Esc on the duty roster retires. On the high-score table, type your initials, or use up/down
and Space, then Enter.

### Flying it

- **Take off:** hold W until you're clear of the ground. Let go of W and the gunship holds its height.
- **Fly:** push the nose down with the up arrow to gather speed. Bank with left and right to turn, which
  works best at speed. In a hover, turn with the pedals.
- **Stay low:** under about 80 feet the radars can't see you, but mind the trees.
- **Attack:** face the target and press T to lock it.
  - **Hellfires:** stay where the camera can see the target until the missile lands.
  - **Rockets:** put the square sight on the target.
  - **Gun:** aims itself at a locked target.
- **Missiles:** when the warning sounds, drop chaff for a radar missile or flares for a heat seeker. Get
  behind a hill.
- **Land:** go home (N cycles the waypoint to BASE), slow to a hover over the pad, and hold S to let down
  gently.

## Tests

```bash
dotnet test AVAAirWolf.slnx
```

The game runs in fixed 60 Hz steps from a seeded random generator, so a mission plays the same at any frame
rate. The tests check:

- **The land:**
  - The height comes from the same triangles that are drawn.
  - Each theatre always has the same land.
  - The delta has water and the front has snow.
  - Ridges block the line of sight.
- **Missions:**
  - The same seed makes the same mission.
  - Targets lie on dry ground well behind the front.
  - Each mission has its objectives, their guards, our own forces, and the theatre's gunships.
- **Flying:**
  - Lifting off on the collective, and holding height hands-off.
  - Forward cyclic gathering speed and back cyclic slowing it.
  - Banking turns at speed, and pedals turn in a hover.
  - A heavier load needs more torque.
  - Letting down gently lands, and dropping hard crashes.
  - Out of fuel, the engine stops and the rotor autorotates.
  - Landing back on the pad ends the mission.
- **Weapons:**
  - The camera locks the nearest unit in front and steps on, and ignores what's behind.
  - A Hellfire kills a tank while the camera holds it, goes astray when the laser moves, and won't fire
    with nothing locked.
  - The gun follows the camera and cuts up a truck.
  - Rockets land where the sight says.
  - A Stinger needs an enemy gunship, and gets it.
  - Shooting our own side costs points.
- **The enemy:**
  - Radar can't see a gunship hugging the ground, but eyes can.
  - A radar missile follows the gunship, and chaff draws it off.
  - On the training range nothing fires back.
  - Destroying a target moves the waypoint on.
- **The game:**
  - From the title through the roster, briefing and arming into the air.
  - The debriefing's bonuses and multiplier, and promotion by points.
  - Being killed or captured ends the career and the table follows; so does retiring.
  - The same seed flies the same mission.
  - The keys work, and every sound has a WAV.
- **The computer pilot:** with the gunship unbreakable, it destroys the primary target and lands back at
  base in every theatre.

`tests/AVAAirWolf.Tests/Balance.cs` flies six missions in each fighting theatre with the gunship
vulnerable, for tuning (`AIRWOLF_PROBE=1`). The computer pilot hovers in the open and makes a poor
tactician. It got home from four of six missions in the delta and the desert, and from one of six on the
Northern Front. A pilot who flies low and uses the hills will do better.

The screenshot tests draw the real screen in a headless window. To refresh the README's pictures:

```bash
AIRWOLF_SHOTS=$PWD/Images dotnet test tests/AVAAirWolf.Tests --filter ScreenshotTests
```

## Building

```bash
dotnet build AVAAirWolf.slnx
dotnet run --project src/AVAAirWolf
```

Needs the .NET 10 SDK. The sounds and tunes are made by `tools/make_sounds.py` (standard-library Python,
with the formant voice in `tools/speech.py`): `python3 tools/make_sounds.py` rewrites
`src/AVAAirWolf/Sounds`.

## Project structure

```
AVAAirWolf/
├── AVAAirWolf.slnx
├── src/AVAAirWolf/
│   ├── Engine/
│   │   ├── GameEngine.cs        # States: title, roster, briefing, arming, the mission, debriefing, career's end
│   │   ├── World.cs             # A mission in flight: setting it up, flying the gunship, crashes, the goals
│   │   ├── World.Combat.cs      # The gunship's weapons, the enemy, rounds and missiles, damage, smoke and fire
│   │   ├── Terrain.cs           # The land: heights, triangles, colours, line of sight
│   │   ├── Theatre.cs           # The four theatres
│   │   ├── Mission.cs           # Targets, the front line, the orders
│   │   ├── Units.cs             # Units and their stats, rounds, decoys, the gunship
│   │   ├── Career.cs            # Scoring a mission, medals, rank
│   │   ├── Autopilot.cs         # The computer pilot (the demonstration, and the tests)
│   │   ├── Controls.cs, InputHandler.cs, ControllerManager.cs  # The controls, keys and an SDL2 gamepad
│   │   ├── Maths.cs             # Vectors, angles and the seeded dice
│   │   ├── HighScoreTable.cs, InitialsEntry.cs
│   │   └── SoundManager.cs      # Effects, the rotor and the tunes through OpenAL
│   ├── Render/
│   │   ├── Renderer.cs          # The software 3D renderer: sky, land, models, smoke, rounds
│   │   └── Models.cs            # Every model, built from boxes, beams, prisms and cones
│   ├── Views/GameCanvas*.cs     # The canopy and HUD, the instrument panel, the map and the screens
│   ├── Audio/                   # The OpenAL engine (from the author's AVABand)
│   └── Sounds/                  # The synthesised effects and tunes
├── tests/AVAAirWolf.Tests/      # Gameplay, screenshot and balance tests
├── tools/make_sounds.py, tools/speech.py
└── Images/                      # Screenshots
```

## About and licence

AVA Air Wolf © 2026 Lonnie Watson, under the [MIT License](LICENSE).

*Gunship* © 1986 MicroProse. AVA Air Wolf is an independent, unofficial game in its style. Its theatres,
missions, models, graphics, sounds, tunes and code are its own. Nothing is taken from the original game's
program, graphics or sound, and it has no connection with any television series. It is not affiliated
with or endorsed by any rights holder. Hellfire and Stinger are the generic names of real weapons.
