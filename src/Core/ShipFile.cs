// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace FirstLight.Core;

/// <summary>Reads ship.json files and says exactly what is wrong with a bad one.</summary>
public static class ShipFile
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Reads a ship from the text of a ship.json file. The name is used
    /// in error messages.</summary>
    public static ShipSpec Read(string text, string fileName = "ship.json")
    {
        ShipSpec ship;
        try
        {
            ship = JsonSerializer.Deserialize<ShipSpec>(text, Json) ?? throw new JsonException("the file is empty");
        }
        catch (JsonException e)
        {
            var place = e.LineNumber is { } line ? $", line {line + 1}" : "";
            throw new ContentException(fileName + place, [e.Message]);
        }
        var problems = Check(ship);
        return problems.Count == 0 ? ship : throw new ContentException(fileName, problems);
    }

    /// <summary>Everything wrong with a ship, each with the place to look.</summary>
    public static IReadOnlyList<string> Check(ShipSpec s)
    {
        var problems = new List<string>();
        Positive(s.Scale, "scale");
        Positive(s.Radius, "radius");
        Positive(s.Mass, "mass");
        Positive(s.Hull, "hull");
        Require(s.Size is not { } size || size.X > 0 && size.Y > 0 && size.Z > 0, "size", "the width, height and length must all be more than 0");
        Color(s.Shields.Color, "shields.color");
        if (s.Look is { } look) NotNegative(look.PlumeSize, "look.plumeSize");
        Positive(s.Power.Output, "power.output");
        NotNegative(s.Power.Battery, "power.battery");
        foreach (var (need, name) in new[] {
            (s.Power.Needs.Engines, "engines"), (s.Power.Needs.Shields, "shields"),
            (s.Power.Needs.Sensors, "sensors"), (s.Power.Needs.Weapons, "weapons") })
            NotNegative(need, $"power.needs.{name}");
        if (s.Engines is { } e)
        {
            Positive(e.MaxSpeed, "engines.maxSpeed");
            Positive(e.Acceleration, "engines.acceleration");
            Positive(e.TurnRate, "engines.turnRate");
            Positive(e.TurnAcceleration, "engines.turnAcceleration");
        }
        foreach (var side in Enum.GetValues<Facing>())
        {
            var name = side.ToString().ToLowerInvariant();
            NotNegative(s.Shields.Strength[side], $"shields.strength.{name}");
            NotNegative(s.Shields.Recharge[side], $"shields.recharge.{name}");
        }
        Positive(s.Sensors.Range, "sensors.range");
        Positive(s.Sensors.ScanRange, "sensors.scanRange");
        Positive(s.Sensors.ScanTime, "sensors.scanTime");
        Require(s.Repair.Teams >= 0, "repair.teams", "cannot be negative");
        NotNegative(s.Repair.Rate, "repair.rate");

        for (var i = 0; i < s.Subsystems.Count; i++)
        {
            var (part, at) = (s.Subsystems[i], $"subsystems[{i}] \"{s.Subsystems[i].Id}\"");
            Positive(part.Strength, $"{at}.strength");
            Share(part.DisabledAt, $"{at}.disabledAt");
        }
        for (var i = 0; i < s.Weapons.Count; i++) CheckWeapon(s.Weapons[i], $"weapons[{i}] \"{s.Weapons[i].Id}\"");

        if (s.Crew is { } crew)
        {
            Require(crew.Size >= 1, "crew.size", "must be at least 1");
            Require(crew.StrikeTeam >= 0 && crew.StrikeTeam <= crew.Size, "crew.strikeTeam", "must be from 0 up to the size of the crew");
            Require(crew.Experience is >= 0 and <= 100, "crew.experience", "must be from 0 to 100");
        }
        var sections = s.Sections ?? [];
        for (var i = 0; i < sections.Count; i++)
        {
            var (section, at) = (sections[i], $"sections[{i}] \"{sections[i].Id}\"");
            Positive(section.Strength, $"{at}.strength");
            foreach (var id in section.Parts)
            {
                var part = s.Subsystems.FirstOrDefault(p => p.Id == id);
                Require(part is not null || s.Weapons.Any(w => w.Id == id), $"{at}.parts", $"there is no subsystem or weapon \"{id}\"");
                Require(part?.Critical != true, $"{at}.parts", $"\"{id}\" is critical, so it cannot be in a section that breaks off");
                Require(sections.Count(other => other.Parts.Contains(id)) == 1, $"{at}.parts", $"\"{id}\" is in more than one section");
            }
        }
        foreach (var id in s.Subsystems.Select(p => p.Id).Concat(s.Weapons.Select(w => w.Id)).Concat(sections.Select(x => x.Id)).GroupBy(id => id).Where(g => g.Count() > 1))
            problems.Add($"the id \"{id.Key}\" is used {id.Count()} times; every subsystem, weapon and section needs its own");
        foreach (var needed in new[] { SubsystemKind.Power, SubsystemKind.Shields, SubsystemKind.Sensors })
            Require(s.Subsystems.Any(p => p.Kind == needed), "subsystems", $"needs at least one of kind \"{needed.ToString().ToLowerInvariant()}\"");
        Require(s.Engines is null || s.Subsystems.Any(p => p.Kind == SubsystemKind.Engines), "subsystems",
            "needs at least one of kind \"engines\", because the ship has engines");
        return problems;

        void CheckWeapon(WeaponSpec w, string at)
        {
            Positive(w.Strength, $"{at}.strength");
            Positive(w.Range, $"{at}.range");
            NotNegative(w.Damage, $"{at}.damage");
            NotNegative(w.Blast, $"{at}.blast");
            if (w.Color is not null) Color(w.Color, $"{at}.color");
            Require(w.Strip is null || w.Type == WeaponType.Beam, $"{at}.strip", "only a beam can have one");
            Require(w.Strip is not { Count: < 2 }, $"{at}.strip", "needs at least two points");
            NotNegative(w.Guidance, $"{at}.guidance");
            Require(w.FullRange >= 0 && w.FullRange <= w.Range, $"{at}.fullRange", "must be from 0 up to the weapon's range");
            Positive(w.Recharge, $"{at}.recharge");
            Share(w.DisabledAt, $"{at}.disabledAt");
            Require(w.Forward.Length > 0.001 && w.Up.Length > 0.001 && w.Forward.Direction().Cross(w.Up.Direction()).Length > 0.001,
                at, "forward and up must be two different directions");
            Require(w.Arc.Left is >= 0 and <= 180 && w.Arc.Right is >= 0 and <= 180, $"{at}.arc", "left and right must be from 0 to 180");
            Require(w.Arc.Down is >= 0 and <= 90 && w.Arc.Up is >= 0 and <= 90, $"{at}.arc", "down and up must be from 0 to 90");
            if (w.Type == WeaponType.Tractor) { Positive(w.Pull, $"{at}.pull"); return; }
            if (w.Type == WeaponType.Beam) Positive(w.Duration, $"{at}.duration");
            else Positive(w.Speed, $"{at}.speed");
            if (w.Type != WeaponType.Torpedo) return;
            NotNegative(w.TurnRate, $"{at}.turnRate");
            Require(w.Ready >= 1, $"{at}.ready", "must be at least 1");
            Require(w.Ammunition >= 0, $"{at}.ammunition", "cannot be negative");
        }

        void Require(bool ok, string place, string problem) { if (!ok) problems.Add($"{place}: {problem}"); }
        void Positive(double value, string place) => Require(value > 0, place, $"must be more than 0, but is {value}");
        void Color(string value, string place) => Require(value.Length == 7 && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit), place, $"must be a color such as \"#ff5a1f\", but is \"{value}\"");
        void NotNegative(double value, string place) => Require(value >= 0, place, $"cannot be negative, but is {value}");
        void Share(double value, string place) => Require(value is >= 0 and < 1, place, $"must be from 0 up to 1, but is {value}");
    }
}

/// <summary>A content file that cannot be used, where, and everything wrong with it.</summary>
public sealed class ContentException(string place, IReadOnlyList<string> problems)
    : Exception($"{place}: {string.Join("; ", problems)}")
{
    public IReadOnlyList<string> Problems => problems;
}
