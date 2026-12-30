// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace FirstLight.Core;

public enum EventKind
{
    Refused, ShipArrived, Detected, LostContact, ScanStarted, ScanCompleted, ScanBroken,
    Hailed, Answered, WeaponFired, ShieldHit, ShieldDown, HullHit, PartDisabled, PartDestroyed, PartRepaired,
    PowerShort, SectionLost, ShipDestroyed, Surrendered, BrokeOff, Escaped,
    Wavering, Mutiny, Boarded, BoardersLost, Captured, DrillDone, Shaken,
    CollisionAhead, Collided, Ramming,
    BodyFound, TorpedoChosen,
    TrackpointReached, CourseDone, Charging, Departed, Arrived, RideBroken,
    Struck, Deflected, Broken
}

/// <summary>Something that happened, for callouts, logs and mission triggers.
/// Other is the second ship or object, and Detail a part, weapon, tone or reason.</summary>
public sealed record SimEvent(int Tick, EventKind Kind, string Ship, string? Other = null, string? Detail = null, double Amount = 0);

/// <summary>The whole simulated world. Anyone can read it; only the simulation
/// changes it.</summary>
public sealed class World
{
    /// <summary>Steps in a second of simulated time.</summary>
    public const int TicksPerSecond = 20;
    public const double Step = 1.0 / TicksPerSecond;

    internal readonly SortedDictionary<string, Faction> factions = new(StringComparer.Ordinal);
    internal readonly List<Ship> ships = [];
    internal readonly List<Body> bodies = [];
    internal readonly List<Rock> rocks = [];
    internal readonly List<Projectile> projectiles = [];
    internal readonly List<PendingAnswer> answers = [];
    internal readonly List<Topic> topics = [];
    internal readonly List<SimEvent> events = [];

    internal World() { }

    public int Time { get; internal set; }
    [JsonIgnore] public double Seconds => Time * Step;

    /// <summary>The ship the player commands, if there is a player.</summary>
    public string? Player { get; internal set; }

    public IReadOnlyDictionary<string, Faction> Factions => factions;
    public IReadOnlyList<Ship> Ships => ships;
    public IReadOnlyList<Body> Bodies => bodies;
    public IReadOnlyList<Rock> Rocks => rocks;
    public IReadOnlyList<Projectile> Projectiles => projectiles;
    public IReadOnlyList<PendingAnswer> Answers => answers;
    public IReadOnlyList<Topic> Topics => topics;

    /// <summary>Additions of ours that are switched off in this world.</summary>
    [JsonIgnore] public IReadOnlySet<Addition> Off => off;
    internal readonly SortedSet<Addition> off = [];
    public IReadOnlyList<SimEvent> Events => events;
    public int ProjectilesFired { get; internal set; }

    public Ship? FindShip(string? id) => ships.Find(s => s.Id == id);

    /// <summary>A ship still in one piece, a body, or a rock.</summary>
    public ISpaceObject? Find(string? id) =>
        (ISpaceObject?)ships.Find(s => s.Id == id && !s.Destroyed) ?? bodies.Find(b => b.Id == id) ?? (ISpaceObject?)rocks.Find(r => r.Id == id);

    /// <summary>What a ship's weapon is doing now, or what is stopping it.</summary>
    public WeaponState StateOf(Ship ship, Weapon weapon) => Combat.StateOf(this, ship, weapon);

    internal void Report(EventKind kind, string ship, string? other = null, string? detail = null, double amount = 0) =>
        events.Add(new(Time, kind, ship, other, detail, amount));

    /// <summary>Reports damage. Hits of the same kind within a second are added
    /// together, so that a beam is one event rather than twenty a second.</summary>
    internal void ReportHit(EventKind kind, string ship, string by, string? detail, double amount)
    {
        for (var i = events.Count - 1; i >= 0 && events[i].Tick > Time - TicksPerSecond; i--)
        {
            var e = events[i];
            if (e.Kind != kind || e.Ship != ship || e.Other != by || e.Detail != detail) continue;
            events[i] = e with { Amount = e.Amount + amount };
            return;
        }
        Report(kind, ship, by, detail, amount);
    }
}

