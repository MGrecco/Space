// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>
/// Ships that run into each other or into a moon, warnings before it happens,
/// and ramming on purpose. Speed counts most, squared; then weight; then how
/// dense a hull is, so a compact armored ship comes off better than a large
/// hollow one of the same weight.
/// </summary>
public static class Collisions
{
    /// <summary>Two equal ships that meet at this speed each lose half a hull.</summary>
    private const double Ruinous = 400;

    /// <summary>Touching this gently does no harm.</summary>
    internal const double Gentle = 15;

    /// <summary>What is left of the speed at which two hulls met.</summary>
    private const double Bounce = 0.2;

    /// <summary>Seconds before an impact at which the crew gives warning, and the
    /// seconds a ship that flies itself allows for turning away.</summary>
    private const double Warning = 8, TurnsFor = 9;

    /// <summary>Tonnes in a cubic meter of ship.</summary>
    public static double Density(Ship ship)
    {
        var size = ship.HalfSize;
        return ship.Spec.Mass / (4 * Math.PI / 3 * size.X * size.Y * size.Z);
    }

    /// <summary>What an impact would cost each ship, as a share of its whole hull.</summary>
    public static (double Ours, double Theirs) Cost(Ship ours, Ship theirs, double speed)
    {
        var force = Math.Max(0, speed - Gentle) / Ruinous;
        double a = ours.Spec.Mass, b = theirs.Spec.Mass, met = a * b / (a + b);
        double hardA = Math.Sqrt(Density(ours)), hardB = Math.Sqrt(Density(theirs));
        var energy = 2 * met * force * force / (hardA + hardB);
        return (energy * hardB / a, energy * hardA / b);
    }

    /// <summary>What running into a rock costs a ship, as a share of its whole hull.</summary>
    internal static double CostOfRock(Ship ship, Rock rock, double speed)
    {
        var force = Math.Max(0, speed - Gentle) / Ruinous;
        double hard = Math.Sqrt(Density(ship)), rocky = Math.Sqrt(Rocks.Density), met = rock.Mass / (ship.Spec.Mass + rock.Mass);
        return 2 * met * force * force * rocky / (hard + rocky);
    }

    /// <summary>The speed a ship can expect to ram another at.</summary>
    public static double RammingSpeed(Ship ship, Ship target)
    {
        var way = (target.Position - ship.Position).Direction(ship.Bow);
        var top = (ship.Spec.Engines?.MaxSpeed ?? 0) * ship.Effect(PowerSystem.Engines);
        return Math.Max(0, top * 0.9 - target.Velocity.Dot(way));
    }

    /// <summary>The first thing a ship will run into if nothing changes, and in
    /// how many seconds.</summary>
    public static (ISpaceObject What, double Seconds)? Ahead(World w, Ship ship, double within = Warning)
    {
        (ISpaceObject, double)? first = null;
        if (!ship.Here) return null;
        foreach (var other in w.ships)
            if (other != ship && other.Here && Meets(ship, other, other.Velocity, 0) is { } time) Note(other, time);
        foreach (var body in w.bodies) if (Meets(ship, body, Vec3.Zero, 0) is { } time) Note(body, time);
        foreach (var rock in w.rocks) if (Meets(ship, rock, rock.Velocity, 0) is { } time) Note(rock, time);
        return first;

        void Note(ISpaceObject what, double time) { if (time <= within && !(first?.Item2 <= time)) first = (what, time); }
    }

    /// <summary>Seconds until two objects touch, or come within a margin of it.</summary>
    private static double? Meets(Ship ship, ISpaceObject other, Vec3 velocity, double margin)
    {
        var apart = ship.Position - other.Position;
        var closing = ship.Velocity - velocity;
        var square = closing.Dot(closing);
        if (square < Gentle * Gentle || apart.Dot(closing) >= 0) return null;
        var nearest = -apart.Dot(closing) / square;
        var miss = apart + closing * nearest;
        var reach = Reach(ship, other, miss.Length > 1 ? miss : apart) + margin;
        var inside = reach * reach - miss.Dot(miss);
        return inside <= 0 ? null : Math.Max(0, nearest - Math.Sqrt(inside / square));
    }

