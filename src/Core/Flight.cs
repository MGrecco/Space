// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>
/// Turning and moving. The engines push the ship toward the velocity the helm
/// wants, so a turning ship drifts before it settles on its new heading.
/// </summary>
internal static class Flight
{
    /// <summary>The share of its speed a ship without engines loses a second.</summary>
    private const double LosingWay = 0.02;

    public static void Move(World w, Ship ship)
    {
        if (ship.Maneuver.Kind != ManeuverKind.Skirmish) ship.Extending = false;
        if (ship.Spec.Engines is not { } engines) return;
        if (Currents.Carry(w, ship)) return;
        var effect = ship.Effect(PowerSystem.Engines);
        var topSpeed = engines.MaxSpeed * effect;
        var (heading, speed) = Plan(w, ship, engines, topSpeed);

        // Steering by hand and ramming are the only ways to run into something.
        if (ship.Maneuver.Kind is not (ManeuverKind.Helm or ManeuverKind.Ram or ManeuverKind.FullStop) && (ship.Maneuver.Kind != ManeuverKind.Course || ship.Order is not null))
            heading = Collisions.Clear(w, ship, heading);
        Turn(w, ship, engines, effect, heading);
        var wanted = speed is { } pace ? ship.Bow * Math.Min(pace, topSpeed) : ship.Velocity;
        ship.Velocity += (wanted - ship.Velocity).AtMost(engines.Acceleration * effect * World.Step);
        // A ship whose engines are out slowly loses way, or it would drift off for good.
        if (effect <= 0) ship.Velocity *= 1 - LosingWay * World.Step;
        ship.Position += ship.Velocity * World.Step;
    }

