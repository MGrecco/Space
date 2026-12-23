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

    public static void Think(World w, Ship ship)
    {
        if (ship.Order is not { } order || w.Time % Pause != 0) return;
        if (order.Kind == OrderKind.Hold) { Fly(new(ManeuverKind.FullStop)); return; }

        // Until the target is on sensors there is nothing to do but wait.
        if (w.Find(order.Target) is not { } target || !ship.Sees(order.Target))
        {
            Stop();
            if (ship.Retreating) Escape();
            var lost = ship.contacts.Find(c => c.Id == order.Target);
            // A hunter goes to look where the enemy was last seen.
            if (order.Kind == OrderKind.Attack && lost is not null && w.Find(order.Target) is not null && ship.Position.DistanceTo(lost.LastSeen) > 3000)
                Fly(new(ManeuverKind.Course, (lost.LastSeen - ship.Position).Direction(), 0.8));
            else Fly(new(ManeuverKind.FullStop));
            return;
        }
        switch (order.Kind)
        {
            case OrderKind.Approach: Fly(new(ManeuverKind.Intercept, Target: target.Id, Distance: order.Distance)); break;
            case OrderKind.Orbit: Fly(new(ManeuverKind.Orbit, Target: target.Id, Distance: order.Distance)); break;
            case OrderKind.Flee:
                Raise();
                Fly(new(ManeuverKind.Evade, Target: target.Id));
                break;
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
            if (enemy.Surrendered) // no one fires on a ship that has given up
            {
                Stop();
                Fly(new(ManeuverKind.KeepDistance, Target: enemy.Id));
                return;
            }
            if (!ship.CanFight)
            {
                // Run if there is a chance: behind shields, or from an enemy
                // that cannot fight either. Otherwise give up.
                if (ship.CanShield || !enemy.CanFight) Retreat(enemy);
                else Give(new Surrender(ship.Id));
                return;
            }
            ship.Retreating = false;
            if (ship.Target != enemy.Id) Give(new SetTarget(ship.Id, enemy.Id));
            double guns = 0, tubes = 0;
            foreach (var weapon in ship.weapons)
            {
                if (!weapon.Works) continue;
                if (weapon.Spec.Type == WeaponType.Torpedo) tubes = Math.Max(tubes, weapon.Spec.Range);
                else guns = Math.Max(guns, weapon.Spec.Range);
                if (!ship.firing.Contains(weapon.Spec.Type)) Give(new OpenFire(ship.Id, weapon.Spec.Type));
            }
            // Close enough for the guns; torpedoes reach much further.
            var reach = guns > 0 ? guns : tubes;

            var distance = order.Distance > 0 ? order.Distance : reach * 0.4;
            Fly(new(ManeuverKind.Skirmish, Target: enemy.Id, Distance: distance));
        }

        void Retreat(Ship enemy)
        {
            Stop();
            Fly(new(ManeuverKind.Evade, Target: enemy.Id));
            if (ship.Retreating) return;
            ship.Retreating = true;
            w.Report(EventKind.BrokeOff, ship.Id, enemy.Id);
        }

        void Escape()
        {
            w.Report(EventKind.Escaped, ship.Id, order.Target);
            (ship.Retreating, ship.Order) = (false, new Order(OrderKind.Hold));
        }

        void Give(ICommand command) => Reducer.Apply(w, command);
        void Raise() { if (!ship.ShieldsRaised) Give(new SetShields(ship.Id, true)); }
        void Stop() => ship.firing.Clear();
        void Fly(Maneuver maneuver) => ship.Maneuver = maneuver;
    }
}