    /// <summary>How far apart two middles are when the hulls touch.</summary>
    internal static double Reach(Ship ship, ISpaceObject other, Vec3 way) =>
        ship.ReachToward(-way) + (other is Ship hull ? hull.ReachToward(way) : other.Radius);

    /// <summary>Turns a heading away from anything that would be hit. People at the
    /// helm do this by themselves; it is only left out when steering by hand.</summary>
    private static bool StopsShortOf(World w, Ship ship, Body body)
    {
        // A ship on its way to stop near something will not reach what lies behind it.
        if (ship.Maneuver is not { Kind: ManeuverKind.Intercept, Distance: > 0 } m || w.Find(m.Target) is not { } target) return false;
        var back = ship.Position - target.Position;
        if (back.Length <= m.Distance) return false;
        var (stop, way) = (target.Position + back.Direction() * m.Distance, back.Direction());
        var nearest = stop + way * Math.Clamp((body.Position - stop).Dot(way), 0, back.Length - m.Distance);
        return nearest.DistanceTo(body.Position) > body.Radius + ship.Radius * 2;
    }

    internal static Vec3 Clear(World w, Ship ship, Vec3 heading)
    {
        // A plotted course goes around moons by itself, and may pass low over one.
        foreach (var body in w.bodies) if (ship.Maneuver.Kind != ManeuverKind.Route && !StopsShortOf(w, ship, body)) heading = Around(body, Vec3.Zero, heading);
        foreach (var other in w.ships) if (other != ship && other.Here) heading = Around(other, other.Velocity, heading);
        // One that we have in tow comes along behind.
        foreach (var rock in w.rocks) if (!rock.Held) heading = Around(rock, rock.Velocity, heading);
        return heading;

        Vec3 Around(ISpaceObject other, Vec3 velocity, Vec3 heading)
        {
            var apart = ship.Position - other.Position;
            var closing = ship.Velocity - velocity;
            if (closing.Dot(closing) < 1 || apart.Dot(closing) >= 0) return heading;
            // Pass on the side we are already on. Two ships that meet head on
            // each choose their own right.
            var side = other is not Body ? apart + closing * (-apart.Dot(closing) / closing.Dot(closing)) : apart;
            var away = side.Length > 1 ? side.Direction() : closing.Cross(Vec3.Up).Direction(Vec3.Starboard);
            // Turn no earlier than it takes to get out of the way.
            var wide = Reach(ship, other, away) + ship.Radius * 0.4;
            var toGo = wide - (other is not Body ? side.Length : 0);
            var time = other is not Body ? -apart.Dot(closing) / closing.Dot(closing) : (apart.Length - wide) / Math.Max(1, -closing.Dot(away));
            if (toGo <= 0 || time > TurnsFor + Math.Sqrt(2 * toGo / ship.Spec.Engines!.Acceleration) * 1.2) return heading;
            var into = Math.Min(0, heading.Dot(away));
            return (heading - away * into + away * 1.5).Direction(away);
        }
    }

    /// <summary>Warns each crew once when it is about to hit something.</summary>
    internal static void Warn(World w)
    {
        foreach (var ship in w.ships)
        {
            if (!ship.Here) continue;
            if (Ahead(w, ship) is not { } danger)
            {
                if (w.Time > ship.WarnedUntil) ship.WarnedOf = null;
                continue;
            }
            ship.WarnedUntil = w.Time + 3 * World.TicksPerSecond;
            var rammed = danger.What is Ship { Maneuver.Kind: ManeuverKind.Ram } rammer && rammer.Maneuver.Target == ship.Id;
            var of = danger.What.Id + (rammed ? " ramming" : "");
            if (ship.WarnedOf == of) continue;
            ship.WarnedOf = of;
            w.Report(EventKind.CollisionAhead, ship.Id, danger.What.Id, rammed ? "Ramming" : ship.Maneuver.Kind == ManeuverKind.Ram ? "Ram" : null, danger.Seconds);
        }
    }

