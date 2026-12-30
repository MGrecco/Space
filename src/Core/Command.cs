// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
namespace FirstLight.Core;

/// <summary>
/// Who commands a ship that flies itself. Each trait is from 0 to 100. Resolve
/// is how long they fight against the odds, Pride how much they hate to yield,
/// and Care how much their crew's lives weigh. The second in command may see
/// things differently, and takes over if the captain loses the crew.
/// </summary>
public sealed record Captain(string Name, int Resolve = 50, int Pride = 50, int Care = 50, Officer? Second = null);

/// <summary>A second in command. Loyalty is to the captain.</summary>
public sealed record Officer(string Name, int Loyalty = 70, int Resolve = 50, int Pride = 50, int Care = 50);

/// <summary>How captains judge a fight, when they give up, and when their crews
/// give up on them.</summary>
public static class Command
{
    /// <summary>Seconds a captain is without hope before striking the colors, and
    /// seconds a crew bears with a captain who will not.</summary>
    private const double Hesitation = 10, Patience = 24;

    /// <summary>Below this hold on the crew, a second in command may act.</summary>
    private const double LooseGrip = 33;

    /// <summary>No one gives up a ship that is hardly hurt.</summary>
    private const double HurtAt = 0.45;

    /// <summary>A captain judges the fight this often, in steps.</summary>
    internal const int Interval = World.TicksPerSecond;

    /// <summary>Confusion on the bridge after a mutiny, in steps.</summary>
    internal const int Turmoil = 8 * World.TicksPerSecond;

    /// <summary>
    /// The captain's estimate of winning, from 0 to 1. Each side counts as its
    /// firepower times what it can still take, friends in sight included. The
    /// state of an enemy that has not been scanned is partly a guess, and a
    /// captain guesses that it is better off than it is.
    /// </summary>
    public static double ChanceOf(World w, Ship ship, Ship enemy)
    {
        double ours = 0, theirs = 0;
        foreach (var other in w.ships)
        {
            if (other.Destroyed || other.Surrendered || other != ship && !ship.Sees(other.Id)) continue;
            if (other.Faction == ship.Faction) ours += Might(other, known: true);
            else if (other.Faction == enemy.Faction) theirs += Might(other, ship.contacts.Exists(c => c.Id == other.Id && c.Scanned));
        }
        return ours * ours + theirs * theirs is > 0 and var both ? ours * ours / both : 0.5;
    }

    private static double Might(Ship ship, bool known)
    {
        double fire = 0, all = 0;
        foreach (var weapon in ship.weapons)
        {
            var spec = weapon.Spec;
            var rate = spec.Type switch
            {
                WeaponType.Tractor => 0,
                WeaponType.Beam => spec.Damage * spec.Duration / (spec.Duration + spec.Recharge),
                _ => (spec.Type == WeaponType.Torpedo && ship.Torpedo is { } torpedo ? torpedo.Damage : spec.Damage) / (spec.Recharge * spec.ShotCost)
            };
            all += rate;
            if (weapon.Works && (spec.Type != WeaponType.Torpedo || weapon.Ready + weapon.Aboard > 0)) fire += rate;
        }
        fire *= ship.Working(SubsystemKind.WeaponControl);
        double shields = 0, full = 0;
        for (var i = 0; i < ship.shields.Length; i++)
        {
            full += ship.Spec.Shields.Strength[(Facing)i];
            if (ship.CanShield && !ship.shieldsDown[i]) shields += ship.shields[i];
        }
        // About half the shields face the enemy in the course of a fight.
        double life = ship.Hull + shields / 2, whole = ship.Spec.Hull + full / 2;
        return known ? fire * life : (fire + all) / 2 * (life + whole) / 2;
    }

