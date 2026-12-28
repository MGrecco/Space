// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.RegularExpressions;

namespace FirstLight.BcConvert;

/// <summary>The files that make up one ship in a Bridge Commander mod.</summary>
internal sealed partial record ModShip(string Name, string ModelFile, string? HardpointFile)
{
    [GeneratedRegex(@"""(FilenameHigh|HardpointFile|Name)""\s*:\s*""([^""]+)""")] private static partial Regex Stat();

    /// <summary>Finds the ships a mod folder describes. Paths in the scripts do not
    /// always match the case of the real files.</summary>
    public static List<ModShip> Find(string mod)
    {
        var files = Directory.GetFiles(mod, "*", SearchOption.AllDirectories);
        var byPath = files.ToLookup(f => Path.GetRelativePath(mod, f).Replace('\\', '/').ToLowerInvariant());
        var ships = new List<ModShip>();
        foreach (var script in files.Where(f => f.EndsWith(".py", StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(Path.GetDirectoryName(f)!).Equals("ships", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            var stats = Stat().Matches(File.ReadAllText(script)).GroupBy(m => m.Groups[1].Value).ToDictionary(g => g.Key, g => g.First().Groups[2].Value);
            if (!stats.TryGetValue("FilenameHigh", out var model)) continue;
            var found = byPath[model.Replace("//", "/").ToLowerInvariant()].FirstOrDefault();
            if (found is null) continue;
            var hardpoints = stats.TryGetValue("HardpointFile", out var name)
                ? files.FirstOrDefault(f => Path.GetFileName(f).Equals(name + ".py", StringComparison.OrdinalIgnoreCase)
                    && Path.GetFileName(Path.GetDirectoryName(f)!).Equals("hardpoints", StringComparison.OrdinalIgnoreCase)) : null;
            ships.Add(new(Path.GetFileNameWithoutExtension(script), found, hardpoints));
        }
        return ships;
    }

    /// <summary>The middle distance from hardpoints to the surface of the model, as
    /// a share of the model's size, if the model is scaled by a number.</summary>
    public static float Misfit(Vector3[] points, IReadOnlyList<Vector3> hardpoints, float scale)
    {
        var size = (points.Aggregate(Vector3.Max) - points.Aggregate(Vector3.Min)).Length() * scale;
        var distances = hardpoints.Select(h => points.Min(p => Vector3.Distance(p * scale, h))).Order().ToList();
        return distances.Count == 0 ? 0 : distances[distances.Count / 2] / size;
    }
}