public interface ISpaceObject
{
    string Id { get; }
    Vec3 Position { get; }
    Vec3 Velocity { get; }
    double Radius { get; }
}

/// <summary>A moon, a wreck or a station: something that stays where it is.</summary>
public sealed record Body(string Id, string Name, Vec3 Position, double Radius, string Findings, double? ScanWithin = null, bool Charted = false) : ISpaceObject
{
    [JsonIgnore] public Vec3 Velocity => Vec3.Zero;
}

/// <summary>What the helm is doing. Turn is only used by direct control.</summary>
public sealed record Maneuver(
    ManeuverKind Kind, Vec3 Heading = default, double Speed = 0, string? Target = null, double Distance = 0, Vec3 Turn = default, Vec3 Place = default);

/// <summary>A place on a plotted course. The ship flies there, or rides a current.</summary>
public sealed record Trackpoint(Vec3 At, bool Ride = false)
{
    public static implicit operator Trackpoint(Vec3 at) => new(at);
}

/// <summary>A part of a ship: a subsystem or a weapon.</summary>
public class Part
{
    internal Part(string id, string name, double strength, double disabledAt, Vec3 place) =>
        (Id, Name, Strength, Condition, DisabledAt, Place) = (id, name, strength, strength, disabledAt, place);

    public string Id { get; }
    [JsonIgnore] public string Name { get; }
    [JsonIgnore] public double Strength { get; }
    [JsonIgnore] public double DisabledAt { get; }

    /// <summary>In meters from the ship's middle, along the ship's own axes.</summary>
    [JsonIgnore] public Vec3 Place { get; }

    public double Condition { get; internal set; }
    [JsonIgnore] public bool Works => Condition > Strength * DisabledAt;
    [JsonIgnore] public bool Destroyed => Condition <= 0;

    /// <summary>True once a part has been destroyed. It can be patched up, slowly,
    /// but never fully restored.</summary>
    public bool Wrecked { get; internal set; }

    /// <summary>True once the section it was in has broken off. It cannot be repaired.</summary>
    public bool Gone { get; internal set; }

    /// <summary>The most it can be repaired to.</summary>
    [JsonIgnore] public double RepairLimit => Gone ? 0 : Wrecked ? Strength * Math.Min(1, DisabledAt + 0.1) : Strength;
}

public sealed class Subsystem : Part
{
    internal Subsystem(SubsystemSpec spec, double scale)
        : base(spec.Id, spec.Name, spec.Strength, spec.DisabledAt, spec.Position * scale) => Spec = spec;

    [JsonIgnore] public SubsystemSpec Spec { get; }
}

public sealed class Weapon : Part
{
    internal Weapon(WeaponSpec spec, double scale)
        : base(spec.Id, spec.Name, spec.Strength, spec.DisabledAt, spec.Position * scale)
    {
        Spec = spec;
        Strip = [.. (spec.Strip ?? []).Select(p => p * scale)];
        FiresFrom = Place;
        Charge = 1;
        Ready = spec.Type == WeaponType.Torpedo ? Math.Min(spec.Ready, spec.Ammunition) : 0;
        Aboard = spec.Type == WeaponType.Torpedo ? spec.Ammunition - Ready : 0;
    }

    [JsonIgnore] public WeaponSpec Spec { get; }

    /// <summary>Beam and pulse: 1 is ready. Torpedo: progress of the next reload.</summary>
    public double Charge { get; internal set; }

    /// <summary>Torpedoes loaded, and torpedoes still in store for this tube.</summary>
    public int Ready { get; internal set; }
    public int Aboard { get; internal set; }

    /// <summary>The strip a beam can fire from, in meters like Place.</summary>
    [JsonIgnore] public IReadOnlyList<Vec3> Strip { get; }

    /// <summary>The point on the hull it last fired from, in meters like Place.</summary>
    [JsonIgnore] public Vec3 FiresFrom { get; internal set; }

    /// <summary>The first step at which it may fire again.</summary>
    internal int NextShot;

    /// <summary>What a beam is hitting at this moment, for drawing it.</summary>
    public string? FiringAt { get; internal set; }
}

