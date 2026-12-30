// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.RegularExpressions;

namespace FirstLight.Original;

/// <summary>What the script of a pulse or torpedo says about it.</summary>
public sealed class ShotScript(string text)
{
    public string? Name => Regex.Match(text, """def GetName\(\):\s*return\s*\(?\s*['"]([^'"]+)""") is { Success: true } found ? found.Groups[1].Value : null;
    public double? Damage => Returns("GetDamage");
    public double? Speed => Returns("GetLaunchSpeed");
    public double? Guidance => Returns("GetGuidanceLifetime");
    public double? Turning => Returns("GetMaxAngularAccel");

    /// <summary>The color of the glow around it.</summary>
    public string? Glow => Regex.Match(text, @"Glow\w*\.SetRGBA\(([^)]*)\)") is { Success: true } found && found.Groups[1].Value.Split(',') is { Length: >= 3 } parts
        ? HardpointScript.Color(parts) : null;

    private double? Returns(string function) =>
        Regex.Match(text, $@"def {function}\(\):\s*return\s*\(?\s*([\d.]+)") is { Success: true } found ? double.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture) : null;
}
