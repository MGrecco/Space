# First Light

A starship command game about exploration, diplomacy and restraint, set in the
original Concord of Worlds universe, and built on an open, moddable platform.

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
| `src/Core` | Game rules, with no engine references |
| `tests/Core.Tests` | Tests for the rules |
| `game` | The Godot project: what the player sees |
| `scripts` | Checks used by CI (the automatic checks on GitHub) |
