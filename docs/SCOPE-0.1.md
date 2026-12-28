# Version 0.1 scope

**Goal:** the first working slice of a modern starship command engine in the spirit
of Bridge Commander. You command a ship in real time in 3D. Ships load from
content packages, including models converted from Bridge Commander's format.
Missions are files the engine runs, written by creators rather than hard-coded.
The First Light standoff ships as the first mission written in that format.

**The experience rule:** the player acts in real time in a 3D scene: giving orders
to the crew, steering, routing power, scanning, hailing and, if it comes to it,
fighting. No screen where the player picks an option from a menu and then reads
about the outcome. Text appears as crew callouts, dialogue and logs, alongside the
action, never instead of it.

## In scope

1. **Ship simulation (C# core, no engine references)**
   - Bridge Commander-style flight: the captain orders a heading and speed, or a
     manoeuvre (intercept, orbit, follow, keep distance, evade, full stop), and
     the ship turns and accelerates at its own rates. Direct helm control is also
     available.
   - Subsystems: power plant, engines, shields by facing, sensors, weapons with
     firing arcs, hull. Each can be damaged, repaired in priority order, and
     given more or less power. Hull sections can be shot off, with their parts.
   - Sensors: detection range, targeting, and scans that reveal information
     about ships and objects.
   - Communications: hailing with stance (fear, trust, standing) shaped by each
     faction's values, as in the design.
   - Captains and crews: captains who fly themselves have a character, judge their
     chances and surrender when there are none; their people's customs weigh on
     that, and rarely a crew mutinies. Crews have numbers, experience and morale,
     which falls with losses and rises with success.
   - Ways to win without destroying: beams that disable or that strike
     only the crew, tractor beams (a mission can say that a tow is welcome), and strike
     teams that wreck a part or take the ship, which its new owner can command.
   - Collisions: hitting a ship or a moon at speed is close to the end. Ships that
     fly themselves steer clear and crews warn before an impact. Ramming is an
     order, and a last resort for a captain whose denser hull favors it.
   - Weapons fire from their own places on the model, in the color of the people
     who built the ship, or the weapon's own.
   - Sounds for weapons, damage, engines, alarms and messages, mixed from free (CC0)
     recordings listed in `docs/ASSETS.md`.
   - AI ships with orders: hold, approach, orbit, attack, flee, hail.
   - The design's systems as building blocks missions can use: standing orders,
     the escalation ladder, the Charter hold, and officer reports.
   - Fixed-step, deterministic simulation with a command log and an exact replay
     check, as the project brief requires.
2. **Mission system**
   - A documented mission file format (`docs/MISSION-FORMAT.md`): setup (star
     system, objects, ships and their positions, factions), variables, triggers
     (time, distance, scan completed, hail answered, damage, subsystem state,
     variable values), conditions, actions (spawn, give an AI order, crew or
     character dialogue, set objectives, change a stance, end with an outcome),
     objectives and a briefing.
   - A loader with clear error messages for invalid files, and a runner in the
     core.
   - Missions load from `content/missions/` and from a user content folder.
3. **3D sandbox (Godot)**
   - Space scene: star field, planet or moon, ships, effects for shields and
     weapons, and damage that shows on the hull where it landed.
   - Cameras: chase, free tactical orbit, and target view.
   - Station panels: helm (heading, speed, manoeuvres), tactical (power, shields,
     weapons, targeting), science (sensors and scans), engineering (damage and
     repair priorities), communications (hails and dialogue the mission defines).
   - Crew callouts as text, an event log, pause and time compression.
   - A mission selection screen and a pre-mission briefing screen.
   - Conversations in which the player chooses what the captain says, and officers
     who can be asked for advice, while space goes on (added by Miguel after the
     first playtest of milestone 5).
4. **Ship packages**
   - Format: a GLB model plus `ship.json` (name, class, scale, mass, turn and
     acceleration rates, subsystems and their positions, shield values by facing,
     weapons with positions and firing arcs, engine positions).
   - Loaded at runtime from `content/packages/` and a user content folder.
   - Two ships included, original or CC0 only: the *Meridian* and the *Gilded
     Oath*.
5. **Bridge Commander converter prototype** (`tools/bc-convert`)
   - A command-line tool that reads a Bridge Commander NIF 3.1 model and, where
     possible, its hardpoint script, and writes a GLB plus a draft `ship.json`.
   - Tested on real Bridge Commander models that Miguel supplies locally. Those
     files are never committed.
   - Output includes a feasibility report: what converts cleanly, what needs
     manual work, what does not convert.
6. **First Light standoff as a mission file**
   - The *Meridian*, the *Gilded Oath*, the moon Orr and the wreck. Hask's hails,
     Dravec's pressure, the Charter hold, and the endings from the design.
   - Written entirely in the mission format, with no mission-specific code.
7. **Builds and checks**
   - GitHub Actions: core tests on every push; macOS and Windows builds attached
     to each pull request.
   - DCO sign-off check on every commit.

## Proposed, not yet agreed

Found by studying ten games of this kind. None of this is built or in scope until
Miguel says so.

| Feature | What it would add | Suggested for |
| --- | --- | --- |
| Sensor jamming and false contacts | A second contest beside the guns, for scouts and weak ships | 0.2 |
| Mines and other things to steer around | Makes the place of a fight matter | 0.2 |
| Prizes and crew experience kept between missions | Consequences that last | With the campaign |
| Named officers who learn and can be lost | A crew the player cares about | With the campaign |

## Out of scope for 0.1

A visual mission editor (planned for 0.2), walkable bridge interiors, away
missions (strike teams are orders and reports, not scenes), the campaign and fleet layers, voice acting, multiplayer, Linux builds,
and distributing any converted third-party models.

## Done when

- You can command a ship in real time in 3D against an AI ship: steer, route
  power, scan, hail and fight.
- A Bridge Commander model converted on Miguel's machine appears in the game with
  working weapon and engine positions, or the feasibility report explains exactly
  why not.
- Someone can write a new mission file by following `docs/MISSION-FORMAT.md` and
  play it with no code changes.
- The First Light mission plays through to each of its endings.
- All tests pass, and replaying a recorded session rebuilds identical state.
- Mac and Windows builds come from CI, and Miguel has playtested them.

## Milestones

| # | Milestone | Done when |
| --- | --- | --- |
| 1 | Repository setup | Done (pull request #1) |
| 2 | Ship simulation core | Flight, subsystems, power, shields, weapons, damage, sensors, hailing and AI orders work headless; tests cover combat, intercept and replay |
| 3 | 3D sandbox | One ship commanded against one AI ship in Godot, with cameras and station panels |
| 4 | Ship packages and converter prototype | Both ships load from packages; converter tried on real Bridge Commander files, with a feasibility report |
| 5 | Mission system | Format documented, loader and runner working, First Light written as a mission, mission selection screen |
| 6 | Builds and playtest | Mac and Windows builds from CI; Miguel's playtest done |

## About the earlier milestone 2 branch

The branch `milestone-2-simulation-core` ports the browser demo's menu-driven
rules. That is not the goal of this version, and it should not be merged. Its
stance logic (fear, trust, standing, Dravec's pressure, the Charter hold) can be
reused as a mission-usable system after review.

## Pinned versions

| Tool | Version | Pinned in |
| --- | --- | --- |
| Godot, .NET edition | 4.8 stable (`4.8.stable.mono.official.6b1d9928d`) | `game/project.godot` (4.8), `game/FirstLight.csproj` (4.8.0) |
| .NET SDK | 11.0.101 | `global.json` |
| .NET target | .NET 10, the version Godot 4.8 is built for | `Directory.Build.props` |
| xUnit | xunit.v3 4.0.4 | `tests/Core.Tests/Core.Tests.csproj` |
