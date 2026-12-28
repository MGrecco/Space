// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>Sets up small situations with the game's own two ships.</summary>
internal static class Setup
{
    public static readonly ShipSpec Meridian = Ship("meridian"), Oath = Ship("gilded-oath");

    /// <summary>Values for tests only, in the spirit of the browser demo.</summary>
    public static readonly Faction Throne = new("throne", "The Throne", new(20, 35, 60), new Dictionary<Gesture, Shift>
    {
        [Gesture.Courtesy] = new(0, 8, 5), [Gesture.Question] = new(0, 3, 0), [Gesture.Demand] = new(8, -6, -8),
        [Gesture.Warning] = new(20, -10, -10), [Gesture.ShieldsRaised] = new(20, -15, 0), [Gesture.Attack] = new(30, -40, -10),
    });

    public static readonly Faction Concord = new("concord", "The Concord", new(10, 40, 60), new Dictionary<Gesture, Shift>());

    /// <summary>The same ship with no one to repair it, for tests about damage.</summary>
    public static ShipSpec Unrepaired(this ShipSpec spec) => spec with { Repair = new(0, 0) };

    public static string PackageFile(string id) => Path.Combine(AppContext.BaseDirectory, "packages", id, "ship.json");
    private static ShipSpec Ship(string id) => ShipFile.Read(File.ReadAllText(PackageFile(id)), id);

    /// <summary>"us" at the origin facing ahead, and "them" somewhere, facing us.</summary>
    public static Session TwoShips(Vec3 them, Order? order = null, ShipSpec? us = null, ShipSpec? theirs = null)
    {
        var session = new Session();
        session.Do(new AddFaction(Concord), new AddFaction(Throne),
            new AddShip("us", us ?? Meridian, "concord", Vec3.Zero, Vec3.Ahead),
            new AddShip("them", theirs ?? Oath, "throne", them, -them, order), new Tick());
        return session;
    }

    public static Session Do(this Session session, params ICommand[] commands)
    {
        foreach (var command in commands) session.Send(command);
        return session;
    }

    public static Session Run(this Session session, double seconds)
    {
        for (var i = 0; i < seconds * World.TicksPerSecond; i++) session.Send(new Tick());
        return session;
    }

    /// <summary>Runs until something is true, and gives the seconds it took.</summary>
    public static double Until(this Session session, Func<bool> done, double limit)
    {
        var start = session.World.Time;
        while (!done())
        {
            if ((session.World.Time - start) * World.Step > limit) Assert.Fail($"did not happen within {limit} seconds");
            session.Send(new Tick());
        }
        return (session.World.Time - start) * World.Step;
    }

    /// <summary>Lets the others finish speaking, as a player who reads every line
    /// does, and then gives a reply.</summary>
    public static Session Reply(this Session s, string reply)
    {
        s.Until(() => s.World.Mission!.Replies.Any(r => r.Id == reply), 420);
        return s.Do(new Say(s.World.Player!, reply));
    }

    /// <summary>Waits until an order to the crew can be given, and gives it.</summary>
    public static Session Order(this Session s, string topic)
    {
        s.Until(() => !s.World.Mission!.Talking && s.World.Topics.Any(t => t.Id == topic), 400);
        return s.Do(new OrderCrew(s.World.Player!, topic));
    }

    /// <summary>Flies to something and scans it.</summary>
    public static Session Visit(this Session s, string target)
    {
        var us = s.World.Player!;
        s.Until(() => s.World.FindShip(us)!.Sees(target), 200);
        s.Do(new SetTarget(us, target), new SetManeuver(us, ManeuverKind.Intercept, target));
        var body = s.World.Find(target)!;
        s.Until(() => Sensors.Gap(s.World.FindShip(us)!, body) < Sensors.ScanReach(s.World.FindShip(us)!, body), 400);
        s.Do(new Scan(us, target));
        s.Until(() => s.World.FindShip(us)!.Contacts.Any(c => c.Id == target && c.Scanned), 60);
        return s;
    }

    public static Ship Us(this Session s) => s.World.FindShip("us")!;
    public static Ship Them(this Session s) => s.World.FindShip("them")!;
    public static double Apart(this Session s) => s.Us().Position.DistanceTo(s.Them().Position);
    public static Part Part(this Ship ship, string id) => ship.Parts.Single(p => p.Id == id);
    public static bool Happened(this Session s, EventKind kind, string ship, string? detail = null) =>
        s.World.Events.Any(e => e.Kind == kind && e.Ship == ship && (detail is null || e.Detail == detail));
}
