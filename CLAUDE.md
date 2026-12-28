# Project brief for Claude

This repository is a **modern starship command engine in the spirit of Bridge
Commander**. Players command a ship in real time in 3D, on patrols they choose from a
sector map: self-contained problems with several ways through, joined by a career. Creators bring their own ships, including models converted
from Bridge Commander, and write their own missions as files the engine runs. The
project lead is Miguel Grecco. He decides on design, playtests every milestone,
and reviews every pull request.

Read `docs/SCOPE-0.2.md` before any work. It is the contract for the current
version. Anything not in it is out of scope until Miguel says otherwise.
`docs/SCOPE-0.1.md` describes the version being closed and holds the pinned tools.

## What the game is

- A real-time 3D starship command engine: the player gives orders to the crew,
  steers, routes power, scans, hails and, when it comes to it, fights. It should
  feel like a modernized Bridge Commander.
- **The experience rule:** never a screen where the player picks an option from a
  menu and then reads about the outcome. Text appears as crew callouts, dialogue
  and logs alongside the action, never instead of it.
- **Creators first:** ships come from content packages and missions from mission
  files. Nothing mission-specific is hard-coded; if a mission needs a capability,
  add it to the engine or the mission format so every creator gets it.
- **Solutions come from the simulation:** officers propose plans, the player carries
  them out in real time, and anything that works by the rules works, whether or not
  the mission's author thought of it.
- First Light's setting (the Concord of Worlds) and pillars still shape the
  default content: restraint is the power fantasy; force works but closes doors;
  consequences persist. The engine itself supports any kind of mission, combat
  included.
- The browser demo in `docs/reference/first-light-browser-demo.html` is a
  reference for the stance and diplomacy rules only (fear, trust, standing,
  escalation, the Charter hold). It is a menu-driven prototype and must not be
  used as the model for how the game plays.

## Intellectual property rules (strict)

- Everything in this repository is original. Never add Star Trek names, ships,
  species, insignia, terminology, sounds or interface styles (no saucer-and-nacelle
  ships, no rounded-bar consoles). The setting has its own vocabulary: the Concord,
  the Aether, currents, the Charter, the Hush.
- Only add third-party assets that are CC0 or similarly free for any use, and
  record each one in `docs/ASSETS.md` with its source and license.

## Architecture

- **Engine:** Godot 4, .NET (C#) edition, desktop builds for macOS (Apple Silicon)
  and Windows. Pin the exact version in `project.godot` and `global.json`, and
  record it in `docs/SCOPE-0.1.md`.
- **Simulation core** (`src/Core`): a plain C# class library with **no Godot
  references at all**. It holds every game rule. It must run in unit tests and
  from the command line without the engine.
  - All state changes go through commands (`ICommand` records) applied by a
    single reducer. Every command is appended to the command log.
  - Deterministic: no `DateTime.Now`, no unseeded random numbers, no reliance on
    dictionary ordering or floating-point differences between machines. Time
    advances only through `Tick` commands.
  - Replaying the command log from the initial state must produce identical state.
    A test enforces this.
- **Game** (`game/`): the Godot project. Presentation only: it reads core state
  and sends commands. GDScript is allowed for presentation glue; game rules never
  live here.
- **Content packages** (`content/packages/<id>/`): a folder per package with a
  `package.json` (id, version, type, dependencies) plus its files. In 0.1, ship
  packages: a GLB model and a `ship.json` description, loaded at runtime, also
  from a user content folder.
- **Missions** (`content/missions/`): files in the documented mission format
  (`docs/MISSION-FORMAT.md`), loaded and run by the core. Validation errors must
  tell a creator exactly what is wrong and where.
- **Bridge Commander converter** (`tools/bc-convert`): a separate command-line
  tool that turns NIF 3.1 models into ship packages. It is not part of the game.
  Never commit Bridge Commander or other third-party model files to this
  repository; test files stay on Miguel's machine.
- **Tests** (`tests/Core.Tests`): xUnit tests for the core, run in CI on every
  push.

## Conventions

- Every source file starts with the MPL 2.0 header:
  ```
  // This Source Code Form is subject to the terms of the Mozilla Public
  // License, v. 2.0. If a copy of the MPL was not distributed with this
  // file, You can obtain one at https://mozilla.org/MPL/2.0/.
  ```
- Every commit carries a `Signed-off-by:` line (Developer Certificate of Origin);
  see `CONTRIBUTING.md`.
- Work on a branch per milestone, open a pull request, and describe what was done,
  how it was tested, and what Miguel should playtest.
- Keep the core small and readable. Prefer data tables to branching code, as the
  browser demo does.

## Working with Miguel

- Stop and ask on design questions (balance, tone, what a scene should show).
  Do not guess on those.
- Decide technical questions yourself and explain them in the pull request.
- He playtests on a Mac with an Apple Silicon graphics card. When working on a
  machine without a GPU, say plainly what could not be checked visually.
- Write for a reader who leads technical teams but is not a game developer:
  plain words, no jargon without a short explanation.

## Design documents

The full design lives in two documents outside this repository (ask Miguel for
access if you need detail beyond this brief):

- Starship Game: Design Concept & Approach Assessment (setting, peoples,
  officers, the episode).
- Starship Project: Rebaselined Plan (scope, platform, roadmap, licensing).
