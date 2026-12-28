// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace FirstLight.Core;

/// <summary>Something adrift: an asteroid, a fragment, a piece of one. It keeps going
/// until something changes its course.</summary>
public sealed class Rock : ISpaceObject
{
    internal Rock(string id, string name, Vec3 position, Vec3 velocity, double radius, double mass, double strength, Vec3? flaw, string findings, double? scanWithin = null)
    {
        (Id, Name, Position, Velocity, Radius, Findings, ScanWithin) = (id, name, position, velocity, radius, findings, scanWithin);
        Mass = mass > 0 ? mass : 4 * Math.PI / 3 * radius * radius * radius * Rocks.Density;
        Strength = Condition = strength > 0 ? strength : radius * radius * Rocks.Toughness;
        Flaw = flaw is { Length: > 0 } way ? way.Direction() : null;
    }

    public string Id { get; }
    public string Name { get; }
    public Vec3 Position { get; internal set; }
    public Vec3 Velocity { get; internal set; }
    public double Radius { get; }

    /// <summary>In tonnes, as for ships.</summary>
    public double Mass { get; }

    /// <summary>The damage it takes to break it up, and what is left of that.</summary>
    public double Strength { get; }
    public double Condition { get; internal set; }

    /// <summary>The side on which it is cracked, if any, as a direction from its middle.</summary>
    public Vec3? Flaw { get; }
    [JsonIgnore] public string Findings { get; }
    [JsonIgnore] public double? ScanWithin { get; }

    /// <summary>True while a tractor beam holds it.</summary>
    public bool Held { get; internal set; }

    /// <summary>True if something at a place faces the cracked side.</summary>
    public bool ShowsFlawTo(Vec3 from) => Flaw is { } flaw && (from - Position).Direction().Dot(flaw) > Rocks.FlawSide;
}

/// <summary>What will become of a rock if no one interferes: what it will strike and
/// when, or else what it will pass closest to, and by how much.</summary>
public sealed record Fate(ISpaceObject Meets, double Seconds, double Miss)
{
    [JsonIgnore] public bool Strikes => Miss <= 0;
}

/// <summary>How rocks move, meet things and break. Weight is what counts: a push that
/// throws a small one aside hardly moves a great one, so it has to come early.</summary>
public static class Rocks
{
    /// <summary>Tonnes in a cubic meter of rock.</summary>
    internal const double Density = 3;

    /// <summary>Strength for each square meter of its radius, unless a file says otherwise.</summary>
    internal const double Toughness = 0.075;

    /// <summary>How squarely a blow must land on the cracked side (the cosine of 35
    /// degrees), and how much more it does there.</summary>
    internal const double FlawSide = 0.82, FlawWorth = 3;

    /// <summary>A rock smaller than this breaks into dust.</summary>
    private const double Smallest = 120;

    /// <summary>How fast pieces drift apart, in meters a second.</summary>
    private const double Apart = 25;

    /// <summary>The pieces a rock breaks into: their share of its weight, and of its
    /// radius (the cube root of that). The rest is dust.</summary>
    private static readonly (double Mass, double Radius)[] Pieces = [(0.4, 0.737), (0.3, 0.669), (0.2, 0.585)];

    /// <summary>The energy of a collision that does one point of damage.</summary>
    private const double Crushing = 1e9;

    /// <summary>Shield strength it takes to throw off a rock for each meter a second it
    /// comes at, and the push that each point of strength gives.</summary>
    private const double ShieldCost = 12, ShieldPush = 2e7;

    /// <summary>What is left of the speed at which two rocks met.</summary>
    private const double Bounce = 0.1;

    internal static void Move(World w)
    {
        foreach (var rock in w.rocks) rock.Position += rock.Velocity * World.Step;
        // Anything here can take rocks away or add pieces, so go by a copy.
        foreach (var rock in w.rocks.ToList())
        {
            foreach (var body in w.bodies)
                if (w.rocks.Contains(rock) && rock.Position.DistanceTo(body.Position) < body.Radius + rock.Radius)
                {
                    w.Report(EventKind.Struck, rock.Id, body.Id, rock.Name, amount: rock.Mass * (rock.Velocity.Dot(rock.Velocity) / 2));
                    Remove(w, rock);
                }
            foreach (var other in w.rocks.ToList())
                if (string.CompareOrdinal(rock.Id, other.Id) < 0 && w.rocks.Contains(rock) && w.rocks.Contains(other)) Meet(w, rock, other);
        }
    }

