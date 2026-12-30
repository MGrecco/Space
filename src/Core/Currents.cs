// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>A ship being carried by a current. Done goes from 0 to 1.</summary>
public sealed record Crossing(Vec3 From, Vec3 To, double Seconds, double Done = 0);

/// <summary>
/// Riding the currents of the Aether: how ships cross distances that would take far
/// too long to fly. A ship turns to face the place, charges its drive from the
/// battery, and is carried there in seconds. Until the charge is complete, a hit on
/// its engines ends the attempt. On the way it is nowhere: it cannot be seen or
/// touched. The better the crew, the nearer it arrives to where it meant to.
/// </summary>
public static class Currents
{
    /// <summary>Seconds a steady crew takes to charge, with the bow on the mark.</summary>
    private const double ChargeTime = 10;

    /// <summary>The shortest and longest crossings, in meters.</summary>
    public const double Shortest = 15000, Longest = 2000000;

    /// <summary>Bodies this large disturb the currents around them.</summary>
    private const double Large = 1000;

    /// <summary>After a broken attempt, a captain waits this long to try again.</summary>
    internal const double Patience = 15;

    /// <summary>What a crossing of some length takes: a share of a full battery, the
    /// seconds to charge and to cross, and how far off the ship may arrive.</summary>
    public static (double Battery, double Charging, double Crossing, double Miss) Estimate(Ship ship, double distance)
    {
        var green = 1 - ship.Experience / 100;
        var pace = Pace(ship);
        return (Math.Min(0.9, 0.3 + 0.6 * distance / Longest), pace > 0 ? ChargeTime / pace : double.PositiveInfinity,
            3 + distance / 400000, (150 + 6000 * green * Math.Sqrt(green)) * Math.Clamp(distance / 100000, 0.3, 1));
    }

    private static double Pace(Ship ship) => Math.Min(1, ship.Effect(PowerSystem.Engines)) * Crews.Skill(ship);

    /// <summary>How far from the middle of a body the currents are calm enough.</summary>
    public static double Calm(Body body) => body.Radius >= Large ? body.Radius * 1.25 + 5000 : body.Radius + 2000;

    /// <summary>Why a ship cannot ride a current to a place, or null if it can.</summary>
    public static string? WhyNot(World w, Ship ship, Vec3 to) => WhyNot(w, ship, ship.Position, to, ship.Charge);

    /// <summary>The same, for a leg of a course that starts somewhere else. The state
    /// of the ship by then is not known, so only the way itself is judged.</summary>
    public static string? WhyNotFrom(World w, Vec3 from, Vec3 to) => WhyNot(w, null, from, to, 0);

    private static string? WhyNot(World w, Ship? ship, Vec3 from, Vec3 to, double charge)
    {
        if (w.off.Contains(Addition.Currents)) return "riding currents is switched off";
        if (!to.IsFinite) return "there is no such place";
        var distance = from.DistanceTo(to);
        if (distance < Shortest) return "that is too near to ride a current";
        if (distance > Longest) return "that is too far for one crossing";
        foreach (var body in w.bodies)
        {
            if (body.Radius >= Large && from.DistanceTo(body.Position) < Calm(body)) return $"we are too close to {body.Name} to ride a current";
            if (to.DistanceTo(body.Position) < Calm(body)) return $"that is too close to {body.Name} to come out of a current";
            if (body.Radius < Large) continue;
            var way = (to - from).Direction();
            var along = Math.Clamp((body.Position - from).Dot(way), 0, distance);
            if ((from + way * along).DistanceTo(body.Position) < body.Radius * 1.05) return $"{body.Name} is in the way";
        }
        if (ship is null) return null;
        if (ship.Spec.Engines is null || ship.Effect(PowerSystem.Engines) <= 0) return "the engines are out";
        if (ship.Held) return "a tractor beam is holding us";
        if (ship.weapons.Exists(t => t.Spec.Type == WeaponType.Tractor && t.FiringAt is not null)) return "we cannot take a ship in tow with us";
        return ship.Battery < Estimate(ship, distance).Battery * ship.Spec.Power.Battery * (1 - charge) * 0.98 ? "there is not enough in the battery" : null;
    }

    /// <summary>The place the ship is trying to ride to now, if any.</summary>
    public static Vec3? Wanted(Ship ship) => ship.Maneuver.Kind switch
    {
        ManeuverKind.Ride => ship.Maneuver.Place,
        ManeuverKind.Route when ship.Route.Count > 0 && ship.Route[0].Ride => ship.Route[0].At,
        _ => null
    };