    /// <summary>The heading and speed the current maneuver calls for. No speed means
    /// to coast.</summary>
    private static (Vec3 Heading, double? Speed) Plan(World w, Ship ship, EngineSpec engines, double topSpeed)
    {
        var m = ship.Maneuver;
        switch (m.Kind)
        {
            case ManeuverKind.FullStop: return (ship.Bow, 0);
            case ManeuverKind.Course: return (m.Heading, m.Speed * topSpeed);
            case ManeuverKind.Helm: return (ship.Bow, m.Speed * topSpeed);
            case ManeuverKind.Ride: return ((m.Place - ship.Position).Direction(ship.Bow), topSpeed * WhileCharging);
            case ManeuverKind.Route: return Along(w, ship, engines, topSpeed);
        }

        if (w.Find(m.Target) is not { } target || !ship.Sees(m.Target))
        {
            ship.Maneuver = new(ManeuverKind.FullStop);
            return (ship.Bow, 0);
        }
        var toward = target.Position - ship.Position;
        var away = toward.Length;
        var direction = toward.Direction(ship.Bow);
        var distance = m.Distance > 0 ? m.Distance : ship.Radius + target.Radius + UsualDistance(m.Kind, ship, target);

        switch (m.Kind)
        {
            case ManeuverKind.Intercept when target is Rock && target.Velocity.Length > Collisions.Gentle:
            {
                // Never stop in the way of a rock: come up beside it and keep pace, on
                // the side we are already on. Until our speeds match, stay further out:
                // turning around takes room.
                var course = target.Velocity.Direction();
                var beside = (toward * -1 + course * toward.Dot(course)).Direction(course.Cross(Vec3.Up).Direction(Vec3.Starboard));
                var place = target.Position + beside * (distance + (ship.Velocity - target.Velocity).Length * 5) - ship.Position;
                if (place.Length < distance * 0.1) return (course, target.Velocity.Length);
                var way = place.Direction() * Approaching(place.Length, engines) + target.Velocity;
                // The engines push only the way the bow points, so until it has come
                // around, go no faster than helps, and never into the rock. A blow can
                // leave us drifting backward ahead of it: then coast, not stop.
                var along = way.Dot(ship.Bow);
                var inward = ship.Bow.Dot(direction);
                if (inward > 0) along = Math.Min(along, (target.Velocity.Dot(direction) + Approaching(Math.Max(0, away - distance), engines)) / inward);
                return (way.Direction(course), along > 0 ? along : ship.Velocity.Dot(ship.Bow) < 0 ? null : 0);
            }
            case ManeuverKind.Intercept:
            {
                // Aim where the target will be, and slow down in time to match it.
                var lead = Math.Min(away / Math.Max(topSpeed, 1), 30);
                var aim = (target.Position + target.Velocity * lead - ship.Position).Direction(direction);
                var gap = away - distance;
                if (gap <= 0) return (direction, Math.Max(0, target.Velocity.Dot(ship.Bow)));
                return (aim, Approaching(gap, engines) + Math.Max(0, target.Velocity.Dot(direction)));
            }
            case ManeuverKind.Follow:
            {
                var course = target.Velocity.Direction(target is Ship leader ? leader.Bow : direction);
                var place = target.Position - course * distance - ship.Position;
                var pace = target.Velocity.Length;
                // Close to its place the ship simply matches course and speed.
                if (place.Length < distance * 0.1) return (course, pace);
                return ((place.Direction() * Approaching(place.Length, engines) + target.Velocity).Direction(course),
                    pace + Approaching(place.Length, engines));
            }
            case ManeuverKind.KeepDistance:
            {
                var gap = away - distance;
                if (Math.Abs(gap) < distance * 0.05) return (direction, 0);
                return (gap > 0 ? direction : -direction, Approaching(Math.Abs(gap), engines));
            }
            case ManeuverKind.Orbit:
            {
                // Fly at a right angle to the target, leaning in or out to hold the distance.
                var side = Vec3.Up.Cross(direction).Direction(Vec3.Starboard);
                if (side.Dot(ship.Bow) < 0) side = -side;
                var lean = Math.Clamp((away - distance) / distance * 2, -1, 1);
                // A tight orbit has to be flown slowly enough to keep turning.
                var speed = Math.Min(topSpeed * 0.75, Exact.Radians(engines.TurnRate) * 0.6 * distance);
                return ((side + direction * lean).Direction(side), speed);
            }
            case ManeuverKind.Ram when target is Rock:
            {
                // Close on it only as fast as the shield that meets it can stand. If
                // it comes at us faster than that already, turn the bow to it and wait.
                var meet = Rocks.ShoulderSpeed(ship, Combat.FacingOf(ship.Attitude.ToLocal(direction)));
                var room = Math.Max(0, away - target.Radius - ship.Radius * 2);
                var way = target.Velocity + direction * Math.Sqrt(meet * meet + 2 * engines.Acceleration * 0.3 * room);
                return way.Dot(direction) <= 0 ? (direction, 0) : (way.Direction(direction), Math.Max(0, way.Dot(ship.Bow)));
            }
            case ManeuverKind.Ram:
            {
                // Straight at where the target will be, as fast as she goes.
                var closing = Math.Max(1, (ship.Velocity - target.Velocity).Dot(direction));
                return ((toward + (target.Velocity - (ship.Velocity - ship.Bow * ship.Velocity.Dot(ship.Bow))) * Math.Min(away / closing, 15)).Direction(direction), topSpeed);
            }
            case ManeuverKind.Skirmish:
            {
                // Fight in passes: run in with our guns bearing, break away past
                // the target before it is too close, and swing around again.
                // A pursuer that stays on our stern is turned on after a while.
                var since = w.Time - ship.PassStarted;
                if (ship.Extending) ship.Extending = away < distance * 0.75 && since < 10 * World.TicksPerSecond;
                else if (away < distance * 0.3 && since > (BowIsWorn(ship) ? 25 : 70) * World.TicksPerSecond) (ship.Extending, ship.PassStarted) = (true, w.Time);
                var across = Vec3.Up.Cross(direction).Direction(Vec3.Starboard);
                if (ship.Extending ? across.Dot(ship.Bow) < 0 : Exact.Sin(w.Seconds * 0.22) < 0) across = -across;
                // On the way in, show the enemy the stronger flank.
                if (!ship.Extending && WeakerFlank(ship) is { } weak)
                {
                    var leansRight = ship.Attitude.ToLocal(across).X > 0; // which shows the left side
                    if (leansRight == (weak == Facing.Left)) across = -across;
                }
                // Close in, keep to the side we are already passing on, or two ships
                // that weave would run into each other.
                var closing = ship.Velocity - target.Velocity;
                if (closing.Dot(direction) > 0 && away < closing.Dot(direction) * 6 + ship.Radius + target.Radius && away < distance)
                {
                    var miss = closing * (toward.Dot(closing) / closing.Dot(closing)) - toward;
                    var beside = miss - direction * miss.Dot(direction);
                    if (beside.Length > 1) across = beside.Direction();
                    if (miss.Length < (ship.Radius + target.Radius) * 0.9) return ((direction + across * 1.2).Direction(direction), ship.Bow.Dot(direction) > 0.85 ? 0 : topSpeed * 0.7); // brake until the bow is clear
                }
                if (ship.Extending) return ((across - direction * 0.35).Direction(ship.Bow), topSpeed);
                // An enemy that is getting away is chased flat out.
                if (away > distance * 3.5) return ((target.Position + target.Velocity * Math.Min(away / Math.Max(topSpeed, 1), 30) - ship.Position).Direction(direction), topSpeed);
                // Up close, meet the enemy with the bow while its shield is the
                // strongest, and go slowly enough to keep the enemy ahead.
                var off = Exact.Radians(Math.Clamp(110 - 75 * away / distance, 10, BowIsStrongest(ship) ? 20 : 45));
                var pace = Math.Clamp(Exact.Radians(engines.TurnRate) * 0.6 * away, topSpeed * 0.25, topSpeed * 0.7);
                return ((direction * Exact.Cos(off) + across * Exact.Sin(off)).Direction(direction), pace);
            }
            default: // Evade: run, weaving from side to side
            {
                var across = Vec3.Up.Cross(direction).Direction(Vec3.Starboard);
                var weave = Exact.Sin(w.Seconds * 0.9);
                var climb = Exact.Sin(w.Seconds * 0.55);
                return ((-direction + across * (weave * 0.8) + Vec3.Up * (climb * 0.5)).Direction(-direction), topSpeed);
            }
        }
    }

