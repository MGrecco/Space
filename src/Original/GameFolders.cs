// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Original;

/// <summary>
/// The folders of the original game and of mods, which are only ever read. The first
/// folder that has a file wins, so mods come before the game. Names in the scripts do
/// not always match the case of the real files.
/// </summary>
public sealed class GameFolders
{
    private readonly Dictionary<string, string> shots = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedDictionary<string, ModShip> ships = new(StringComparer.OrdinalIgnoreCase);

    public GameFolders(IEnumerable<string> folders)
    {
        foreach (var folder in folders.Where(Directory.Exists))
        {
            foreach (var ship in ModShip.Find(folder)) ships.TryAdd(ship.Name, ship);
            foreach (var file in Directory.EnumerateFiles(folder, "*.py", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                if (Path.GetFileName(Path.GetDirectoryName(file)!).Equals("projectiles", StringComparison.OrdinalIgnoreCase)) shots.TryAdd(Path.GetFileNameWithoutExtension(file), file);
        }
    }

    /// <summary>Every ship found, in order of name.</summary>
    public IReadOnlyCollection<ModShip> Ships => ships.Values;

    public ModShip? Ship(string name) => ships.GetValueOrDefault(name);

    /// <summary>The script of a pulse or torpedo, from a name such as
    /// Tactical.Projectiles.Something, or null if no folder has it.</summary>
    public ShotScript? Shot(string name) => shots.TryGetValue(name.Split('.')[^1], out var file) ? new(File.ReadAllText(file)) : null;
}
