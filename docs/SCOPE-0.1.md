# Version 0.1 scope

**Goal:** the First Light standoff, playable from start to finish as a 3D desktop
game on macOS (Apple Silicon) and Windows, built on the platform's own core and
content format.

## In scope

1. **Simulation core (C#, no engine references)**
   - Ported from `docs/reference/first-light-browser-demo.html`: standing orders,
     the briefing with officer questions and proposals, the away observations and
     light-language hypothesis board, the standoff timeline, power routing,
     communications, posture, Dravec's pressure, the Charter hold, the approaches,
     execution choices, endings, clues, trust and morale.
   - Command log with an exact replay check.
   - Unit tests covering every ending path, the replay check and the balance
     rules listed in the browser demo.
2. **3D scene (Godot)**
   - The *Meridian*, the *Gilded Oath*, the moon Orr with a stand-in for the
     wreck, a star field and a distant view of Selir.
   - A camera that orbits the scene and frames the two ships during the standoff.
   - Simple visual feedback for posture, shields and firing.
3. **Interface (Godot)**
   - Screens for standing orders, the night watch, the briefing (situation,
     questions, proposal cards with objections), the away board, the standoff
     (power, communications, posture, approaches, event feed, pause), execution,
     resolution and the final tag scene.
   - A side panel with officer trust, morale, Selir exposure, the Oath's meters,
     clues and the ship's log, as in the browser demo.
4. **Content packages**
   - Both ships load at runtime from `content/packages/<id>/`: a GLB model plus a
     JSON description (name, class, scale, hardpoints, shield and hull values).
   - Replacing a package's files changes the ship without code changes.
5. **Builds and checks**
   - GitHub Actions: core tests on every push; macOS and Windows builds attached
     to each pull request.
   - DCO sign-off check on every commit.

## Out of scope for 0.1

The Bridge Commander converter, a walkable bridge interior, 3D away missions,
audio and voice, editors, Linux builds, multiplayer, save files beyond the
command log.

## Done when

- The episode plays from start to finish in both builds.
- Every ending is reachable, and all tests pass.
- Replaying a recorded game rebuilds identical state.
- Swapping a ship package's files changes that ship with no code change.
- Miguel has playtested it and the open issues from his playtest are triaged.

## Milestones

| # | Milestone | Done when |
| --- | --- | --- |
| 1 | Repository setup | Godot .NET project and core solution build; CI runs core tests; DCO check active |
| 2 | Simulation core | All rules ported; tests cover every ending and the replay check |
| 3 | Scene and interface | The episode plays in the editor, wired to the core |
| 4 | Content packages | Both ships load from packages at runtime; swap test passes |
| 5 | Builds and playtest | Mac and Windows builds from CI; Miguel's playtest done |

## Pinned versions

| Tool | Version | Pinned in |
| --- | --- | --- |
| Godot, .NET edition | 4.8 stable (`4.8.stable.mono.official.6b1d9928d`) | `game/project.godot` (4.8), `game/FirstLight.csproj` (4.8.0) |
| .NET SDK | 11.0.101 | `global.json` |
| .NET target | .NET 10, the version Godot 4.8 is built for | `Directory.Build.props` |
| xUnit | xunit.v3 4.0.4 | `tests/Core.Tests/Core.Tests.csproj` |
