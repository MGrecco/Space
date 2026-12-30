// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>
/// Power, repairs and shields as the original game has them, for ships read from it.
/// docs/BC-FIDELITY.md says where each rule comes from.
/// </summary>
internal static class OriginalSystems
{
    /// <summary>The plant gives first, then the main battery, then the reserve, each
    /// up to what its conduit carries. What is left of the plant's output fills the
    /// main battery and then the reserve. A damaged plant gives less.</summary>
    public static void SharePower(World w, Ship ship, OriginalSpec original)
    {
        var (spec, needs) = (ship.Spec.Power, ship.Spec.Power.Needs);
        var asked = needs.Engines * ship.power[PowerSystem.Engines] + needs.Sensors * ship.power[PowerSystem.Sensors]
            + needs.Weapons * ship.power[PowerSystem.Weapons] + (ship.ShieldsRaised ? needs.Shields * ship.power[PowerSystem.Shields] : 0);
        var made = spec.Output * Plant(ship);
        var fromPlant = Math.Min(asked, made);
        var fromMain = Math.Min(Math.Min(asked - fromPlant, Math.Max(0, original.MainConduit - fromPlant)), ship.Battery / World.Step);
        var fromReserve = Math.Min(Math.Min(asked - fromPlant - fromMain, original.ReserveConduit), ship.Reserve / World.Step);
        var pulling = ship.weapons.Exists(t => t.Spec.Type == WeaponType.Tractor && t.FiringAt is not null) ? original.TractorDraw : 0;

        var before = ship.Supply;
        ship.Supply = asked <= 0 ? 1 : Math.Min(1, (fromPlant + fromMain + fromReserve) / asked);
        if (asked - fromPlant - fromMain - fromReserve < 1e-6) ship.Supply = 1; // rounding
        var spare = (made - fromPlant) * World.Step;
        var room = spec.Battery - ship.Battery;
        ship.Battery = Math.Clamp(ship.Battery + Math.Min(spare, room) - (fromMain + pulling) * World.Step, 0, spec.Battery);
        ship.Reserve = Math.Clamp(ship.Reserve + Math.Max(0, spare - room) - fromReserve * World.Step, 0, original.Reserve);
        if (before >= 1 && ship.Supply < 1) w.Report(EventKind.PowerShort, ship.Id);
    }

    /// <summary>What is left of the plants, as a share.</summary>
    private static double Plant(Ship ship)
    {
        double left = 0, all = 0;
        foreach (var part in ship.subsystems)
        {
            if (part.Spec.Kind != SubsystemKind.Power) continue;
            all += part.Strength;
            left += part.Condition;
        }
        return all > 0 ? left / all : 1;
    }

    private const string Hull = "hull";

    /// <summary>Teams take damaged parts in the order they were damaged, or as the
    /// captain says. With fewer parts than teams, several work on the same one. What
    /// was destroyed is beyond repair. The hull counts as a part.</summary>
    public static void Repair(World w, Ship ship, OriginalSpec original)
    {
        foreach (var part in ship.Parts)
        {
            var needs = !part.Destroyed && part.Condition < part.Strength;
            if (!needs) ship.damaged.Remove(part.Id);
            else if (!ship.damaged.Contains(part.Id)) ship.damaged.Add(part.Id);
        }
        if (ship.Hull >= ship.Spec.Hull) ship.damaged.Remove(Hull);
        else if (!ship.damaged.Contains(Hull)) ship.damaged.Add(Hull);
        if (ship.damaged.Count == 0) return;

        var teams = ship.Spec.Repair.Teams;
        var work = ship.damaged.OrderBy(id => Systems.Priority(ship, id)).Take(teams).ToList();
        var done = ship.Spec.Repair.Rate * ship.Working(SubsystemKind.Repair) * World.Step;
        for (var i = 0; i < teams; i++)
        {
            var id = work[i % work.Count];
            if (id == Hull) ship.Hull = Math.Min(ship.Spec.Hull, ship.Hull + done / original.HullComplexity);
            if (ship.Parts.FirstOrDefault(p => p.Id == id) is not { } part) continue;
            var worked = part.Works;
            part.Condition = Math.Min(part.Strength, part.Condition + done / (part is Weapon weapon ? weapon.Spec.Complexity : ((Subsystem)part).Spec.Complexity));
            if (!worked && part.Works) w.Report(EventKind.PartRepaired, ship.Id, detail: part.Id);
        }
    }

    /// <summary>The share of a hit that a shield stops. The weaker it is, the more
    /// gets through. The original's manual says so, but not how much.</summary>
    public static double Stops(Ship ship, Facing side)
    {
        var worn = 1 - ship.shields[(int)side] / ship.Spec.Shields.Strength[side];
        return 1 - worn * worn;
    }
}

/// <summary>Torpedoes of ships of the original game: tubes that load from one
/// store, with the kind the captain has chosen.</summary>
internal static class Torpedoes
{
    /// <summary>A ship starts with every tube loaded.</summary>
    public static void Fill(Ship ship)
    {
        foreach (var tube in Tubes(ship))
        {
            tube.Ready = Math.Min(tube.Spec.Ready, ship.magazine[ship.TorpedoKind]);
            ship.magazine[ship.TorpedoKind] -= tube.Ready;
        }
        Count(ship);
    }

    public static void Reload(Ship ship, Weapon tube, double pace)
    {
        if (ship.magazine.Length == 0 || tube.Ready >= tube.Spec.Ready || ship.magazine[ship.TorpedoKind] == 0) return;
        if (tube.Charge >= 1) tube.Charge = 0; // a new reload begins
        tube.Charge += World.Step * pace / tube.Spec.Recharge;
        if (tube.Charge < 1) return;
        tube.Ready++;
        ship.magazine[ship.TorpedoKind]--;
        Count(ship);
    }

    public static string? Choose(World w, Ship ship, int kind)
    {
        if (kind < 0 || kind >= ship.magazine.Length) return "there is no such torpedo aboard";
        if (kind == ship.TorpedoKind) return null;
        foreach (var tube in Tubes(ship))
        {
            ship.magazine[ship.TorpedoKind] += tube.Ready;
            (tube.Ready, tube.Charge) = (0, 0);
        }
        ship.TorpedoKind = kind;
        Count(ship);
        w.Report(EventKind.TorpedoChosen, ship.Id, detail: ship.Torpedo!.Name);
        return null;
    }

    private static IEnumerable<Weapon> Tubes(Ship ship) =>
        ship.magazine.Length == 0 ? [] : ship.weapons.Where(t => t.Spec.Type == WeaponType.Torpedo && !t.Destroyed);

    /// <summary>Each tube shows what is left in the store they share.</summary>
    private static void Count(Ship ship)
    {
        foreach (var tube in Tubes(ship)) tube.Aboard = ship.magazine[ship.TorpedoKind];
    }
}
