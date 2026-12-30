// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace FirstLight.Core;

/// <summary>The six sides a shield protects.</summary>
public enum Facing { Front, Rear, Top, Bottom, Left, Right }

public enum SubsystemKind { Power, Engines, Shields, Sensors, WeaponControl, Repair, Bridge, Structure, Warp, Cloak }

/// <summary>Beam: hits at once and drains a charge. Pulse: fast unguided shots.
/// Torpedo: slow, guided, limited in number. Tractor: harmless; takes hold of a
/// ship where its shield is down and draws it in.</summary>
public enum WeaponType { Beam, Pulse, Torpedo, Tractor }

/// <summary>
/// A ship as described in ship.json; docs/SHIP-FORMAT.md explains every field.
/// Positions and sizes are in the model's units, and Scale is how many meters
/// one of those is. Everything else is in meters, seconds and degrees.
/// </summary>
public sealed record ShipSpec(
    string Name, string Class, string Model, double Scale, double Radius, double Mass, double Hull,
    PowerSpec Power, EngineSpec? Engines, ShieldSpec Shields, SensorSpec Sensors, RepairSpec Repair,
    IReadOnlyList<SubsystemSpec> Subsystems, IReadOnlyList<WeaponSpec> Weapons,
    IReadOnlyList<SectionSpec>? Sections = null, LookSpec? Look = null, CrewSpec? Crew = null,
    // Width, height and length, for collisions. Left out, it is as wide as Radius all around.
    Vec3? Size = null,
    // Only for ships read from the original game, which then follow its rules.
    OriginalSpec? Original = null)
{
    [JsonIgnore] public double RadiusInMeters => Radius * Scale;
}

/// <summary>How many are aboard, how many of them are trained for strike teams, and
/// how experienced the crew is, from 0 to 100: green below 25, trained, seasoned
/// from 50 and veteran from 75.</summary>
public sealed record CrewSpec(int Size = 200, int StrikeTeam = 36, double Experience = 50);

/// <summary>How a hull without textures is dressed: the size of its plates in model
/// units, how many have lit windows (0 to 1), and the colors of its windows and
/// engine plumes. Textured models only use the plume.</summary>
public sealed record LookSpec(double Plate = 0.2, double Windows = 0.1, string WindowLight = "#ffe9c8", string Plume = "#6fd4ff", double PlumeSize = 0.3);

/// <summary>Output is per second; the battery covers a shortfall. The needs are
/// what each system draws per second at its normal setting.</summary>
public sealed record PowerSpec(double Output, double Battery, PowerNeeds Needs);

public sealed record PowerNeeds(double Engines, double Shields, double Sensors, double Weapons);

public sealed record EngineSpec(double MaxSpeed, double Acceleration, double TurnRate, double TurnAcceleration);

public sealed record ShieldSpec(FacingValues Strength, FacingValues Recharge, string Color);

public sealed record FacingValues(double Front, double Rear, double Top, double Bottom, double Left, double Right)
{
    public double this[Facing side] => side switch
    {
        Facing.Front => Front, Facing.Rear => Rear, Facing.Top => Top,
        Facing.Bottom => Bottom, Facing.Left => Left, _ => Right
    };
}

/// <summary>Range to detect and scan; ScanTime is how long a scan takes.</summary>
public sealed record SensorSpec(double Range, double ScanRange, double ScanTime);

/// <summary>Each team restores Rate points of strength a second.</summary>
public sealed record RepairSpec(int Teams, double Rate);

/// <summary>A part that can be targeted and damaged. It stops working at or below
/// DisabledAt (a share of its strength). Losing a critical part loses the ship.</summary>
public sealed record SubsystemSpec(
    string Id, string Name, SubsystemKind Kind, Vec3 Position, double Strength, double DisabledAt = 0.5, bool Critical = false,
    // Repairs take this many times as long.
    double Complexity = 1);

/// <summary>A piece of the hull that breaks off when it has taken its strength in
/// damage, and takes the listed parts with it for good. The model's node with the
/// same name as the id is what breaks off.</summary>
public sealed record SectionSpec(string Id, string Name, Vec3 Position, double Strength, IReadOnlyList<string> Parts);

/// <summary>A weapon and its firing arc. Forward is the middle of the arc and Up
/// says which way is up for it.</summary>
public sealed record WeaponSpec(
    string Id, string Name, WeaponType Type, Vec3 Position, double Strength, Vec3 Forward, Vec3 Up, ArcSpec Arc,
    double Range, double Damage, double Recharge, double DisabledAt = 0.5,
    // Beam: seconds a full charge lasts. Damage is per second.
    double Duration = 0,
    // Pulse and torpedo: Damage is per hit, Recharge is the time between shots.
    double Speed = 0,
    // Torpedo: how fast it turns, how many are ready, and how many are aboard.
    double TurnRate = 0, int Ready = 1, int Ammunition = 0,
    // Everything this close to the part that is hit is hurt too, in model units.
    double Blast = 0,
    // Beam: full damage up to this distance, fading beyond it. 0 is half the range.
    double FullRange = 0,
    // Torpedo: seconds it can steer before it flies straight on. 0 is all the way.
    double Guidance = 0,
    // Tractor: its force, in the units of mass times meters a second squared.
    double Pull = 0,
    // Beam: points along a strip on the hull. It fires from the one nearest the target.
    IReadOnlyList<Vec3>? Strip = null,
    // Such as "#ff5a1f". Left out, the color of the ship's people.
    string? Color = null,
    // Beam and pulse: the share of a full charge it needs to fire.
    double FiresAt = 1,
    // Pulse: the share of a full charge a shot uses, so that some can fire in bursts.
    double ShotCost = 1,
    // Pulse and torpedo: the least seconds between two shots.
    double Cooldown = 0,
    // Beam: what is left of it at the very end of its range.
    double Faintest = 0.35,
    // Repairs take this many times as long.
    double Complexity = 1);

/// <summary>What only ships of the original game have. Any ship with this follows
/// the original's rules where they differ from ours; docs/BC-FIDELITY.md lists them
/// and says how sure each one is. Reserve is the second battery. The conduits are
/// the most power a second that can flow from the plant and main battery together,
/// and from the reserve. TractorDraw is per second while a tractor beam holds.</summary>
public sealed record OriginalSpec(
    double Reserve, double MainConduit, double ReserveConduit, double TractorDraw,
    // Weapons of these types take turns: only one fires at a time.
    IReadOnlyList<WeaponType> OneAtATime,
    // The kinds of torpedo aboard. All tubes load from the same store.
    IReadOnlyList<TorpedoType> Torpedoes,
    double HullComplexity = 1);

/// <summary>One kind of torpedo, how many are aboard, and how it flies.</summary>
public sealed record TorpedoType(string Name, int Aboard, double Damage, double Speed, double TurnRate, double Guidance, string? Color = null);

/// <summary>How far the arc opens to each side of forward, in degrees.</summary>
public sealed record ArcSpec(double Left, double Right, double Down, double Up);
