// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Flies ships that have an order. It gives the ship the same commands a
/// player could, and has no advantages.</summary>
internal static class Pilot
{
    /// <summary>It looks around twice a second, as a crew would.</summary>
    private const int Pause = World.TicksPerSecond / 2;

    /// <summary>A ship flying itself on a peaceful order fights back when attacked.</summary>
    public static void Provoke(Ship ship, Ship attacker)
    {
        if (ship.Order is { Kind: not (OrderKind.Attack or OrderKind.Flee) } && !ship.Surrendered)
            (ship.Order, ship.OrderDone) = (new Order(OrderKind.Attack, attacker.Id), false);
    }

    /// <summary>Beyond this a captain rides a current to the target rather than fly.</summary>
    private const double WorthRiding = 60000;

    /// <summary>How far a fleeing ship rides: well out of anyone's sight.</summary>
    private const double Flight = 400000;

    public static void Think(World w, Ship ship)
    {
        if (ship.Order is not { } order || w.Time % Pause != 0) return;
        if (w.Time < ship.TurmoilUntil) { Stop(); Fly(new(ManeuverKind.FullStop)); return; }
        if (order.Kind == OrderKind.Hold) { Fly(new(ManeuverKind.FullStop)); return; }

        // Until the target is on sensors there is nothing to do but wait.
        if (w.Find(order.Target) is not { } target || !ship.Sees(order.Target))
        {
            Stop();
            if (ship.Retreating) Escape();
            var lost = ship.contacts.Find(c => c.Id == order.Target);
            // A hunter goes to look where the enemy was last seen.
            if (order.Kind == OrderKind.Attack && lost is not null && w.Find(order.Target) is not null && ship.Position.DistanceTo(lost.LastSeen) > 3000)
            {
                if (RideNear(lost.LastSeen, 15000)) return;
                Fly(new(ManeuverKind.Course, (lost.LastSeen - ship.Position).Direction(), 1));
            }
            else Fly(new(ManeuverKind.FullStop));
            return;
        }
        switch (order.Kind)
        {
            case OrderKind.Approach when RideNear(target.Position, Math.Max(order.Distance, 12000 + target.Radius)): break;
            case OrderKind.Approach: Fly(new(ManeuverKind.Intercept, Target: target.Id, Distance: order.Distance)); break;
            case OrderKind.Orbit: Fly(new(ManeuverKind.Orbit, Target: target.Id, Distance: order.Distance)); break;
            case OrderKind.Flee:
                Raise();
                if (!RideAway(target)) Fly(new(ManeuverKind.Evade, Target: target.Id));
                break;
            case OrderKind.Leave: Fly(new(ManeuverKind.Course, (ship.Position - target.Position).Direction(Vec3.Ahead), 0.7)); break;
            case OrderKind.Hail:
                if (ship.OrderDone) break;
                ship.OrderDone = true;
                Give(new Hail(ship.Id, target.Id, order.Tone));
                break;
            case OrderKind.Attack when target is Ship enemy: Attack(enemy); break;
        }

        void Attack(Ship enemy)
        {
            Raise();
            if (enemy.Faction == ship.Faction) { Stop(); ship.Order = new Order(OrderKind.Hold); return; } // it was taken
            if (enemy.Surrendered) // no one fires on a ship that has given up
            {
                Stop();
                Fly(new(ManeuverKind.KeepDistance, Target: enemy.Id));
                return;
            }
            if (w.Time < ship.RamsUntil && ship.Effect(PowerSystem.Engines) > 0)
            {
                Fly(new(ManeuverKind.Ram, Target: enemy.Id));
                return;
            }
            if (!ship.CanFight)
            {
                if (Collisions.WorthRamming(ship, enemy)) { Ram(enemy); return; }
                // Run if there is a chance: behind shields, or from an enemy
                // that cannot fight either. Otherwise give up.
                if (ship.CanShield || !enemy.CanFight) Retreat(enemy);
                else Give(new Surrender(ship.Id));
                return;
            }
            var captain = ship.Captain;
            if (w.Time % Command.Interval == 0 && Command.HasHadEnough(w, ship, enemy))
            {
                if (ship.Captain == captain && Collisions.WorthRamming(ship, enemy)) { Ram(enemy); return; }
                Reducer.GiveUp(w, ship);
                return;
            }
            ship.Retreating = false;
            if (RideNear(enemy.Position, 20000)) return;
            if (ship.Target != enemy.Id) Give(new SetTarget(ship.Id, enemy.Id));
            double guns = 0, tubes = 0;
            foreach (var weapon in ship.weapons)
            {
                if (!weapon.Works || weapon.Spec.Type == WeaponType.Tractor) continue;
                if (weapon.Spec.Type == WeaponType.Torpedo) tubes = Math.Max(tubes, weapon.Spec.Range);
                else guns = Math.Max(guns, weapon.Spec.Range);
                if (!ship.firing.Contains(weapon.Spec.Type)) Give(new OpenFire(ship.Id, weapon.Spec.Type));
            }
            if (Crews.WorthBoarding(ship, enemy) && Crews.WhyNotBoard(w, ship) is null) Give(new Board(ship.Id));
            Practice(enemy);
            // Close enough for the guns; torpedoes reach much further.
            var reach = guns > 0 ? guns : tubes;

            var distance = order.Distance > 0 ? order.Distance : reach * 0.4;
            Fly(new(ManeuverKind.Skirmish, Target: enemy.Id, Distance: distance));
        }

        // What the crew has practiced, when it is of use.
        void Practice(Ship enemy)
        {
            var way = ship.Attitude.ToLocal(enemy.Position - ship.Position).Direction(Vec3.Ahead);
            var side = Combat.FacingOf(way);
            if (ship.shields[(int)side] < ship.Spec.Shields.Strength[side] * 0.2 && ship.CanShield) Try(Drill.ReinforceShield);
            if (-way.Z < 0.2 && ship.shieldsDown[(int)side]) Try(Drill.HardTurn);
            if (ship.weapons.Exists(g => g.FiringAt is not null) && enemy.ShieldsDown.Contains(true)) Try(Drill.Overload);

            void Try(Drill drill)
            {
                if (ship.Experience >= Crews.Of(drill).Needs && Crews.RestLeft(w, ship, drill) <= 0) Give(new DoDrill(ship.Id, drill));
            }
        }

        // The last resort. The guns keep firing on the way in.
        void Ram(Ship enemy)
        {
            (ship.HasRammed, ship.RamsUntil) = (true, w.Time + (int)(Collisions.Tries * World.TicksPerSecond));
            Fly(new(ManeuverKind.Ram, Target: enemy.Id));
            w.Report(EventKind.Ramming, ship.Id, enemy.Id);
        }

        void Retreat(Ship enemy)
        {
            Stop();
            if (!RideAway(enemy)) Fly(new(ManeuverKind.Evade, Target: enemy.Id));
            if (ship.Retreating) return;
            ship.Retreating = true;
            w.Report(EventKind.BrokeOff, ship.Id, enemy.Id);
        }

        void Escape()
        {
            w.Report(EventKind.Escaped, ship.Id, order.Target);
            (ship.Retreating, ship.Order) = (false, new Order(OrderKind.Hold));
        }

        // True while the ship is on its way to a current, so that nothing else is ordered.
        bool RideNear(Vec3 place, double shortOf)
        {
            var toward = place - ship.Position;
            return toward.Length > WorthRiding && Ride(place - toward.Direction() * shortOf);
        }

        // Straight away from the enemy, or to one side if something is in the way.
        bool RideAway(ISpaceObject from)
        {
            if (ship.Maneuver.Kind == ManeuverKind.Ride) return true;
            var away = (ship.Position - from.Position).Direction(ship.Bow);
            var side = Vec3.Up.Cross(away).Direction(Vec3.Starboard);
            foreach (var way in new[] { away, away + side, away - side, away + Vec3.Up }) if (Ride(ship.Position + way.Direction(away) * Flight)) return true;
            return false;
        }

        bool Ride(Vec3 place)
        {
            if (ship.Maneuver.Kind == ManeuverKind.Ride) return true;
            if (w.Time < ship.NextRide || Currents.WhyNot(w, ship, place) is not null) return false;
            Give(new RideCurrent(ship.Id, place));
            return true;
        }

        void Give(ICommand command) => Reducer.Apply(w, command);
        void Raise() { if (!ship.ShieldsRaised) Give(new SetShields(ship.Id, true)); }
        void Stop() => ship.firing.Clear();
        void Fly(Maneuver maneuver) => ship.Maneuver = maneuver;
    }
}
