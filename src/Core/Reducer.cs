// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>
/// The only place that changes the world: it applies one command at a time.
/// A command that makes no sense now changes nothing but reports why.
/// </summary>
internal static class Reducer
{
    public static void Apply(World w, ICommand command)
    {
        switch (command)
        {
            case Tick _: Advance(w); break;
            case AddFaction c: w.factions[c.Faction.Id] = c.Faction; break;
            case AddShip c: Add(w, c); break;
            case AddBody c: Add(w, c); break;
            case AddRock c:
                if (IdProblem(w, c.Id) is { } used) w.Report(EventKind.Refused, c.Id, detail: used);
                else if (!(c.Radius > 0) || !c.Position.IsFinite || !c.Velocity.IsFinite) w.Report(EventKind.Refused, c.Id, detail: "a rock needs a radius and a place");
                else w.rocks.Add(new(c.Id, c.Name, c.Position, c.Velocity, c.Radius, c.Mass, c.Strength, c.Flaw, c.Findings));
                break;
            case AddTopic c:
                w.topics.RemoveAll(t => t.Id == c.Topic.Id);
                w.topics.Add(c.Topic);
                break;
            case StartMission c:
                if (Missions.Start(w, c) is { } wrong) w.Report(EventKind.Refused, c.Mission.Id, detail: wrong);
                break;
            case RemoveTopic c: w.topics.RemoveAll(t => t.Id == c.Id); break;
            case IShipCommand c:
                if (w.FindShip(c.Ship) is not { Destroyed: false } ship) w.Report(EventKind.Refused, c.Ship, detail: "no such ship");
                else if (Missions.Stops(w, ship, c)) break;
                else if ((ship.Surrendered ? "the ship has surrendered" : Obey(w, ship, c)) is { } reason) w.Report(EventKind.Refused, ship.Id, detail: reason);
                break;
            default: throw new ArgumentException($"Unknown command {command.GetType().Name}");
        }
    }

    /// <summary>One step of time. The order matters and never changes.</summary>
    private static void Advance(World w)
    {
        w.Time++;
        foreach (var ship in w.ships) if (ship.Here) Pilot.Think(w, ship);
        foreach (var ship in w.ships) if (!ship.Destroyed) Systems.Run(w, ship);
        foreach (var ship in w.ships) if (!ship.Destroyed) Flight.Move(w, ship);
        Rocks.Move(w);
        Collisions.Settle(w);
        Collisions.Warn(w);
        foreach (var ship in w.ships) if (ship.Here) Sensors.Look(w, ship);
        foreach (var ship in w.ships) ship.Held = false;
        foreach (var rock in w.rocks) rock.Held = false;
        foreach (var ship in w.ships) if (ship.Here) Combat.FireWeapons(w, ship);
        Combat.MoveProjectiles(w);
        foreach (var ship in w.ships) if (!ship.Destroyed) Crews.FightAboard(w, ship);
        foreach (var ship in w.ships) if (!ship.Destroyed) Morale.Settle(w, ship);
        Comms.Answer(w);
        Missions.Run(w);
    }

    private static void Add(World w, AddShip c)
    {
        var problems = ShipFile.Check(c.Spec);
        if (IdProblem(w, c.Id) is { } id) w.Report(EventKind.Refused, c.Id, detail: id);
        else if (problems.Count > 0) w.Report(EventKind.Refused, c.Id, detail: problems[0]);
        else if (!w.factions.ContainsKey(c.Faction)) w.Report(EventKind.Refused, c.Id, detail: $"no faction \"{c.Faction}\"");
        else
        {
            w.ships.Add(new Ship(c.Id, c.Spec, c.Faction, c.Position, c.Heading) { Order = c.Order, Captain = c.Captain });
            w.Report(EventKind.ShipArrived, c.Id);
        }
    }

    private static void Add(World w, AddBody c)
    {
        if (IdProblem(w, c.Id) is { } id) w.Report(EventKind.Refused, c.Id, detail: id);
        else w.bodies.Add(new Body(c.Id, c.Name, c.Position, c.Radius, c.Findings, Charted: c.Charted));
    }