    /// <summary>One step of charging or crossing. True while the current carries the
    /// ship, so that it does not fly as well.</summary>
    internal static bool Carry(World w, Ship ship)
    {
        if (ship.Crossing is { } crossing)
        {
            crossing = crossing with { Done = Math.Min(1, crossing.Done + World.Step / crossing.Seconds) };
            (ship.Crossing, ship.Position, ship.Turning) = (crossing, crossing.From + (crossing.To - crossing.From) * crossing.Done, Vec3.Zero);
            if (crossing.Done >= 1) Arrive(w, ship);
            return true;
        }
        var health = ship.subsystems.Where(p => p.Spec.Kind == SubsystemKind.Engines).Sum(p => p.Condition);
        var hit = health < ship.EnginesWere - 1e-6;
        ship.EnginesWere = health;
        if (Wanted(ship) is not { } to)
        {
            (ship.Charge, ship.ChargingFor) = (0, null);
            return false;
        }
        var starting = ship.ChargingFor != to;
        if (starting) (ship.Charge, ship.ChargingFor) = (0, to);
        if ((hit && !starting ? "the engines were hit" : WhyNot(w, ship, to)) is { } reason)
        {
            Break(w, ship, to, reason);
            return false;
        }
        var distance = ship.Position.DistanceTo(to);
        var estimate = Estimate(ship, distance);
        if (starting) w.Report(EventKind.Charging, ship.Id, amount: estimate.Charging);
        if (ship.Bow.Dot((to - ship.Position).Direction()) < 0.995) return false;
        var step = Math.Min(1 - ship.Charge, World.Step * Pace(ship) / ChargeTime);
        ship.Charge += step;
        ship.Battery = Math.Max(0, ship.Battery - estimate.Battery * ship.Spec.Power.Battery * step);
        if (ship.Charge < 1 - 1e-9) return false;

        ship.Charge = 0;
        ship.ChargingFor = null;
        ship.Crossing = new(ship.Position, Clear(w, to + Off(w, ship) * estimate.Miss), estimate.Crossing);
        ship.firing.Clear();
        foreach (var weapon in ship.weapons) weapon.FiringAt = null;
        w.Report(EventKind.Departed, ship.Id, amount: distance);
        return true;
    }

    /// <summary>The attempt is over. The ship flies there instead, which in a fight is
    /// better than standing still.</summary>
    private static void Break(World w, Ship ship, Vec3 to, string reason)
    {
        (ship.Charge, ship.ChargingFor, ship.NextRide) = (0, null, w.Time + (int)(Patience * World.TicksPerSecond));
        if (ship.Maneuver.Kind == ManeuverKind.Route) ship.Route = [ship.Route[0] with { Ride = false }, .. ship.Route.Skip(1)];
        else ship.Maneuver = new(ManeuverKind.Course, (to - ship.Position).Direction(ship.Bow), 1);
        w.Report(EventKind.RideBroken, ship.Id, detail: reason);
    }

    private static void Arrive(World w, Ship ship)
    {
        var (from, meant) = (ship.Crossing!.From, Wanted(ship) ?? ship.Crossing.To);
        ship.Crossing = null;
        foreach (var other in w.ships)
            if (other != ship && other.Here && ship.Position.DistanceTo(other.Position) is var apart && apart < 1500 + ship.Radius + other.Radius)
                ship.Position = other.Position + (ship.Position - other.Position).Direction((from - ship.Position).Direction(Vec3.Up)) * (1500 + ship.Radius + other.Radius);
        ship.Velocity = ship.Bow * (ship.Spec.Engines!.MaxSpeed * 0.25);
        if (ship.Maneuver.Kind == ManeuverKind.Ride) ship.Maneuver = new(ManeuverKind.FullStop);
        // Whatever is left of that leg is flown.
        else if (Wanted(ship) is not null) ship.Route = [ship.Route[0] with { Ride = false }, .. ship.Route.Skip(1)];
        Crews.Learn(ship, 0.3);
        w.Report(EventKind.Arrived, ship.Id, amount: ship.Position.DistanceTo(meant));
    }

    /// <summary>Never comes out inside anything.</summary>
    private static Vec3 Clear(World w, Vec3 to)
    {
        foreach (var body in w.bodies)
            if (to.DistanceTo(body.Position) < Calm(body)) to = body.Position + (to - body.Position).Direction(Vec3.Up) * Calm(body);
        return to;
    }

    /// <summary>Which way, and what share of the most, the arrival is off. It looks
    /// like chance, but the same moment always gives the same answer, so that a replay
    /// matches.</summary>
    private static Vec3 Off(World w, Ship ship)
    {
        var mixed = (ulong)w.Time + 1;
        foreach (var letter in ship.Id) mixed = mixed * 31 + letter;
        double turn = Next() * 2 * Exact.Pi, up = Next() * 2 - 1, far = 0.4 + 0.6 * Next();
        var flat = Math.Sqrt(1 - up * up);
        return new Vec3(flat * Exact.Cos(turn), up, flat * Exact.Sin(turn)) * far;

        double Next()
        {
            mixed += 0x9E3779B97F4A7C15;
            var z = mixed;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return ((z ^ (z >> 31)) >> 11) * (1.0 / (1UL << 53));
        }
    }
}
