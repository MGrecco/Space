// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace FirstLight.Core;

/// <summary>
/// A request to change the world. Every change goes through a command, so that a
/// recorded list of commands can rebuild a session exactly. The names below are
/// the ones used in saved command logs.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(AddFaction), "addFaction")]
[JsonDerivedType(typeof(AddShip), "addShip")]
[JsonDerivedType(typeof(AddBody), "addBody")]
[JsonDerivedType(typeof(AddRock), "addRock")]
[JsonDerivedType(typeof(AddTopic), "addTopic")]
[JsonDerivedType(typeof(RemoveTopic), "removeTopic")]
[JsonDerivedType(typeof(StartMission), "startMission")]
[JsonDerivedType(typeof(TakeCommand), "takeCommand")]
[JsonDerivedType(typeof(OrderCrew), "orderCrew")]
[JsonDerivedType(typeof(AnswerHold), "answerHold")]
[JsonDerivedType(typeof(Continue), "continue")]
[JsonDerivedType(typeof(Say), "say")]
[JsonDerivedType(typeof(Ask), "ask")]
[JsonDerivedType(typeof(Tick), "tick")]
[JsonDerivedType(typeof(SetCourse), "setCourse")]
[JsonDerivedType(typeof(SetManeuver), "setManeuver")]
[JsonDerivedType(typeof(SetRoute), "setRoute")]
[JsonDerivedType(typeof(RideCurrent), "rideCurrent")]
[JsonDerivedType(typeof(TakeHelm), "takeHelm")]
[JsonDerivedType(typeof(SetPower), "setPower")]
[JsonDerivedType(typeof(SetRepairs), "setRepairs")]
[JsonDerivedType(typeof(SetShields), "setShields")]
[JsonDerivedType(typeof(SetTarget), "setTarget")]
[JsonDerivedType(typeof(OpenFire), "openFire")]
[JsonDerivedType(typeof(CeaseFire), "ceaseFire")]
[JsonDerivedType(typeof(SetBeams), "setBeams")]
[JsonDerivedType(typeof(AcceptTow), "acceptTow")]
[JsonDerivedType(typeof(Board), "board")]
[JsonDerivedType(typeof(DoDrill), "doDrill")]
[JsonDerivedType(typeof(Launch), "launch")]
[JsonDerivedType(typeof(Scan), "scan")]
[JsonDerivedType(typeof(Hail), "hail")]
[JsonDerivedType(typeof(SetOrder), "setOrder")]
[JsonDerivedType(typeof(Surrender), "surrender")]
public interface ICommand;

// ---- Setting up the world ----

public sealed record AddFaction(Faction Faction) : ICommand;

/// <summary>Adds a ship. Ships with an order fly themselves; others wait for commands.
/// Without a captain, a ship fights for as long as it can.</summary>
public sealed record AddShip(
    string Id, ShipSpec Spec, string Faction, Vec3 Position, Vec3 Heading, Order? Order = null, Captain? Captain = null) : ICommand;

/// <summary>Adds a moon, planet, wreck or other object. Findings is what a scan reveals.
/// Everyone knows where a charted one is, though not what is there now.</summary>
public sealed record AddBody(string Id, string Name, Vec3 Position, double Radius, string Findings = "", bool Charted = false) : ICommand;

/// <summary>Adds something adrift. Without a mass (in tonnes) or a strength it has
/// those of solid rock. Flaw is the side on which it is cracked.</summary>
public sealed record AddRock(string Id, string Name, Vec3 Position, Vec3 Velocity, double Radius, double Mass = 0, double Strength = 0, Vec3? Flaw = null, string Findings = "") : ICommand;

/// <summary>Gives the player something particular to say to a ship.</summary>
public sealed record AddTopic(Topic Topic) : ICommand;

public sealed record RemoveTopic(string Id) : ICommand;

/// <summary>Sets up a whole mission. The ships it uses, by package, and the captain's
/// standing orders come with it, so that a recorded game needs nothing else.</summary>
public sealed record StartMission(
    Mission Mission, IReadOnlyDictionary<string, ShipSpec> Packages, IReadOnlyDictionary<string, string>? StandingOrders = null) : ICommand;

/// <summary>Puts the player in command of a ship.</summary>
public sealed record TakeCommand(string Ship) : IShipCommand;

/// <summary>Moves time on by one step. Nothing else does.</summary>
public sealed record Tick : ICommand;

// ---- Orders to a ship ----

public interface IShipCommand : ICommand { string Ship { get; } }

/// <summary>Turn to a heading and hold a speed, given as a share of full speed.</summary>
public sealed record SetCourse(string Ship, Vec3 Heading, double Speed) : IShipCommand;

