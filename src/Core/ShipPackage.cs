// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace FirstLight.Core;

/// <summary>What a content package says about itself, in package.json.</summary>
public sealed record PackageInfo(string Id, string Version, string Type, IReadOnlyDictionary<string, string> Dependencies);

/// <summary>A ship read from its folder. docs/SHIP-FORMAT.md explains the files.</summary>
public sealed record ShipPackage(PackageInfo Info, ShipSpec Ship, string ModelPath)
{
    /// <summary>Reads the package with an id from the first folder that has it.</summary>
    public static ShipPackage Load(IEnumerable<string> folders, string id)
    {
        var tried = folders.ToList();
        var folder = tried.Select(f => Path.Combine(f, id)).FirstOrDefault(f => File.Exists(Path.Combine(f, "package.json")))
            ?? throw new ContentException($"Package \"{id}\"", [$"there is no folder \"{id}\" with a package.json in {string.Join(" or ", tried)}"]);
        return Load(folder, tried);
    }

    private static ShipPackage Load(string folder, IReadOnlyList<string> folders)
    {
        var id = Path.GetFileName(folder);
        var info = ReadInfo(folder);
        var problems = new List<string>();
        if (info.Id != id) problems.Add($"package.json has the id \"{info.Id}\", but the folder is \"{id}\"");
        if (info.Type != "ship") problems.Add($"the type is \"{info.Type}\", not \"ship\"");
        foreach (var needed in info.Dependencies.Keys)
            if (!folders.Any(f => File.Exists(Path.Combine(f, needed, "package.json")))) problems.Add($"it needs the package \"{needed}\", which is not installed");
        if (problems.Count > 0) throw new ContentException($"Package \"{id}\"", problems);

        var file = Path.Combine(folder, "ship.json");
        if (!File.Exists(file)) throw new ContentException($"Package \"{id}\"", ["ship.json is missing"]);
        var ship = ShipFile.Read(File.ReadAllText(file), $"{id}/ship.json");
        // Packages may come from anyone, so they may only point at their own files.
        if (ship.Model != Path.GetFileName(ship.Model) || ship.Model.Contains('\\') || !ship.Model.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
            throw new ContentException($"{id}/ship.json", ["model: must be the name of a .glb file in the package folder"]);
        var model = Path.Combine(folder, ship.Model);
        if (!File.Exists(model)) throw new ContentException($"Package \"{id}\"", [$"the model file {ship.Model} is missing"]);
        return new ShipPackage(info, ship, model);
    }

    /// <summary>The ids of the ships in some folders, the earliest folder first.</summary>
    public static IReadOnlyList<string> List(IEnumerable<string> folders) =>
        [.. folders.Where(Directory.Exists).SelectMany(f => Directory.GetDirectories(f).Order(StringComparer.Ordinal))
            .Where(d => File.Exists(Path.Combine(d, "ship.json"))).Select(d => Path.GetFileName(d)).Distinct()];

    private static PackageInfo ReadInfo(string folder)
    {
        var file = $"{Path.GetFileName(folder)}/package.json";
        try
        {
            return JsonSerializer.Deserialize<PackageInfo>(File.ReadAllText(Path.Combine(folder, "package.json")), ShipFile.Json)
                ?? throw new ContentException(file, ["the file is empty"]);
        }
        catch (JsonException e) { throw new ContentException(file, [e.Message]); }
    }
}
