// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Detecting and scanning other ships and objects.</summary>
public static class Sensors
{
    /// <summary>How far the crew can see and aim by eye, in meters, however badly
    /// the sensors are damaged. It is enough to go on fighting.</summary>
    public const double SightRange = 25000;

    internal static void Look(World w, Ship ship)
    {
        var effect = ship.Effect(PowerSystem.Sensors);
        // In the original, a ship without sensors has no targets at all.
        var range = Math.Max(ship.Spec.Original is null ? SightRange : 0, ship.Spec.Sensors.Range * effect);
        foreach (var other in w.ships) Check(other, other.Here);
        foreach (var body in w.bodies) Check(body, true);
        foreach (var rock in w.rocks) Check(rock, true);
        if (ship.Scanning is not null) ContinueScan(w, ship, effect);

        void Check(ISpaceObject other, bool there)
        {
            if (other.Id == ship.Id) return;
            var contact = ship.contacts.Find(c => c.Id == other.Id);
            var inRange = there && Gap(ship, other) <= range;
            if (contact is null && other is Body { Charted: true }) ship.contacts.Add(contact = new Contact(other.Id) { LastSeen = other.Position });
            if (inRange && contact is not null) contact.LastSeen = other.Position;
            if (inRange == (contact?.InRange ?? false)) return;
            if (contact is null) ship.contacts.Add(contact = new Contact(other.Id) { LastSeen = other.Position });
            contact.InRange = inRange;
            w.Report(inRange ? EventKind.Detected : EventKind.LostContact, ship.Id, other.Id);
            if (inRange || ship.Target != other.Id) return;
            ship.Target = ship.TargetPart = null;
            ship.firing.Clear();
        }
    }

    /// <summary>Starts a scan, or returns why it cannot.</summary>
    internal static string? Start(World w, Ship ship, string target)
    {
        if (w.Find(target) is not { } other || !ship.Sees(target)) return "the target is not on sensors";
        if (Gap(ship, other) > ScanReach(ship, other)) return Needs(other) is { } within ? $"we must be within {within / 1000:0.#} km to scan it" : "too far away to scan";
        if (ship.Effect(PowerSystem.Sensors) <= 0) return "the sensors are out";
        if (ship.Scanning == target) return null;
        (ship.Scanning, ship.ScanProgress) = (target, 0);
        w.Report(EventKind.ScanStarted, ship.Id, target);
        return null;
    }

    private static void ContinueScan(World w, Ship ship, double effect)
    {
        var id = ship.Scanning!;
        if (w.Find(id) is not { } other || !ship.Sees(id) || Gap(ship, other) > ScanReach(ship, other))
        {
            ship.Scanning = null;
            w.Report(EventKind.ScanBroken, ship.Id, id);
            return;
        }
        ship.ScanProgress += World.Step * effect / ship.Spec.Sensors.ScanTime;
        if (ship.ScanProgress < 1) return;
        var contact = ship.contacts.Find(c => c.Id == id)!;
        contact.Scanned = true;
        contact.Findings = other switch { Body body => body.Findings, Rock rock => rock.Findings, _ => "" };
        (ship.Scanning, ship.ScanProgress) = (null, 0);
        w.Report(EventKind.ScanCompleted, ship.Id, id);
    }

    /// <summary>Some things give up nothing from afar.</summary>
    public static double ScanReach(Ship ship, ISpaceObject other) => Math.Min(ship.Spec.Sensors.ScanRange, Needs(other) ?? double.MaxValue);

    private static double? Needs(ISpaceObject other) => other switch { Body body => body.ScanWithin, Rock rock => rock.ScanWithin, _ => null };

    /// <summary>Drops something that no longer exists from everything a ship is doing.</summary>
    internal static void Forget(Ship ship, string id)
    {
        ship.contacts.RemoveAll(c => c.Id == id);
        if (ship.Scanning == id) ship.Scanning = null;
        if (ship.Target != id) return;
        ship.Target = ship.TargetPart = null;
        ship.firing.Clear();
    }

    /// <summary>The distance to an object's surface.</summary>
    public static double Gap(Ship ship, ISpaceObject other) => Math.Max(0, ship.Position.DistanceTo(other.Position) - other.Radius);
}