/// <summary>Fly a maneuver around a target. A distance of 0 uses a sensible one.</summary>
public sealed record SetManeuver(string Ship, ManeuverKind Kind, string? Target = null, double Distance = 0) : IShipCommand;

/// <summary>Plots a course through trackpoints, in place of any before it, and how
/// fast to fly it. The ship follows it once given the Route maneuver; a ship already
/// following one goes on with the new one. No points clears it.</summary>
public sealed record SetRoute(string Ship, IReadOnlyList<Trackpoint> Points, double Speed = 1) : IShipCommand;

/// <summary>Charge the drive and ride a current to a place. Any other order to the
/// helm calls it off, until the ship has left.</summary>
public sealed record RideCurrent(string Ship, Vec3 To) : IShipCommand;

/// <summary>Direct control. Each turn is from -1 to 1: pitch up, yaw to port and
/// roll to port are positive. Speed is a share of full speed.</summary>
public sealed record TakeHelm(string Ship, double Pitch, double Yaw, double Roll, double Speed) : IShipCommand;

/// <summary>Sets a system's power, where 1 is normal and 1.25 the most.</summary>
public sealed record SetPower(string Ship, PowerSystem System, double Level) : IShipCommand;

/// <summary>Which damaged parts to repair first, by id. The rest follow in the
/// order the ship lists them.</summary>
public sealed record SetRepairs(string Ship, IReadOnlyList<string> First) : IShipCommand;

public sealed record SetShields(string Ship, bool Raised) : IShipCommand;

/// <summary>Targets a ship, or one part of it. No target clears it.</summary>
public sealed record SetTarget(string Ship, string? Target, string? Part = null) : IShipCommand;

/// <summary>Keep firing one type of weapon at the target whenever it can bear.
/// For a tractor beam: take hold of the target and tow it.</summary>
public sealed record OpenFire(string Ship, WeaponType Weapons) : IShipCommand;

public sealed record CeaseFire(string Ship, WeaponType Weapons) : IShipCommand;

/// <summary>Sets the beams to disable, which knocks systems out and spares the
/// hull and crew, or back to full power.</summary>
public sealed record SetBeams(string Ship, BeamSetting Setting) : IShipCommand;

/// <summary>Says which ship may take this one in tow, or that none may. For
/// missions: a rescue, or a prisoner to bring in.</summary>
public sealed record AcceptTow(string Ship, string? By) : IShipCommand;

/// <summary>Sends a strike team across to the target. If a part is targeted they
/// wreck it as well. The shield on that side must be down.</summary>
public sealed record Board(string Ship) : IShipCommand;

/// <summary>Has the crew do something that takes experience.</summary>
public sealed record DoDrill(string Ship, Drill Drill) : IShipCommand;

/// <summary>Fire one torpedo from every tube that can bear.</summary>
public sealed record Launch(string Ship) : IShipCommand;

public sealed record Scan(string Ship, string Target) : IShipCommand;

/// <summary>Speaks to a ship in a tone, or about a topic, which sets the tone.</summary>
public sealed record Hail(string Ship, string Target, Gesture Tone, string? Topic = null) : IShipCommand;

/// <summary>Gives the crew an order that the mission offers, by its topic.</summary>
public sealed record OrderCrew(string Ship, string Topic) : IShipCommand;

/// <summary>Answers an officer who has stopped an attack: stand down, or go ahead.</summary>
public sealed record AnswerHold(string Ship, bool GoAhead) : IShipCommand;

/// <summary>Moves a conversation on to the next line.</summary>
public sealed record Continue(string Ship) : IShipCommand;

/// <summary>Says one of the things that can be said in the open conversation.</summary>
public sealed record Say(string Ship, string Reply) : IShipCommand;

/// <summary>Asks an officer for advice.</summary>
public sealed record Ask(string Ship, string Who) : IShipCommand;

/// <summary>Gives up. Only a ship with no way left to defend itself can. It
/// stops, lowers its shields and takes no more orders.</summary>
public sealed record Surrender(string Ship) : IShipCommand;

/// <summary>Tells a ship to fly itself, or with no order, to stop doing so.</summary>
public sealed record SetOrder(string Ship, Order? Order) : IShipCommand;

public enum PowerSystem { Engines, Shields, Sensors, Weapons }

public enum ManeuverKind { FullStop, Course, Helm, Intercept, Follow, KeepDistance, Orbit, Skirmish, Evade, Ram, Route, Ride }

public enum OrderKind { Hold, Approach, Orbit, Attack, Flee, Hail, Leave }

/// <summary>What a self-flying ship is trying to do. Tone is used by Hail.
/// Leave goes away from the target in peace; Flee runs from it behind shields.</summary>
public sealed record Order(OrderKind Kind, string? Target = null, double Distance = 0, Gesture Tone = Gesture.Courtesy);