    private static void Meet(World w, Rock a, Rock b)
    {
        var apart = a.Position - b.Position;
        var overlap = a.Radius + b.Radius - apart.Length;
        if (overlap <= 0) return;
        var way = apart.Direction(Vec3.Up);
        var all = a.Mass + b.Mass;
        a.Position += way * (overlap * b.Mass / all);
        b.Position -= way * (overlap * a.Mass / all);
        var speed = (b.Velocity - a.Velocity).Dot(way);
        if (speed <= 0) return;
        var push = way * (speed * (1 + Bounce) / all);
        a.Velocity += push * b.Mass;
        b.Velocity -= push * a.Mass;
        if (speed < 1) return;
        w.Report(EventKind.Collided, a.Id, b.Id, amount: speed);
        var damage = a.Mass * b.Mass / all * speed * speed / 2 / Crushing;
        var (fromA, fromB) = (a.Position, b.Position);
        Hit(w, a, b.Id, fromB, damage);
        Hit(w, b, a.Id, fromA, damage);
    }

    /// <summary>A ship and a rock touch. A raised shield throws the rock off, for a
    /// price in shield strength that grows with the speed; what the shield cannot
    /// stop, the hull has to. Below a gentle speed they only push on each other, so a
    /// ship can lean on a rock with its engines.</summary>
    internal static void Meet(World w, Ship ship, Rock rock)
    {
        var apart = ship.Position - rock.Position;
        var overlap = Collisions.Reach(ship, rock, apart) - apart.Length;
        if (overlap <= 0) return;
        var way = apart.Direction(Vec3.Up);
        var all = ship.Spec.Mass + rock.Mass;
        ship.Position += way * (overlap * rock.Mass / all);
        rock.Position -= way * (overlap * ship.Spec.Mass / all);
        var speed = (rock.Velocity - ship.Velocity).Dot(way);
        if (speed <= 0) return;
        var push = way * (speed * (1 + Bounce) / all);
        ship.Velocity += push * rock.Mass;
        rock.Velocity -= push * ship.Spec.Mass;
        if (speed <= Collisions.Gentle) return;
        // After a blow, keep pace beside it: to stop dead could mean being run over.
        if (ship.Maneuver.Kind == ManeuverKind.Ram && ship.Maneuver.Target == rock.Id) ship.Maneuver = new(ManeuverKind.Intercept, Target: rock.Id);

        var side = (int)Combat.FacingOf(ship.Attitude.ToLocal(-way).Direction(Vec3.Ahead));
        if (Combat.ShieldBetween(ship, rock.Position))
        {
            var spent = Math.Min(ship.shields[side], speed * ShieldCost);
            ship.shields[side] -= spent;
            rock.Velocity -= way * (spent * ShieldPush / rock.Mass);
            w.Report(EventKind.Deflected, rock.Id, ship.Id, ((Facing)side).ToString(), spent * ShieldPush / rock.Mass);
            speed -= spent / ShieldCost;
            if (ship.shields[side] <= 0)
            {
                ship.shieldsDown[side] = true;
                w.Report(EventKind.ShieldDown, ship.Id, rock.Id, ((Facing)side).ToString());
            }
        }
        if (speed <= Collisions.Gentle) return;
        w.Report(EventKind.Collided, ship.Id, rock.Id, amount: speed);
        Combat.Crash(w, ship, rock.Id, -way, Collisions.CostOfRock(ship, rock, speed) * ship.Spec.Hull, throughShields: true);
        Hit(w, rock, ship.Id, ship.Position, ship.Spec.Mass * speed * speed / 2 / Crushing);
    }

    /// <summary>The closing speed at which a ship can shoulder a rock aside and lose no
    /// more than most of the shield on that side. Without a shield, a gentle push.</summary>
    public static double ShoulderSpeed(Ship ship, Facing side = Facing.Front) =>
        ship.ShieldsRaised && ship.Effect(PowerSystem.Shields) > 0 && !ship.ShieldsDown[(int)side]
            ? Math.Max(Collisions.Gentle * 0.8, ship.Shields[(int)side] / ShieldCost * 0.9) : Collisions.Gentle * 0.8;

    /// <summary>How much a rock's speed would change if the ship shouldered it now.</summary>
    public static double ShoulderPush(Ship ship, Rock rock) => ShoulderSpeed(ship) is var speed && speed > Collisions.Gentle ? speed * ShieldCost * ShieldPush / rock.Mass : 0;