    /// <summary>The share of full speed a ship keeps up while it charges.</summary>
    private const double WhileCharging = 0.5;

    /// <summary>How far trackpoints must be from the surface of a moon or wreck.</summary>
    internal static double Clearance(Ship ship) => 500 + ship.Radius;

    /// <summary>Flies from trackpoint to trackpoint, and stops at the last.</summary>
    private static (Vec3 Heading, double Speed) Along(World w, Ship ship, EngineSpec engines, double topSpeed)
    {
        var near = 200 + ship.Radius;
        while (ship.Route.Count > 0 && ship.Position.DistanceTo(ship.Route[0].At) < near)
        {
            ship.Route = [.. ship.Route.Skip(1)];
            w.Report(ship.Route.Count > 0 ? EventKind.TrackpointReached : EventKind.CourseDone, ship.Id, amount: ship.Route.Count);
        }
        if (ship.Route.Count == 0)
        {
            ship.Maneuver = new(ManeuverKind.FullStop);
            return (ship.Bow, 0);
        }
        if (ship.Route[0].Ride) return ((ship.Route[0].At - ship.Position).Direction(ship.Bow), topSpeed * WhileCharging);
        var toward = ship.Route[0].At - ship.Position;
        var away = toward.Length;
        var heading = Past(w, ship, ship.Route[0].At);
        var speed = topSpeed * ship.RouteSpeed;
        // Too fast, a ship circles a point it cannot turn tightly enough to reach.
        var ahead = ship.Bow.Dot(heading);
        var bend = ahead <= 0 ? 1 : Math.Sqrt(Math.Max(0, 1 - ahead * ahead));
        speed = Math.Min(speed, Exact.Radians(engines.TurnRate) * 0.6 * away / (2 * Math.Max(bend, 0.01)));
        if (ship.Route.Count == 1) speed = Math.Min(speed, Approaching(Math.Max(away - near * 0.6, 1), engines));
        // Low over a moon, sink no faster than can be checked before the surface,
        // wherever the bow points in the middle of a turn.
        foreach (var body in w.bodies)
        {
            var up = (ship.Position - body.Position).Direction(Vec3.Up);
            var above = Math.Max(ship.Position.DistanceTo(body.Position) - body.Radius - ship.Radius * 1.2, 1);
            var most = Math.Sqrt(2 * engines.Acceleration * 0.3 * above);
            var down = -Math.Min(ship.Bow.Dot(up), heading.Dot(up));
            if (down > 0.02) speed = Math.Min(speed, Math.Max(30, most / down));
            if (-ship.Velocity.Dot(up) < most * 1.3) continue;
            // Sinking too fast already: pull up, and push only once the bow is clear.
            var level = heading - up * heading.Dot(up);
            heading = (level.Direction(ship.Bow) * 0.5 + up).Direction(up);
            speed = ship.Bow.Dot(up) > 0 ? topSpeed : 0;
        }
        return (heading, speed);
    }

