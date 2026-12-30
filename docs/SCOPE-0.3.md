# Version 0.3 scope: a modern engine for Bridge Commander

Draft of 29 December 2026, from Miguel's change of direction. It becomes the contract
once he approves it. It replaces `SCOPE-0.2.md`, whose later milestones are dropped.

**Goal:** run Bridge Commander's ships, bridges, star systems and scenarios, and the
mods made for it, on current Macs and Windows PCs, behaving as closely as possible to
the original. The practice range stays as the way into a battle. The rest of the game
around it goes.

## Rules

1. **The original is the measure.** Where our rules differ, the original's win. Its
   numbers are used as they are written, in its own units, never rescaled for balance.
2. **Read, don't convert.** The engine reads the player's own copy of the game and its
   mods. Nothing in that folder is ever changed.
3. **Nothing of theirs in this repository.** No models, textures, sounds, scripts, text
   or names from Bridge Commander, its mods or Star Trek, in the code, the tests or the
   documents' examples. Tests that need the real files run only on a computer that has
   them, and are skipped elsewhere. Our own two ships stay, as free test content.
4. **Written from the outside.** We work from the files, the scripts and how the game
   behaves. We do not copy or decompile the original program.
5. **Say what is known.** Each rule is marked as *read* from the files, *measured*
   against the original game, or *guessed*. `docs/BC-FIDELITY.md` keeps the list.
6. The core stays free of Godot, deterministic and replayable.

## What is copied faithfully

| Part | Where it comes from | Today |
| --- | --- | --- |
| Models, textures, glow, shine, levels of detail | NIF 3.1 and TGA files | Works, except animated textures and one model |
| Hardpoints: place, arc, condition, repair, what is critical | Hardpoint scripts | Read, but rescaled and arcs widened |
| Phaser charge, discharge and recharge; firing chains | Hardpoint scripts | Replaced by a simpler rule |
| Torpedo types, loading, guidance | Hardpoint and projectile scripts | One type for each tube |
| Power: plant, two batteries, two conduits | Hardpoint scripts | One battery |
| Shields: six sides, charge, glow | Hardpoint scripts | Works, rescaled |
| Flight: speed, acceleration, turning | Hardpoint scripts | Replaced by our own feel |
| Cloaks, warp engines, probes, shuttle bays | Hardpoint scripts | Missing |
| Breaking points: burns and holes in the hull | Damage volume files, and the burn and hole limits in ship scripts | Ignored |
| Star systems, planets, backgrounds | System scripts and models | Missing |
| Bridges and the crew on them | Bridge models and scripts | Missing |
| Captains' behavior | AI scripts, on top of the original's basic moves | Our own pilot |
| Scenarios and menus | Mission scripts | Missing |

How damage spreads from a hit, the basic AI moves and the physics of a collision are
inside the original program. These must be measured or guessed.

## Running the original scripts

Scenarios are programs in Python 1.5 that call the original engine. Ours runs them and
answers those calls. The mod we test with has about 86,000 lines of them, using some
190 named parts of the engine and 400 kinds of call, a large share for menus.

- Support grows call by call. A call we lack is reported by name and does not stop the
  scenario where that is possible.
- Scripts come from strangers. They get no access to files, network or other programs.
- Some mods ship only compiled scripts. Reading those comes after plain ones.
- Every state change still goes through commands, so a battle can be replayed.

## What goes and what stays

- **Goes:** First Light, The Long Tow, conversations, officers' advice, holds, our
  mission format, and the career and patrols planned for 0.2. All of it stays in git.
- **Off:** boarding, morale, mutiny and riding currents.
- **Stays, as additions:** the tactical map with plotted courses, moving rocks, replay,
  the practice range, and our two ships.
- **Our look stays our own.** Controls keep their current style. Pictures the original
  scripts ask for are read from the player's copy.

## Milestones

| # | Milestone | Done when |
| --- | --- | --- |
| 1 | True ships | The engine reads ships straight from a game or mod folder, with every number unchanged, and a report shows for each setting whether it is used. A ship of Miguel's choice feels right to him beside the original |
| 2 | True damage | Hits burn and hole the hull where they land, and parts fail as in the original |
| 3 | Quick battle | Choose ships, sides and a star system from the game folder, and fight, with cloaks and warp |
| 4 | Scripts | The original's quick battle script runs and sets up a battle by itself |
| 5 | Bridges | Stand on an original bridge, with its crew and view screen, and command from there |
| 6 | Scenarios | Three of the mod's scenarios can be played alone from start to finish |
| 7 | The campaign | The original's first mission runs from start to finish; then the rest, one by one |

**Milestone 1 is the decision point** for feel, and **milestone 4** for scenarios: if
running the scripts proves too costly there, we choose another way before going on.

## Out of scope for 0.3

Multiplayer over a network, new missions of our own, a mission editor, voice for new
lines, and changing or fixing other people's mods.