    private static string? IdProblem(World w, string id) =>
        w.FindShip(id) is not null || w.Find(id) is not null ? $"the id \"{id}\" is already used" : null;

    /// <summary>Carries out an order, or returns why it cannot be.</summary>
    private static string? Obey(World w, Ship ship, IShipCommand command)
    {
        if (ship.Crossing is not null && command is (Launch or Board or Scan or OpenFire or RideCurrent)) return "nothing can be done until we are out of the current";
        switch (command)
        {
            case SetCourse c:
                if (!c.Heading.IsFinite || c.Heading.Length < 1e-6) return "no heading given";
                ship.Maneuver = new(ManeuverKind.Course, c.Heading.Direction(), Limit(c.Speed, 0, 1));
                return null;

            case SetManeuver c:
                if (c.Kind is ManeuverKind.Course or ManeuverKind.Helm or ManeuverKind.Ride) return "use a course or the helm for that";
                if (c.Kind == ManeuverKind.Route)
                {
                    if (ship.Route.Count == 0) return "no course has been plotted";
                    ship.Maneuver = new(ManeuverKind.Route);
                    return null;
                }
                if (c.Kind != ManeuverKind.FullStop && Unseen(w, ship, c.Target) is { } hidden) return hidden;
                if (c.Kind == ManeuverKind.Ram)
                {
                    if (w.Find(c.Target) is not (Ship or Rock)) return "only a ship can be rammed, or a rock shouldered aside";
                    if (w.FindShip(c.Target)?.Faction == ship.Faction) return "that ship is on our side";
                    if (ship.Effect(PowerSystem.Engines) <= 0) return "the engines are out";
                    if (ship.Maneuver.Kind != ManeuverKind.Ram) w.Report(EventKind.Ramming, ship.Id, c.Target);
                }
                ship.Maneuver = new(c.Kind, Target: c.Target, Distance: Math.Max(0, c.Distance));
                return null;

            case SetRoute c:
                if (c.Points.Any(p => !p.At.IsFinite)) return "a trackpoint has no place";
                foreach (var body in w.bodies)
                    if (ship.contacts.Any(k => k.Id == body.Id) && c.Points.Any(p => p.At.DistanceTo(body.Position) < body.Radius + Flight.Clearance(ship)))
                        return $"that trackpoint is too close to {body.Name}";
                ship.Route = [.. c.Points];
                ship.RouteSpeed = Limit(c.Speed, 0, 1);
                if (ship.Route.Count == 0 && ship.Maneuver.Kind == ManeuverKind.Route) ship.Maneuver = new(ManeuverKind.FullStop);
                return null;

            case RideCurrent c:
                if (Currents.WhyNot(w, ship, c.To) is { } trouble) return trouble;
                ship.Maneuver = new(ManeuverKind.Ride, Place: c.To);
                return null;

            case TakeHelm c:
                ship.Maneuver = new(ManeuverKind.Helm, Speed: Limit(c.Speed, 0, 1),
                    Turn: new(Limit(c.Pitch, -1, 1), Limit(c.Yaw, -1, 1), Limit(c.Roll, -1, 1)));
                return null;

            case SetPower c:
                ship.power[c.System] = Limit(c.Level, 0, Systems.MostPower);
                return null;

            case SetRepairs c:
                ship.repairsFirst = [.. c.First];
                return null;

            case SetShields c:
                if (ship.ShieldsRaised == c.Raised) return null;
                ship.ShieldsRaised = c.Raised;
                if (c.Raised) Comms.Notice(w, ship, Gesture.ShieldsRaised);
                return null;

            case SetTarget c:
                if (c.Target is null) { ship.Target = ship.TargetPart = null; return null; }
                if (Unseen(w, ship, c.Target) is { } unseen) return unseen;
                if (c.Part is not null && w.FindShip(c.Target)?.Parts.Any(p => p.Id == c.Part) != true) return $"the target has no part \"{c.Part}\"";
                var changed = ship.Target != c.Target;
                (ship.Target, ship.TargetPart) = (c.Target, c.Part);
                // Looking at a ship is no threat. Aiming at a part of it is.
                if ((c.Part is not null || changed && ship.firing.Count > 0) && w.FindShip(c.Target) is { } target) Lock(w, ship, target);
                return null;

            case OpenFire c:
                if (ship.Target is null) return "no target";
                if (!ship.weapons.Exists(weapon => weapon.Spec.Type == c.Weapons)) return $"no {c.Weapons.ToString().ToLowerInvariant()} weapons";
                if (ship.firing.Add(c.Weapons) && c.Weapons != WeaponType.Tractor && w.FindShip(ship.Target) is { } aimedAt) Lock(w, ship, aimedAt);
                return null;

            case CeaseFire c:
                ship.firing.Remove(c.Weapons);
                return null;

            case SetBeams c:
                ship.Beams = c.Setting;
                return null;

            case AcceptTow c:
                if (c.By is not null && (c.By == ship.Id || w.FindShip(c.By) is null)) return "no such ship to be towed by";
                ship.TowedBy = c.By;
                return null;

            case Board _: return Crews.Board(w, ship);
            case DoDrill c: return Crews.Do(w, ship, c.Drill);

            case Launch _:
                if (ship.Target is null) return "no target";
                return Combat.LaunchSalvo(w, ship) ? null : "no tube can fire at the target";

            case OrderCrew or Hail when ship.Id == w.Player && w.Mission is { Ending: null, Talking: true }: return "someone is still speaking";
            case Scan c: return Sensors.Start(w, ship, c.Target);
            case Hail c: return Comms.Hail(w, ship, c.Target, c.Tone, c.Topic);

            case SetOrder c:
                (ship.Order, ship.OrderDone, ship.Retreating) = (c.Order, false, false);
                if (c.Order is { Kind: not OrderKind.Attack }) ship.firing.Clear();
                return null;

            case TakeCommand _:
                w.Player = ship.Id;
                return null;

            case Continue _: return Missions.Continue(w);
            case Say c: return Missions.Say(w, ship, c.Reply);
            case Ask c: return Missions.Ask(w, ship, c.Who);

            case OrderCrew c:
                if (!w.topics.Exists(t => t.Id == c.Topic && t.Ship == "")) return "there is no such order to give now";
                w.Report(EventKind.CrewOrdered, ship.Id, detail: c.Topic);
                return null;

            case AnswerHold c: return Missions.Answer(w, ship, c.GoAhead);

            case Surrender _:
                if (ship.CanFight) return "the ship can still fight";
                if (ship.CanShield) return "the ship still has its shields";
                GiveUp(w, ship);
                return null;
        }
        throw new ArgumentException($"Unknown command {command.GetType().Name}");
    }

    /// <summary>A captain sees weapons locked on their ship. Doing it again to the
    /// same ship is not news.</summary>
    private static void Lock(World w, Ship ship, Ship target)
    {
        if (Comms.StanceOf(w, target, ship.Id).seen.ContainsKey(Gesture.WeaponsLocked)) return;
        Comms.React(w, target, ship, Gesture.WeaponsLocked);
    }

    public static void GiveUp(World w, Ship ship)
    {
        (ship.Surrendered, ship.ShieldsRaised, ship.Retreating, ship.Order) = (true, false, false, null);
        (ship.Target, ship.TargetPart, ship.Scanning) = (null, null, null);
        ship.firing.Clear();
        ship.Maneuver = new(ManeuverKind.FullStop);
        w.Report(EventKind.Surrendered, ship.Id);
    }

    private static string? Unseen(World w, Ship ship, string? target) =>
        target is null || w.Find(target) is null ? "no such target"
        : target == ship.Id ? "that is this ship"
        : ship.Sees(target) ? null : "the target is not on sensors";

    private static double Limit(double value, double least, double most) => double.IsFinite(value) ? Math.Clamp(value, least, most) : least;
}
