# Project brief for Claude

This repository is a **modern engine that runs Bridge Commander content**: its ships,
bridges, star systems and scenarios, and the mods made for it, on current Macs and
Windows PCs, as close to the original as possible. It reads them from the player's own
copy of the game. The project lead is Miguel Grecco. He decides on design, playtests
every milestone, and reviews every pull request.

Read `docs/SCOPE-0.3.md` before any work. It is the contract for the current
version. Anything not in it is out of scope until Miguel says otherwise. The earlier
scopes are history; `docs/SCOPE-0.1.md` still holds the pinned tools.

## What it is

- **The original is the measure.** Use its numbers and rules unchanged. Do not rebalance.
- **Read, don't convert.** Never change anything in a game or mod folder.
- **The practice range** is the way into a battle. The story missions and the career
  planned earlier are dropped.
- **Say what is known:** mark rules as read, measured or guessed.
- The tactical map, plotted courses and moving rocks stay as our own additions.

## Intellectual property rules (strict)

- The engine reads Bridge Commander files from the player's own copy at run time. None
  of that content, and none of its names, may enter the repository, tests included.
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
- **Reader** (`src/Original`): a plain C# library that reads the original game's and
  mods' files into the core's ship descriptions. No Godot, and no game rules.
  `docs/BC-FIDELITY.md` marks each of the original's rules read, measured or guessed.
- **Game** (`game/`): the Godot project. Presentation only: it reads core state
  and sends commands. GDScript is allowed for presentation glue; game rules never
  live here.
- **Content packages** (`content/packages/<id>/`): a folder per package with a
  `package.json` (id, version, type, dependencies) plus its files. In 0.1, ship
  packages: a GLB model and a `ship.json` description, loaded at runtime, also
  from a user content folder.
- **Bridge Commander converter** (`tools/bc-convert`): a separate command-line
  tool that turns NIF 3.1 models into ship packages, reports on ships and lets them
  fight. It is not part of the game; it uses the readers in `src/Original`.
  Never commit Bridge Commander or other third-party model files to this
  repository; test files stay on Miguel's machine, in `local-game/` (ignored by git).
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