    /// <summary>Damage to a rock, from a place. It counts for more on the cracked side.</summary>
    internal static void Hit(World w, Rock rock, string by, Vec3 from, double damage)
    {
        if (damage <= 0 || !w.rocks.Contains(rock)) return;
        var flawed = rock.ShowsFlawTo(from);
        if (flawed) damage *= FlawWorth;
        rock.Condition -= damage;
        w.ReportHit(EventKind.HullHit, rock.Id, by, flawed ? "flaw" : null, damage);
        if (rock.Condition <= 0) Break(w, rock, by, (rock.Position - from).Direction(Vec3.Ahead));
    }

    /// <summary>The pieces go on as the whole did, but spread to the sides of the blow.</summary>
    private static void Break(World w, Rock rock, string by, Vec3 blow)
    {
        w.Report(EventKind.Broken, rock.Id, by, rock.Name);
        var watching = w.ships.Where(s => s.Sees(rock.Id)).Select(s => (Ship: s, s.contacts.Find(c => c.Id == rock.Id)!.Scanned, Aimed: s.Target == rock.Id, Flown: s.Maneuver.Target == rock.Id)).ToList();
        Remove(w, rock);
        if (rock.Radius < Smallest) return;
        var across = blow.Cross(Math.Abs(blow.Y) > 0.9 ? Vec3.Starboard : Vec3.Up).Direction(Vec3.Starboard);
        var up = blow.Cross(across);
        var one = across * Apart;
        var two = (up * 0.87 - across * 0.5) * Apart * 1.2;
        // The third balances the others, so that the whole does not change course.
        Vec3[] ways = [one, two, (one * Pieces[0].Mass + two * Pieces[1].Mass) * (-1 / Pieces[2].Mass)];
        for (var i = 0; i < Pieces.Length; i++)
            w.rocks.Add(new($"{rock.Id}-{i + 1}", $"{rock.Name} {(char)('A' + i)}", rock.Position + ways[i].Direction() * (rock.Radius * 0.9), rock.Velocity + ways[i],
                rock.Radius * Pieces[i].Radius, rock.Mass * Pieces[i].Mass, rock.Strength * Pieces[i].Radius * Pieces[i].Radius, null, rock.Findings, rock.ScanWithin));

        // Whoever was watching sees the pieces, and turns to the largest: to keep pace
        // with it, but not to fire on it without an order.
        foreach (var (ship, scanned, aimed, flown) in watching)
        {
            foreach (var piece in w.rocks.TakeLast(Pieces.Length))
            {
                ship.contacts.Add(new(piece.Id) { InRange = true, LastSeen = piece.Position, Scanned = scanned, Findings = scanned ? piece.Findings : "" });
                w.Report(EventKind.Detected, ship.Id, piece.Id);
            }
            if (aimed) (ship.Target, ship.TargetPart) = ($"{rock.Id}-1", null);
            if (flown) ship.Maneuver = new(ManeuverKind.Intercept, Target: $"{rock.Id}-1");
        }
    }

    private static void Remove(World w, Rock rock)
    {
        w.rocks.Remove(rock);
        foreach (var ship in w.ships) Sensors.Forget(ship, rock.Id);
    }

    /// <summary>Follows a rock's course to the first moon, wreck or rock it will strike,
    /// or the one it will pass closest to. Null if it is leaving everything behind.</summary>
    public static Fate? FateOf(World w, Rock rock)
    {
        Fate? strikes = null, passes = null;
        foreach (var other in w.bodies.Concat<ISpaceObject>(w.rocks))
        {
            if (other == rock) continue;
            var (apart, closing) = (rock.Position - other.Position, rock.Velocity - other.Velocity);
            var square = closing.Dot(closing);
            if (square < 0.01 || apart.Dot(closing) >= 0) continue;
            var nearest = -apart.Dot(closing) / square;
            var miss = (apart + closing * nearest).Length - rock.Radius - other.Radius;
            if (miss > 0)
            {
                if (other is Body && !(passes?.Miss <= miss)) passes = new(other, nearest, miss);
                continue;
            }
            var reach = rock.Radius + other.Radius;
            var aside = miss + reach;
            var seconds = Math.Max(0, nearest - Math.Sqrt((reach * reach - aside * aside) / square));
            if (!(strikes?.Seconds <= seconds)) strikes = new(other, seconds, miss);
        }
        return strikes ?? passes;
    }
}
