// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
namespace FirstLight.Core;

/// <summary>What beams are set to do. Full destroys. Disable knocks parts out
/// and spares the rest. Crew goes for the people, and spares the ship.</summary>
public enum BeamSetting { Full, Disable, Crew }

/// <summary>
/// The spirit of a crew, from 0 to 100. It falls with every loss and rises with
/// every blow that lands, and slowly settles again. A crew in good heart works a
/// little faster; one that has lost heart brings its captain closer to giving up
/// and holds to the captain less.
/// </summary>
public static class Morale
{
    /// <summary>Where a crew starts, and returns to when it is left in peace.</summary>
    public const double Steady = 60;

    /// <summary>Below this a crew is shaken, until it is back above the second.</summary>
    private const double ShakenAt = 30, CalmAt = 45;

    /// <summary>Points regained or lost a second on the way back to steady.</summary>
    private const double Settling = 0.05;

    /// <summary>For losing the whole hull, or the whole crew, bit by bit.</summary>
    private const double ForHull = 35, ForCrew = 45;

    /// <summary>The share of a loss that lifts the crew that caused it.</summary>
    private const double Cheer = 0.5;

    /// <summary>What single events cost those they happen to.</summary>
    internal const double ShieldLost = 3, PartLost = 2, SectionLost = 6, Boarders = 6;

    internal static void Lose(World w, Ship ship, string? by, double amount)
    {
        Change(w, ship, -amount);
        if (w.FindShip(by) is { } other && other != ship) Change(w, other, amount * Cheer);
    }

    internal static void Hurt(World w, Ship ship, string? by, double hullShare, double crewShare) =>
        Lose(w, ship, by, hullShare * ForHull + crewShare * ForCrew);

    internal static void Settle(World w, Ship ship)
    {
        var step = Settling * World.Step;
        ship.Morale += Math.Clamp(Steady - ship.Morale, -step, step);
        if (ship.Morale > CalmAt) ship.Shaken = false;
    }

    private static void Change(World w, Ship ship, double by)
    {
        if (ship.Destroyed || ship.Spec.Original is not null || w.off.Contains(Addition.Morale)) return;
        ship.Morale = Math.Clamp(ship.Morale + by, 0, 100);
        if (ship.Morale >= ShakenAt || ship.Shaken || ship.Surrendered) return;
        ship.Shaken = true;
        w.Report(EventKind.Shaken, ship.Id);
    }

    /// <summary>What morale does to a crew's pace: 1 when steady.</summary>
    internal static double Pace(Ship ship) => 1 + 0.1 * (ship.Morale - Steady) / Steady;

    /// <summary>Added to the chance of winning below which a captain yields.</summary>
    internal static double Despair(Ship ship) => 0.1 * (Steady - ship.Morale) / 100;

    /// <summary>Added to a captain's hold on the crew.</summary>
    internal static double Hold(Ship ship) => 0.08 * (ship.Morale - Steady);
}