    /// <summary>The chance of winning below which someone would rather yield.
    /// Their people's sense of shame, their own nature, the harm already done, their
    /// crew's morale and what they think of the enemy all move it.</summary>
    public static double YieldsBelow(World w, Ship ship, Ship enemy, int resolve, int pride, int care)
    {
        var people = w.factions[ship.Faction];
        var will = (0.45 * resolve + 0.35 * people.Shame + 0.2 * pride) / 100;
        var harm = 1 - ship.Hull / ship.Spec.Hull;
        // It is easier to yield to someone who can be trusted with the crew.
        var trust = ship.stances.TryGetValue(enemy.Id, out var stance) ? stance.Trust : people.FirstStance.Trust;
        return Math.Clamp(0.20 * (1 - will) + 0.14 * harm * care / 100 + 0.06 * (trust - 30) / 100 + Morale.Despair(ship), 0.01, 0.4);
    }

    /// <summary>How firmly the captain holds the crew, from 0 to 100.</summary>
    public static double GripOf(World w, Ship ship, Ship enemy)
    {
        var people = w.factions[ship.Faction];
        var standing = ship.stances.TryGetValue(enemy.Id, out var stance) ? stance.Standing : people.FirstStance.Standing;
        return 0.4 * (ship.Captain?.Second?.Loyalty ?? 100) + 0.3 * people.Discipline + 0.3 * standing + Morale.Hold(ship);
    }

    /// <summary>Weighs whether to go on. True once the captain, or a crew that has
    /// had enough, has given the ship up as lost.</summary>
    internal static bool HasHadEnough(World w, Ship ship, Ship enemy)
    {
        if (ship.Captain is not { } captain || ship.Hull > ship.Spec.Hull * HurtAt) return false;
        var chance = ChanceOf(w, ship, enemy);
        var yields = chance < YieldsBelow(w, ship, enemy, captain.Resolve, captain.Pride, captain.Care);
        var second = captain.Second;
        var secondYields = second is not null && chance < YieldsBelow(w, ship, enemy, second.Resolve, second.Pride, second.Care);

        const double passed = Interval * World.Step;
        if (yields && ship.Doubt == 0) w.Report(EventKind.Wavering, ship.Id, enemy.Id);
        ship.Doubt = yields ? ship.Doubt + passed : 0;
        ship.Unrest = secondYields && !yields ? ship.Unrest + passed : 0;

        var loose = second is not null && !w.off.Contains(Addition.Mutiny) && GripOf(w, ship, enemy) < LooseGrip;
        if (ship.Doubt >= Hesitation) return Strikes(w, ship, enemy);
        if (loose && ship.Unrest >= Patience)
        {
            Mutiny(w, ship, second!, "yield"); // the second will not die for the captain's pride
            return true;
        }
        return false;
    }

    /// <summary>The captain gives the order to surrender. True if it is obeyed: a
    /// second in command who will not hear of it may take over instead.</summary>
    internal static bool Strikes(World w, Ship ship, Ship enemy)
    {
        if (ship.Captain?.Second is not { } second || GripOf(w, ship, enemy) >= LooseGrip
            || ChanceOf(w, ship, enemy) < YieldsBelow(w, ship, enemy, second.Resolve, second.Pride, second.Care)) return true;
        Mutiny(w, ship, second, "fight");
        return false;
    }

    /// <summary>True if the captain would accept a demand to surrender now. Being
    /// asked gives them a way out, which the proud find harder to take.</summary>
    internal static bool WouldYield(World w, Ship ship, Ship enemy) =>
        ship.Captain is { } c && ship.Hull <= ship.Spec.Hull * HurtAt
        && ChanceOf(w, ship, enemy) < YieldsBelow(w, ship, enemy, c.Resolve, c.Pride, c.Care) + 0.15 * (1 - c.Pride / 100.0);

    private static void Mutiny(World w, Ship ship, Officer second, string aim)
    {
        w.Report(EventKind.Mutiny, ship.Id, second.Name, aim);
        ship.Captain = new(second.Name, second.Resolve, second.Pride, second.Care);
        (ship.Doubt, ship.Unrest, ship.TurmoilUntil) = (0, 0, w.Time + Turmoil);
    }
}
