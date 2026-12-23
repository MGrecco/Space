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

    public static void Think(World w, Ship ship)
    {
        if (ship.Order is not { } order || w.Time % Pause != 0) return;
        if (order.Kind == OrderKind.Hold) { Fly(new(ManeuverKind.FullStop)); return; }

        // Until the target is on sensors there is nothing to do but wait.
        if (w.Find(order.Target) is not { } target || !ship.Sees(order.Target))
        {
            Stop();
            Fly(new(ManeuverKind.FullStop));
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
            if (ship.Target != enemy.Id) Give(new SetTarget(ship.Id, enemy.Id));
            var reach = 0.0;
            foreach (var weapon in ship.weapons)
            {
                if (!weapon.Works) continue;
                reach = Math.Max(reach, weapon.Spec.Range);
                if (!ship.firing.Contains(weapon.Spec.Type)) Give(new OpenFire(ship.Id, weapon.Spec.Type));
            }
            if (reach == 0) { Fly(new(ManeuverKind.Evade, Target: enemy.Id)); return; } // nothing left to fight with

            // With the forward shield nearly gone, circle to show another side.
            var front = ship.shields[(int)Facing.Front];
            var full = ship.Spec.Shields.Strength.Front;
            var circling = ship.Maneuver.Kind == ManeuverKind.Orbit;
            var distance = order.Distance > 0 ? order.Distance : reach * 0.4;
            Fly(new(front < full * (circling ? 0.6 : 0.25) ? ManeuverKind.Orbit : ManeuverKind.Intercept, Target: enemy.Id, Distance: distance));
        }

        void Give(ICommand command) => Reducer.Apply(w, command);
        void Raise() { if (!ship.ShieldsRaised) Give(new SetShields(ship.Id, true)); }
        void Stop() => ship.firing.Clear();
        void Fly(Maneuver maneuver) => ship.Maneuver = maneuver;
    }
}
