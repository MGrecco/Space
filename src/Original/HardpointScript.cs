// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace FirstLight.Original;

/// <summary>One thing a hardpoint script sets up: its kind, its name on screen, and
/// every setting made on it.</summary>
public sealed class Hardpoint(string kind, string name)
{
    public string Kind { get; } = kind;
    public string Name { get; } = name;
    public Dictionary<string, List<string[]>> Settings { get; } = [];
    public Dictionary<string, Vector3[]> Directions { get; } = [];

    /// <summary>Colors, such as "#ff3f00".</summary>
    public Dictionary<string, string> Colors { get; } = [];

    /// <summary>The settings something has asked for, so that a report can say which
    /// ones are used.</summary>
    public HashSet<string> Used { get; } = [];

    private bool Get(string setting, out List<string[]> set)
    {
        Used.Add(setting);
        return Settings.TryGetValue(setting, out set!);
    }

    /// <summary>Every value given for a setting that is set several times.</summary>
    public IReadOnlyList<string[]> All(string setting) => Get(setting, out var set) ? set : [];

    /// <summary>A setting that is a name, without what comes before the last dot of
    /// one like Part.EP_IMPULSE.</summary>
    public string Word(string setting) => Get(setting, out var set) ? set[^1][0].Split('.')[^1] : "";

    /// <summary>The directions given for a setting, or the usual ones.</summary>
    public Vector3[] Ways(string setting, params Vector3[] usual)
    {
        Used.Add(setting);
        return Directions.TryGetValue(setting, out var set) && set.Length >= usual.Length ? set : usual;
    }

    public string? Color(string setting)
    {
        Used.Add(setting);
        return Colors.GetValueOrDefault(setting);
    }

    public double Number(string setting, double usual = 0) =>
        Get(setting, out var set) && double.TryParse(set[^1][0], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : usual;

    public Vector3 Position => Get("SetPosition", out var set) && set[^1].Length == 3
        ? new(float.Parse(set[^1][0], CultureInfo.InvariantCulture), float.Parse(set[^1][1], CultureInfo.InvariantCulture), float.Parse(set[^1][2], CultureInfo.InvariantCulture)) : Vector3.Zero;

    /// <summary>The two ends of an arc, in degrees, the lower first. Some scripts
    /// give them the other way around.</summary>
    public (double From, double To) Arc(string setting)
    {
        if (!Get(setting, out var set) || set[^1].Length != 2) return (-30, 30);
        var ends = set[^1].Select(v => double.Parse(v, CultureInfo.InvariantCulture) * 180 / Math.PI).Order().ToArray();
        return (ends[0], ends[1]);
    }

    /// <summary>The value set for one side of the shields.</summary>
    public double Side(string setting, string side) =>
        Get(setting, out var set) && set.LastOrDefault(s => s.Length == 2 && s[0].EndsWith(side)) is { } found
            ? double.Parse(found[1], CultureInfo.InvariantCulture) : 0;
}

/// <summary>
/// Reads a Bridge Commander hardpoint script. The scripts are Python, but only
/// ever create things and set numbers on them, so they are read as text and
/// never run.
/// </summary>
public static partial class HardpointScript
{
    [GeneratedRegex(@"^(\w+)\s*=\s*App\.(\w+)Property_Create\(""([^""]*)""\)")] private static partial Regex Create();
    [GeneratedRegex(@"^(\w+)\s*=\s*App\.TGPoint3\(\)")] private static partial Regex Point();
    [GeneratedRegex(@"^(\w+)\.(Set\w+)\((.*)\)\s*$")] private static partial Regex Set();

    public static List<Hardpoint> Read(string text)
    {
        var all = new List<Hardpoint>();
        var byName = new Dictionary<string, Hardpoint>();
        var points = new Dictionary<string, Vector3>();
        var colors = new Dictionary<string, string>();
        foreach (var line in text.Split('\n').Select(l => l.TrimEnd()))
        {
            if (Create().Match(line) is { Success: true } made)
                all.Add(byName[made.Groups[1].Value] = new Hardpoint(made.Groups[2].Value, made.Groups[3].Value));
            else if (Point().Match(line) is { Success: true } point) points[point.Groups[1].Value] = Vector3.Zero;
            else if (Set().Match(line) is { Success: true } set)
            {
                var (who, what) = (set.Groups[1].Value, set.Groups[2].Value);
                var values = set.Groups[3].Value.Split(',').Select(v => v.Trim().Trim('"')).ToArray();
                if (what == "SetXYZ" && points.ContainsKey(who) && values.Length == 3)
                    points[who] = new(float.Parse(values[0], CultureInfo.InvariantCulture), float.Parse(values[1], CultureInfo.InvariantCulture), float.Parse(values[2], CultureInfo.InvariantCulture));
                else if (what == "SetRGBA" && values.Length == 4) colors[who] = Color(values); // the same name is used again and again
                else if (byName.TryGetValue(who, out var hardpoint))
                {
                    if (values.Length == 1 && colors.TryGetValue(values[0], out var color)) hardpoint.Colors[what] = color;
                    else if (values.All(points.ContainsKey)) hardpoint.Directions[what] = [.. values.Select(v => points[v])];
                    else if (hardpoint.Settings.TryGetValue(what, out var list)) list.Add(values);
                    else hardpoint.Settings[what] = [values];
                }
            }
        }
        return all;
    }

    /// <summary>Red, green and blue from 0 to 1, each perhaps written as a fraction
    /// such as 45.0 / 255.0, as a color code.</summary>
    public static string Color(IReadOnlyList<string> parts)
    {
        return "#" + string.Concat(parts.Take(3).Select(p => ((int)Math.Round(Math.Clamp(Value(p), 0, 1) * 255)).ToString("x2")));
        static double Value(string text)
        {
            var sides = text.Split('/').Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0).ToArray();
            return sides.Length == 2 && sides[1] != 0 ? sides[0] / sides[1] : sides[0];
        }
    }
}