    /// <summary>The way to a point, or along the edge of the first moon or wreck
    /// that lies across it.</summary>
    private static Vec3 Past(World w, Ship ship, Vec3 point)
    {
        var toward = point - ship.Position;
        var way = toward.Direction(ship.Bow);
        var first = double.MaxValue;
        var result = way;
        foreach (var body in w.bodies)
        {
            var to = body.Position - ship.Position;
            var along = to.Dot(way);
            if (along <= 0 || along - body.Radius > toward.Length || along >= first) continue;
            // Wide of it, but no wider than the point itself is, or it could not be reached.
            var wide = Math.Min(body.Radius * 1.05 + 1500 + ship.Radius, Math.Max(point.DistanceTo(body.Position) * 0.98, body.Radius + ship.Radius * 1.5));
            var across = way * along - to; // from its middle to the nearest place on our way
            if (across.Length >= wide) continue;
            if (toward.Length < along && point.DistanceTo(body.Position) >= wide) continue; // we stop short of it
            var side = across.Direction(to.Cross(Vec3.Up).Direction(Vec3.Starboard));
            var distance = to.Length;
            // Along the edge as seen from here; if already inside it, outward as well.
            var outward = side - to.Direction() * side.Dot(to.Direction());
            var edge = outward.Direction(side);
            var sine = Math.Min(1, wide / distance);
            var aim = to.Direction() * Math.Sqrt(1 - sine * sine) + edge * sine;
            if (distance < wide) aim -= to.Direction() * ((wide - distance) / wide * 4);
            (first, result) = (along, aim.Direction(edge));
        }
        return result;
    }

    /// <summary>With a strong bow shield, facing the enemy is the safest place to be.</summary>
    private static bool BowIsWorn(Ship ship) =>
        !ship.ShieldsRaised || ship.shields[(int)Facing.Front] < ship.Spec.Shields.Strength.Front * 0.4;

    private static bool BowIsStrongest(Ship ship) => ship.ShieldsRaised
        && ship.shields[(int)Facing.Front] >= Math.Max(ship.shields[(int)Facing.Left], ship.shields[(int)Facing.Right]);

    /// <summary>The side with clearly less shield left, if the shields are up.</summary>
    private static Facing? WeakerFlank(Ship ship)
    {
        if (!ship.ShieldsRaised) return null;
        double left = ship.shields[(int)Facing.Left], right = ship.shields[(int)Facing.Right];
        if (Math.Abs(left - right) < 0.15 * Math.Max(ship.Spec.Shields.Strength.Left, ship.Spec.Shields.Strength.Right)) return null;
        return left < right ? Facing.Left : Facing.Right;
    }

    private static double UsualDistance(ManeuverKind kind, Ship ship, ISpaceObject target) => kind switch
    {
        ManeuverKind.Follow => 1500, ManeuverKind.KeepDistance => 8000,
        ManeuverKind.Skirmish => 7000,
        ManeuverKind.Orbit => target is not Body ? 4000 : 3000 + target.Radius * 0.2, _ => 2000
    };

    /// <summary>The fastest speed from which the ship can still stop in a distance.</summary>
    private static double Approaching(double gap, EngineSpec engines) => Math.Sqrt(2 * engines.Acceleration * 0.6 * gap);

    private static void Turn(World w, Ship ship, EngineSpec engines, double effect, Vec3 heading)
    {
        var agility = Math.Min(effect, 1);
        if (ship.Held) agility *= 0.4; // hard to turn in a tractor beam
        if (Crews.Doing(w, ship, Drill.HardTurn)) agility *= 2;
        var most = Exact.Radians(engines.TurnRate) * agility;
        var push = Exact.Radians(engines.TurnAcceleration) * agility;
        Vec3 wanted;
        if (ship.Maneuver.Kind == ManeuverKind.Helm) wanted = ship.Maneuver.Turn * most;
        else if (ship.Maneuver.Kind == ManeuverKind.FullStop) wanted = Vec3.Zero;
        else
        {
            // Turn the bow toward the heading and level the ship as it goes.
            var bow = ship.Attitude.ToLocal(heading);
            var angle = Exact.Atan2(Math.Sqrt(bow.X * bow.X + bow.Y * bow.Y), -bow.Z);
            var axis = Vec3.Ahead.Cross(bow).Direction(Vec3.Up);
            var up = ship.Attitude.ToLocal(Vec3.Up);
            var tilt = Math.Abs(ship.Bow.Y) > 0.95 ? 0 : Exact.Atan2(-up.X, up.Y);
            wanted = axis * Rate(angle) + new Vec3(0, 0, tilt < 0 ? -Rate(-tilt) : Rate(tilt)) * 0.5;
        }
        ship.Turning += (wanted.AtMost(most) - ship.Turning).AtMost(push * World.Step);
        ship.Attitude = ship.Attitude.Turned(ship.Turning, World.Step);

        // Fast while there is far to turn, slowing in time to stop on the heading.
        double Rate(double angle) => Math.Min(Math.Min(most, Math.Sqrt(2 * push * 0.7 * angle)), angle / (World.Step * 4));
    }
}