    /// <summary>Settles everything that touches after a step of movement.</summary>
    internal static void Settle(World w)
    {
        for (var i = 0; i < w.ships.Count; i++)
        {
            var ship = w.ships[i];
            if (!ship.Here) continue;
            foreach (var body in w.bodies) Land(w, ship, body);
            foreach (var rock in w.rocks.ToList()) if (!ship.Destroyed) Rocks.Meet(w, ship, rock);
            for (var j = i + 1; j < w.ships.Count && !ship.Destroyed; j++)
                if (w.ships[j].Here) Meet(w, ship, w.ships[j]);
        }
    }

    private static void Land(World w, Ship ship, Body body)
    {
        var apart = ship.Position - body.Position;
        var reach = Reach(ship, body, apart);
        if (apart.Length >= reach || ship.Destroyed) return;
        var outward = apart.Direction(Vec3.Up);
        ship.Position = body.Position + outward * reach;
        var speed = -ship.Velocity.Dot(outward);
        if (speed <= 0) return;
        ship.Velocity += outward * speed * (1 + Bounce);
        if (speed <= Gentle) return;
        var force = (speed - Gentle) / Ruinous;
        Hurt(w, ship, body.Id, -outward, 2 * force * force, speed);
    }

    private static void Meet(World w, Ship a, Ship b)
    {
        var apart = a.Position - b.Position;
        var reach = Reach(a, b, apart);
        if (apart.Length >= reach) return;
        var way = apart.Direction(Vec3.Up);
        double heavyA = a.Spec.Mass, heavyB = b.Spec.Mass, all = heavyA + heavyB;
        var overlap = reach - apart.Length;
        a.Position += way * (overlap * heavyB / all);
        b.Position -= way * (overlap * heavyA / all);
        var speed = (b.Velocity - a.Velocity).Dot(way);
        if (speed <= 0) return;

        var cost = Cost(a, b, speed);
        var push = way * (speed * (1 + Bounce) / all);
        a.Velocity += push * heavyB;
        b.Velocity -= push * heavyA;
        if (speed <= Gentle) return;
        var (rammedB, rammedA) = (Rams(a, b), Rams(b, a));
        if (rammedB) Own(a, b);
        if (rammedA) Own(b, a);
        Hurt(w, a, b.Id, -way, cost.Ours, speed);
        Hurt(w, b, a.Id, way, cost.Theirs, speed);

        static bool Rams(Ship ship, Ship other) => ship.Maneuver.Kind == ManeuverKind.Ram && ship.Maneuver.Target == other.Id;

        // Ramming is an attack; an accident is not.
        void Own(Ship ship, Ship struck)
        {
            (ship.Maneuver, ship.RamsUntil) = (new(ManeuverKind.FullStop), 0);
            if (struck.Faction == ship.Faction) return;
            Comms.React(w, struck, ship, Gesture.Attack);
            Pilot.Provoke(struck, ship);
        }
    }

    private static void Hurt(World w, Ship ship, string by, Vec3 toward, double share, double speed)
    {
        w.Report(EventKind.Collided, ship.Id, by, amount: speed);
        // The blow sets the ship tumbling.
        var arm = ship.Attitude.ToLocal(toward);
        ship.Turning += arm.Cross(Vec3.Ahead) * Math.Min(0.5, share * 0.6);
        Combat.Crash(w, ship, by, toward, share * ship.Spec.Hull);
    }

    // ---- The last resort ----

    /// <summary>Seconds a captain keeps trying to ram.</summary>
    internal const double Tries = 40;

    /// <summary>True if a captain with nothing left to lose would ram: the denser
    /// hull, a blow that should finish the enemy, and either a good chance to
    /// live through it or a captain who does not care.</summary>
    internal static bool WorthRamming(Ship ship, Ship enemy)
    {
        if (ship.Captain is not { } captain || ship.HasRammed || ship.Spec.Engines is null || ship.Effect(PowerSystem.Engines) < 0.5) return false;
        if (ship.Position.DistanceTo(enemy.Position) > 20000 || Density(ship) <= Density(enemy)) return false;
        var cost = Cost(ship, enemy, RammingSpeed(ship, enemy));
        if (cost.Theirs * enemy.Spec.Hull < enemy.Hull * 0.9) return false;
        return cost.Ours * ship.Spec.Hull < ship.Hull * 0.8 ? captain.Resolve >= 40 : captain is { Resolve: >= 80, Care: <= 30 };
    }
}