/// <summary>A piece of the hull that can break off.</summary>
public sealed class Section
{
    internal Section(SectionSpec spec, double scale) => (Spec, Condition, Place) = (spec, spec.Strength, spec.Position * scale);

    public string Id => Spec.Id;
    [JsonIgnore] public SectionSpec Spec { get; }
    [JsonIgnore] public Vec3 Place { get; }
    public double Condition { get; internal set; }
    [JsonIgnore] public bool Lost => Condition <= 0;
}

/// <summary>What one ship knows about another object.</summary>
public sealed class Contact(string id)
{
    public string Id { get; } = id;
    public bool InRange { get; internal set; }
    public bool Scanned { get; internal set; }

    /// <summary>Where it was when last seen.</summary>
    public Vec3 LastSeen { get; internal set; }

    /// <summary>What a completed scan of an object revealed.</summary>
    public string Findings { get; internal set; } = "";
}

public sealed class Ship : ISpaceObject
{
    internal readonly SortedDictionary<PowerSystem, double> power =
        new(Enum.GetValues<PowerSystem>().ToDictionary(s => s, _ => 1.0));
    internal readonly double[] shields;
    internal readonly bool[] shieldsDown;
    internal readonly List<Subsystem> subsystems;
    internal readonly List<Weapon> weapons;
    internal readonly List<Section> sections;
    internal readonly List<Contact> contacts = [];
    internal readonly SortedDictionary<string, Stance> stances = new(StringComparer.Ordinal);
    internal readonly SortedSet<WeaponType> firing = [];
    internal IReadOnlyList<string> repairsFirst = [];
    internal readonly List<Boarding> boarders = [];
    internal readonly int[] magazine = [];
    internal readonly List<string> damaged = [];
    internal readonly int[] drillUntil = new int[Enum.GetValues<Drill>().Length], drillReady = new int[Enum.GetValues<Drill>().Length];

    internal Ship(string id, ShipSpec spec, string faction, Vec3 position, Vec3 heading)
    {
        (Id, Spec, Faction, Position, Attitude) = (id, spec, faction, position, Rotation.Facing(heading));
        Hull = spec.Hull;
        Battery = spec.Power.Battery;
        var crew = spec.Crew ?? new();
        (Crew, StrikeTeam, Experience) = (crew.Size, crew.StrikeTeam, crew.Experience);
        shields = [.. Enum.GetValues<Facing>().Select(side => spec.Shields.Strength[side])];
        shieldsDown = new bool[shields.Length];
        subsystems = [.. spec.Subsystems.Select(p => new Subsystem(p, spec.Scale))];
        weapons = [.. spec.Weapons.Select(w => new Weapon(w, spec.Scale))];
        sections = [.. (spec.Sections ?? []).Select(s => new Section(s, spec.Scale))];
        if (spec.Original is not { } original) return;
        Reserve = original.Reserve;
        magazine = [.. original.Torpedoes.Select(t => t.Aboard)];
        Torpedoes.Fill(this);
    }

    public string Id { get; }
    public string Faction { get; internal set; }
    [JsonIgnore] public ShipSpec Spec { get; }
    [JsonIgnore] public double Radius => Spec.RadiusInMeters;

    /// <summary>Half its width, height and length, in meters.</summary>
    [JsonIgnore] public Vec3 HalfSize => Spec.Size is { } size ? size * (Spec.Scale / 2) : new(Radius, Radius, Radius);

    /// <summary>How far the hull reaches in a direction, taken as an egg shape.</summary>
    internal double ReachToward(Vec3 way)
    {
        var (d, half) = (Attitude.ToLocal(way).Direction(Vec3.Ahead), HalfSize);
        double x = d.X / half.X, y = d.Y / half.Y, z = d.Z / half.Z;
        return 1 / Math.Sqrt(x * x + y * y + z * z);
    }

    // Collisions
    internal string? WarnedOf;
    internal int WarnedUntil, RamsUntil;

    /// <summary>True once its captain has tried to ram as a last resort.</summary>
    public bool HasRammed { get; internal set; }

    // Flight
    public Vec3 Position { get; internal set; }
    public Vec3 Velocity { get; internal set; }
    public Rotation Attitude { get; internal set; }

