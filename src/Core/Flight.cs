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
    public static void Move(World w, Ship ship)
    {
        if (ship.Maneuver.Kind != ManeuverKind.Skirmish) ship.Extending = false;
        if (ship.Spec.Engines is not { } engines) return;
        var effect = ship.Effect(PowerSystem.Engines);
        var topSpeed = engines.MaxSpeed * effect;
        var (heading, speed) = Plan(w, ship, engines, topSpeed);

        Turn(ship, engines, effect, heading);
        var wanted = ship.Bow * Math.Min(speed, topSpeed);
        ship.Velocity += (wanted - ship.Velocity).AtMost(engines.Acceleration * effect * World.Step);
        ship.Position += ship.Velocity * World.Step;
        StayOutside(w, ship);
    }

    /// <summary>The heading and speed the current maneuver calls for.</summary>
    private static (Vec3 Heading, double Speed) Plan(World w, Ship ship, EngineSpec engines, double topSpeed)
    {
        var m = ship.Maneuver;
        switch (m.Kind)
        {
            case ManeuverKind.FullStop: return (ship.Bow, 0);
            case ManeuverKind.Course: return (m.Heading, m.Speed * topSpeed);
            case ManeuverKind.Helm: return (ship.Bow, m.Speed * topSpeed);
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
            case ManeuverKind.Skirmish:
            {
                // Fight in passes: run in with our guns bearing, break away past
                // the target before it is too close, and swing around again.
                // A pursuer that stays on our stern is turned on after a while.
                var since = w.Time - ship.PassStarted;
                if (ship.Extending) ship.Extending = away < distance * 0.75 && since < 10 * World.TicksPerSecond;
                else if (away < distance * 0.3 && since > 25 * World.TicksPerSecond) (ship.Extending, ship.PassStarted) = (true, w.Time);
                var across = Vec3.Up.Cross(direction).Direction(Vec3.Starboard);
                if (ship.Extending ? across.Dot(ship.Bow) < 0 : Exact.Sin(w.Seconds * 0.22) < 0) across = -across;
                if (ship.Extending) return ((across - direction * 0.35).Direction(ship.Bow), topSpeed);
                var off = Exact.Radians(Math.Clamp(110 - 75 * away / distance, 10, 45));
                return ((direction * Exact.Cos(off) + across * Exact.Sin(off)).Direction(direction), topSpeed * 0.7);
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

    private static double UsualDistance(ManeuverKind kind, Ship ship, ISpaceObject target) => kind switch
    {
        ManeuverKind.Follow => 1500, ManeuverKind.KeepDistance => 8000,
        ManeuverKind.Skirmish => 7000,
        ManeuverKind.Orbit => target is Ship ? 4000 : 3000 + target.Radius * 0.2, _ => 2000
    };

    /// <summary>The fastest speed from which the ship can still stop in a distance.</summary>
    private static double Approaching(double gap, EngineSpec engines) => Math.Sqrt(2 * engines.Acceleration * 0.6 * gap);

    private static void Turn(Ship ship, EngineSpec engines, double effect, Vec3 heading)
    {
        var most = Exact.Radians(engines.TurnRate) * Math.Min(effect, 1);
        var push = Exact.Radians(engines.TurnAcceleration) * Math.Min(effect, 1);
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

    /// <summary>Ships slide around moons, planets and each other rather than through them.</summary>
    private static void StayOutside(World w, Ship ship)
    {
        foreach (var body in w.bodies)
        {
            var out_ = ship.Position - body.Position;
            var least = body.Radius + ship.Radius;
            if (out_.Length >= least) continue;
            var normal = out_.Direction(Vec3.Up);
            ship.Position = body.Position + normal * least;
            var sinking = ship.Velocity.Dot(normal);
            if (sinking < 0) ship.Velocity -= normal * sinking;
        }
        foreach (var other in w.ships)
        {
            // Ships that touch push apart; neither is harmed.
            if (other == ship || other.Destroyed) continue;
            var apart = ship.Position - other.Position;
            var least = ship.Radius + other.Radius;
            if (apart.Length < least) ship.Position = other.Position + apart.Direction(Vec3.Up) * least;
        }
    }
}
