# First Light

A modern engine for Bridge Commander on current Macs and Windows PCs. It is meant to
run that game's ships, bridges, star systems and scenarios, and the mods made for it,
from your own copy of the game. None of that content is part of this repository; the
two ships that come with the engine are original.

**Status:** version 0.3 is under way (`docs/SCOPE-0.3.md`). Today you can fight on the
practice range, with our own ships or with ships read straight from your copy of the
game or a mod. `docs/BC-FIDELITY.md` says how close they are to the original.

- Engine: Godot 4 (.NET / C#)
- Platforms: macOS (Apple Silicon) and Windows
- License: Mozilla Public License 2.0 for the code (`LICENSE`); see
  `CONTRIBUTING.md` for contribution rules

## Building and running

You need the .NET SDK and Godot at the versions pinned in `docs/SCOPE-0.1.md`.
Godot must be the **.NET edition** (its download name contains `mono`); the
standard edition cannot run C#.

```
dotnet build FirstLight.sln
dotnet test --project tests/Core.Tests/Core.Tests.csproj
```

Playable builds for Mac and Windows are attached to every run of the checks on
GitHub, under Actions. They are not signed with a paid developer certificate, so the
system warns the first time. On a Mac, try to open the app once, then allow it in
System Settings, Privacy & Security. On Windows, choose More info, then Run anyway.
`scripts/export.sh` makes the same builds on a Mac.

To run the game from the source, open `game/project.godot` in Godot and press Play. You command
the *Meridian* on the practice range; the PRACTICE drawer changes the ships and what
the other one does.

### Ships from the original game

Put your copy of the game, and any mods, in `local-game/`, each in a folder of its
own. Git ignores that folder. Or name the folders when you start, mods first:

```
godot --path game -- --game=/path/to/mod --game=/path/to/game
```

The PRACTICE drawer then finds any of their ships by name, to fly or to face. To start
with two of them, add `--player=bc:Name --other=bc:Name`. Nothing in those folders is
ever changed.

Boarding, morale, mutiny and riding currents are our own additions and are off. Add
`--with-additions` to have them; their controls are hidden otherwise.

### Playing

Everything is on the command deck at the bottom: press a tile to give an order,
and it stays lit while the order stands. Press or drag the upright scales to set
speed, climb and power, and press the compass to steer. The tiles at the right
open drawers for hails, repairs, findings and the log. Small letters on the tiles
are their keys.

| Control | What it does |
| --- | --- |
| Tab | Open or close the tactical map: click to target, right-click to steer, drag to turn it, right-drag to move it, scroll to zoom |
| On the map: Plot course | Each click adds a trackpoint. Drag one to move it, Shift and drag to raise or lower it, right-click to remove it. Click one to change how the ship gets there: flying, or riding a current |
| 8 | Ride a current: click a far-off place on the map, and the ship charges its drive and is carried there in seconds. The Derelict in the skirmish is a place to try it |
| 7 | Follow the plotted course, or stop |
| Click a contact, or Shift+Tab | Choose a target; the camera then keeps it in view |
| Drag, scroll | Look around, zoom |
| C | Change the camera |
| Right-click | Turn toward that point |
| W S, A D, Q E | Pitch, turn and roll by hand |
| R, F | Faster, slower |
| K, I, O, L, V, H | Skirmish, intercept, orbit, hold range, retreat, full stop |
| G, B, M, X, T | Shields, beams, torpedoes, one salvo, scan |
| Z, 4, 5 | Tractor beam, send a strike team, set beams to full power, to disable or against the crew |
| 1, 2, 3 | Hard turn, reinforce the shield facing the target, overload the beams |
| 6 | Ram the target; press again to turn away. On a rock: shoulder it aside with the shield at the bow, or lean on it gently with shields down |
| / | Sound: full, low, off |
| Y, U, J, P | Hail, repairs, findings, log |
| 0 | Practice orders. "Send a fragment" puts a great rock on its way to the moon: tow it, shoulder it aside, break it up from its weak side, or throw the smaller one at it |
| Space, = and - | Pause, speed time up, slow it down |

The game can also play itself to check that everything works. The routes are in
`game/Tour.cs`:

```
godot --path game -- --tour=battle --shots=/a/folder/for/screenshots
```

| Folder | Contents |
| --- | --- |
| `src/Core` | The simulation: every rule, with no engine references |
| `src/Original` | Reads the ships of the original game |
| `tests/Core.Tests` | Tests for the rules |
| `content/packages` | The ships; see `docs/SHIP-FORMAT.md` |
| `game` | The Godot project: what the player sees |
| `tools/bc-convert` | Converts Bridge Commander ships for your own use; see `docs/BC-CONVERTER.md` |
| `scripts` | Checks and builds used by CI (the automatic checks on GitHub) |