    /// <summary>Radians a second about the ship's own axes.</summary>
    public Vec3 Turning { get; internal set; }
    public Maneuver Maneuver { get; internal set; } = new(ManeuverKind.FullStop);
    /// <summary>The trackpoints still ahead, in order. They stay when the ship does
    /// something else, so that the course can be taken up again.
    /// The list itself never changes, only which list it is: orders and saved games
    /// may hold on to it.</summary>
    public IReadOnlyList<Trackpoint> Route { get; internal set; } = [];

    /// <summary>How fast to fly it, as a share of full speed.</summary>
    public double RouteSpeed { get; internal set; } = 1;

    // Riding a current
    /// <summary>How far the drive is charged, 0 to 1.</summary>
    public double Charge { get; internal set; }
    internal Vec3? ChargingFor;
    internal double EnginesWere;
    internal int NextRide;

    /// <summary>Set while a current is carrying the ship.</summary>
    public Crossing? Crossing { get; internal set; }

    /// <summary>True if the ship is whole and not between places: others can see it,
    /// hit it and run into it.</summary>
    [JsonIgnore] public bool Here => !Destroyed && Crossing is null;

    /// <summary>In a skirmish: true while drawing away for another pass.</summary>
    public bool Extending { get; internal set; }
    public int PassStarted { get; internal set; } = -1000;
    [JsonIgnore] public Vec3 Bow => Attitude.ToWorld(Vec3.Ahead);

    // Systems
    public IReadOnlyDictionary<PowerSystem, double> Power => power;
    public double Battery { get; internal set; }

    /// <summary>What is left in the second battery of a ship of the original game.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Reserve { get; internal set; }

    /// <summary>Which of its kinds of torpedo such a ship loads now.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int TorpedoKind { get; internal set; }

    /// <summary>The torpedo its tubes fire now, or null if they have their own.</summary>
    [JsonIgnore] public TorpedoType? Torpedo => Spec.Original is { Torpedoes: { Count: > 0 } kinds } ? kinds[TorpedoKind] : null;

    /// <summary>The share of the power asked for that is being met, 0 to 1.</summary>
    public double Supply { get; internal set; } = 1;
    public double Hull { get; internal set; }
    public bool Destroyed { get; internal set; }
    public bool Surrendered { get; internal set; }
    public bool ShieldsRaised { get; internal set; }

    /// <summary>What is left of each shield, in the order of <see cref="Facing"/>.</summary>
    public IReadOnlyList<double> Shields => shields;

    /// <summary>Which shields have collapsed. One stops nothing until it has
    /// recovered a tenth of its strength.</summary>
    public IReadOnlyList<bool> ShieldsDown => shieldsDown;
    public IReadOnlyList<Subsystem> Subsystems => subsystems;
    public IReadOnlyList<Weapon> Weapons => weapons;
    public IReadOnlyList<Section> Sections => sections;
    public IReadOnlyList<string> RepairsFirst => repairsFirst;

    // Tactical, sensors and communications
    internal int LastBeam = -1000;
    public string? Target { get; internal set; }
    public string? TargetPart { get; internal set; }
    public IReadOnlySet<WeaponType> Firing => firing;
    public IReadOnlyList<Contact> Contacts => contacts;
    public string? Scanning { get; internal set; }
    public double ScanProgress { get; internal set; }

    /// <summary>This captain's view of other ships, by ship id.</summary>
    public IReadOnlyDictionary<string, Stance> Stances => stances;
    public Order? Order { get; internal set; }

    /// <summary>Who decides for a ship that flies itself.</summary>
    public Captain? Captain { get; internal set; }

    /// <summary>Seconds the captain has seen no hope, and seconds the second in
    /// command has seen none while the captain fights on.</summary>
    public double Doubt { get; internal set; }
    public double Unrest { get; internal set; }

    /// <summary>After a mutiny no one gives orders until this step.</summary>
    public int TurmoilUntil { get; internal set; }

    /// <summary>What the beams are set to do.</summary>
    public BeamSetting Beams { get; internal set; }

    /// <summary>A ship that this one lets take it in tow, set by a mission. Its
    /// tractor beam is welcome: it is no attack, and shields let it through.</summary>
    public string? TowedBy { get; internal set; }

