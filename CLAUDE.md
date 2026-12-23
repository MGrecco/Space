# Project brief for Claude

This repository is **First Light**, a starship command game about exploration,
diplomacy and restraint, built on an open, moddable platform. The project lead is
Miguel Grecco. He decides on design, playtests every milestone, and reviews every
pull request.

Read `docs/SCOPE-0.1.md` before any work. It is the contract for the current
version. Anything not in it is out of scope until Miguel says otherwise.

## What the game is

- An episodic starship command game in an original setting (the Concord of Worlds),
  with the feel of a thoughtful bridge drama, not a space shooter.
- Pillars: restraint is the power fantasy; problems are systems, not scripts; the
  crew thinks and the captain decides; force closes doors; consequences persist.
- Combat exists and should feel good, but it always has lasting costs.
- The design reference is the earlier browser demo in
  `docs/reference/first-light-browser-demo.html`. Its simulation core (the
  `apply`, `tick`, `decide`, `execOptions` and `resolve` functions and the data
  tables above them) is the source of truth for the 0.1 rules. Port it faithfully;
  where porting forces a change, note it in the pull request.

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
  `package.json` (id, version, type, dependencies) plus its files. In 0.1 only
  ship packages: a glTF/GLB model and a JSON description, loaded at runtime.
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
