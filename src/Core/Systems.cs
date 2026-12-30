// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Power, shields and repairs.</summary>
internal static class Systems
{
    /// <summary>The most power a system takes, as a multiple of normal.</summary>
    public const double MostPower = 1.25;

    /// <summary>What a tractor beam draws each second while it holds a ship.</summary>
    private const double TractorNeed = 20;

    public static void Run(World w, Ship ship)
    {
        if (ship.Spec.Original is { } original)
        {
            OriginalSystems.SharePower(w, ship, original);
            OriginalSystems.Repair(w, ship, original);
        }
        else
        {
            SharePower(w, ship);
            Repair(w, ship);
        }
        if (ship.ShieldsRaised) RestoreShields(ship);
    }

    /// <summary>The plant feeds the systems; the battery covers a shortfall and
    /// takes any surplus. If both run out, every system gets the same share.</summary>
    private static void SharePower(World w, Ship ship)
    {
        var (spec, needs) = (ship.Spec.Power, ship.Spec.Power.Needs);
        var asked = (needs.Engines * ship.power[PowerSystem.Engines] + needs.Sensors * ship.power[PowerSystem.Sensors]
            + needs.Weapons * ship.power[PowerSystem.Weapons]
            + ship.weapons.Count(t => t.Spec.Type == WeaponType.Tractor && t.FiringAt is not null) * TractorNeed
            + (ship.ShieldsRaised ? needs.Shields * ship.power[PowerSystem.Shields] : 0)) * World.Step;
        var made = spec.Output * ship.Working(SubsystemKind.Power) * World.Step;
        var before = ship.Supply;
        var available = made + ship.Battery;
        ship.Supply = asked <= available || asked == 0 ? 1 : available / asked;
        ship.Battery = Math.Clamp(available - asked, 0, spec.Battery);
        if (before >= 1 && ship.Supply < 1) w.Report(EventKind.PowerShort, ship.Id);
    }

    private static void RestoreShields(Ship ship)
    {
        var effect = ship.Effect(PowerSystem.Shields);
        for (var i = 0; i < ship.shields.Length; i++)
        {
            var full = ship.Spec.Shields.Strength[(Facing)i];
            ship.shields[i] = Math.Min(full, ship.shields[i] + ship.Spec.Shields.Recharge[(Facing)i] * effect * World.Step);
            if (ship.shields[i] >= full * 0.1) ship.shieldsDown[i] = false;
        }
    }

    /// <summary>A wrecked part is patched up at this share of the usual rate.</summary>
    private const double PatchRate = 0.35;

    /// <summary>Each team works on one damaged part. A part that was destroyed is
    /// slower to repair and stays weak. The hull cannot be repaired in flight.</summary>
    private static void Repair(World w, Ship ship)
    {
        var damaged = ship.Parts.Where(p => p.Condition < p.RepairLimit).ToList();
        if (damaged.Count == 0) return;
        var rate = ship.Spec.Repair.Rate * ship.Working(SubsystemKind.Repair) * Crews.Skill(ship) * World.Step;
        // Parts that are out come before parts that are only damaged. OrderBy keeps
        // the ship's own order for parts with the same priority.
        foreach (var part in damaged.OrderBy(p => Priority(ship, p.Id)).ThenBy(p => p.Works).Take(ship.Spec.Repair.Teams))
        {
            var worked = part.Works;
            part.Condition = Math.Min(part.RepairLimit, part.Condition + (part.Wrecked ? rate * PatchRate : rate));
            if (!worked && part.Works)
            {
                w.Report(EventKind.PartRepaired, ship.Id, detail: part.Id);
                Crews.Learn(ship, 0.2);
            }
        }
    }

    internal static int Priority(Ship ship, string part)
    {
        for (var i = 0; i < ship.repairsFirst.Count; i++) if (ship.repairsFirst[i] == part) return i;
        return int.MaxValue;
    }
}