    // Crew
    public double Morale { get; internal set; } = FirstLight.Core.Morale.Steady;

    /// <summary>True from when morale breaks until the crew has calmed down.</summary>
    public bool Shaken { get; internal set; }

    /// <summary>People aboard, and how many of them are ready to board others.</summary>
    public double Crew { get; internal set; }
    public double StrikeTeam { get; internal set; }
    public double Experience { get; internal set; }
    internal int NextTeamAt;

    /// <summary>Strike teams fighting aboard this ship.</summary>
    public IReadOnlyList<Boarding> Boarders => boarders;

    /// <summary>The ship that took this one, if it was taken.</summary>
    public string? Captor { get; internal set; }

    /// <summary>When each drill ends and can be done again, in steps, in the
    /// order of <see cref="Drill"/>.</summary>
    public IReadOnlyList<int> DrillsUntil => drillUntil;
    public IReadOnlyList<int> DrillsReady => drillReady;

    /// <summary>True while a tractor beam has hold of this ship.</summary>
    public bool Held { get; internal set; }

    /// <summary>True once a Hail order has been carried out.</summary>
    public bool OrderDone { get; internal set; }

    /// <summary>True while a ship that can no longer fight is running for it.</summary>
    public bool Retreating { get; internal set; }

    /// <summary>True if any weapon still works and has something to fire.</summary>
    [JsonIgnore] public bool CanFight => !Surrendered && weapons.Exists(w =>
        w.Works && w.Spec.Type != WeaponType.Tractor && (w.Spec.Type != WeaponType.Torpedo || w.Ready + w.Aboard > 0));

    /// <summary>True if the shields still work on at least one side.</summary>
    [JsonIgnore] public bool CanShield => !Surrendered && Working(SubsystemKind.Shields) > 0 && shieldsDown.Contains(false);

    [JsonIgnore] public IEnumerable<Part> Parts => subsystems.Concat<Part>(weapons);

    /// <summary>True if this ship's sensors have the object now.</summary>
    public bool Sees(string? id) => contacts.Find(c => c.Id == id) is { InRange: true };

    /// <summary>How well a system works now: 0 is not at all, 1 is normal.
    /// Damage counts by the share of its parts still working.</summary>
    public double Effect(PowerSystem system)
    {
        var kind = system switch
        {
            PowerSystem.Engines => SubsystemKind.Engines, PowerSystem.Shields => SubsystemKind.Shields,
            PowerSystem.Sensors => SubsystemKind.Sensors, _ => SubsystemKind.WeaponControl
        };
        return power[system] * Supply * Working(kind);
    }

    /// <summary>The share of parts of a kind that work; 1 if the ship has none.</summary>
    internal double Working(SubsystemKind kind)
    {
        int all = 0, working = 0;
        foreach (var part in subsystems)
        {
            if (part.Spec.Kind != kind) continue;
            all++;
            if (part.Works) working++;
        }
        return all == 0 ? 1 : (double)working / all;
    }
}

/// <summary>A pulse or torpedo in flight.</summary>
public sealed class Projectile : ISpaceObject
{
    public required int Number { get; init; }
    public required string From { get; init; }
    public required WeaponType Type { get; init; }

    /// <summary>The id of the weapon that fired it.</summary>
    public required string Weapon { get; init; }
    public required double Damage { get; init; }
    public required double Speed { get; init; }

    /// <summary>Radians a second; 0 flies straight.</summary>
    public required double TurnRate { get; init; }
    public required string? Target { get; init; }
    public required string? TargetPart { get; init; }
    public required double Blast { get; init; }

    /// <summary>Seconds it can still turn.</summary>
    public double SteersFor { get; internal set; }
    public Vec3 Position { get; internal set; }
    public Vec3 Velocity { get; internal set; }

    /// <summary>Meters it can still travel.</summary>
    public double RangeLeft { get; internal set; }
    [JsonIgnore] public string Id => $"projectile-{Number}";
    [JsonIgnore] public double Radius => 0;
}

/// <summary>A captain thinking over a hail.</summary>
public sealed record PendingAnswer(int At, string From, string To, Gesture Tone, string? Topic = null);
