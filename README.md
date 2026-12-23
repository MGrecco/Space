# First Light

A modern starship command engine in the spirit of Bridge Commander. You command a
ship in real time in 3D; creators bring their own ships and missions. First Light,
set in the original Concord of Worlds universe, is its first mission set.

**Status:** version 0.1 in development. See `docs/SCOPE-0.1.md`.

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

To run the game, open `game/project.godot` in Godot and press Play.

| Folder | Contents |
| --- | --- |
| `src/Core` | The simulation: every rule, with no engine references |
| `tests/Core.Tests` | Tests for the rules |
| `content/packages` | The ships; see `docs/SHIP-FORMAT.md` |
| `game` | The Godot project: what the player sees |
| `scripts` | Checks used by CI (the automatic checks on GitHub) |
