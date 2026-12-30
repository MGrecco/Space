// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>
/// The command deck along the bottom of the screen. Every order used in flight or
/// in a fight is on it at once; the rarer ones are in drawers opened from the side.
/// </summary>
public partial class Deck : Control
{
    public const float Height = 256;
    private static readonly Color HelmColor = Ui.Twilight, ShipColor = Ui.Current, GunColor = Ui.Alarm,
        PowerColor = new("#8fb4e8"), SensorColor = new("#a98be8");

    private readonly Session session;
    private readonly Action<ICommand> send;
    private readonly List<Action> updates = [];
    private readonly Drawers drawers;
    private Vec3 heading;

    private World World => session.World;
    private Ship Us => World.FindShip(Cast.Player)!;
    private Ship? TargetShip => World.FindShip(Us.Target);

    public Deck(Session session, Action<ICommand> send, SpaceView space, Drawers drawers, Action nextTarget)
    {
        (this.session, this.send, this.drawers) = (session, send, drawers);
        heading = Us.Bow;
        MouseFilter = MouseFilterEnum.Ignore;
        var row = Ui.Row(8,
            new Station("HELM", HelmColor, 410, Helm()),
            new Station("WEAPONS", GunColor, 372, Weapons()),
            new Station("SHIP", ShipColor, 322, OwnShip()),
            new Station("POWER", PowerColor, 196, Power()),
            new Station("TARGET", SensorColor, 0, Target(space, nextTarget)));
        row.GetChild<Control>(4).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(row);
        Refresh();
    }

    public void Refresh()
    {
        foreach (var update in updates) update();
    }

    /// <summary>A rectangle with its lower right corner cut off.</summary>
    public static Vector2[] Cut(Rect2 r, float cut = 9) =>
        [r.Position, new(r.End.X, r.Position.Y), new(r.End.X, r.End.Y - cut), new(r.End.X - cut, r.End.Y), new(r.Position.X, r.End.Y)];

    // ---- Helm ----

    public double SpeedOrdered => Us.Maneuver.Kind is ManeuverKind.Course or ManeuverKind.Helm ? Us.Maneuver.Speed : Us.Maneuver.Kind == ManeuverKind.Route ? Us.RouteSpeed
        : Us.Spec.Engines is { } e ? Math.Clamp(Us.Velocity.Length / e.MaxSpeed, 0, 1) : 0;

    private Vec3 CurrentHeading => Us.Maneuver.Kind == ManeuverKind.Course ? heading : Us.Bow;

    public void Course(Vec3 direction, double share)
    {
        heading = direction.Direction(Vec3.Ahead);
        send(new SetCourse(Us.Id, heading, share));
    }

    private static double Climb(Vec3 d) => Exact.Degrees(Exact.Atan2(d.Y, Math.Sqrt(d.X * d.X + d.Z * d.Z)));

    private static Vec3 Toward(double bearing, double climb)
    {
        double b = Exact.Radians(bearing), c = Exact.Radians(climb);
        return new(Exact.Sin(b) * Exact.Cos(c), Exact.Sin(c), -Exact.Cos(b) * Exact.Cos(c));
    }

    public void Maneuver(ManeuverKind kind) => send(new SetManeuver(Us.Id, kind, kind == ManeuverKind.FullStop ? null : Us.Target));

    private Control Helm()
    {
        var speed = new Scale("SPEED", HelmColor, 0, 100, 10);
        speed.Chosen += v => { if (Us.Maneuver.Kind == ManeuverKind.Route) send(new SetRoute(Us.Id, Us.Route, v / 100)); else Course(CurrentHeading, v / 100); };
        var climb = new Scale("CLIMB", HelmColor, -60, 60, 10, "°");
        climb.Chosen += v => Course(Toward(Compass.Bearing(CurrentHeading), v), Math.Max(SpeedOrdered, 0.25));
        var compass = new Compass { SizeFlagsVertical = SizeFlags.ExpandFill };
        compass.Steered += bearing => Course(Toward(bearing, Climb(CurrentHeading)), Math.Max(SpeedOrdered, 0.25));
        updates.Add(() =>
        {
            speed.Show(SpeedOrdered * 100, Us.Spec.Engines is { } e ? Us.Velocity.Length / e.MaxSpeed * 100 : 0);
            climb.Show(Climb(CurrentHeading), Climb(Us.Bow));
            compass.Show(Us, Us.Maneuver.Kind == ManeuverKind.Course ? heading : null, World.Find(Us.Target) is { } t ? t.Position - Us.Position : null);
        });

        var tiles = Ui.Column(5);
        foreach (var (kind, title, key) in new[] {
            (ManeuverKind.Skirmish, "SKIRMISH", "K"), (ManeuverKind.Intercept, "INTERCEPT", "I"), (ManeuverKind.Orbit, "ORBIT", "O"),
            (ManeuverKind.KeepDistance, "HOLD RANGE", "L"), (ManeuverKind.Evade, "RETREAT", "V"), (ManeuverKind.FullStop, "FULL STOP", "H") })
        {
            var tile = new Tile(title, HelmColor, () => Maneuver(kind), key, 32);
            updates.Add(() => tile.Show(Us.Maneuver.Kind == kind, kind == ManeuverKind.FullStop || Us.Target is not null));
            tiles.AddChild(tile);
        }
        tiles.CustomMinimumSize = new(112, 0);
        return Ui.Row(8, speed, climb, compass, tiles);
    }

    // ---- Weapons ----

    private Control Weapons()
    {
        var salvo = new Tile("LAUNCH SALVO", GunColor, () => send(new Launch(Us.Id)), "X", 30);
        updates.Add(() => salvo.Show(false, Us.Weapons.Any(w => w.Spec.Type == WeaponType.Torpedo && World.StateOf(Us, w) == WeaponState.Ready)));
        var setting = new Tile("FULL POWER", GunColor, ToggleBeams, "5", 30) { AccessibilityName = "BEAM SETTING", TooltipText = "Full power destroys. Disabling beams knock parts out and spare the ship. Beams against the crew spare the ship and leave few to defend it." };
        updates.Add(() => setting.Show(Us.Beams != BeamSetting.Full, true, Us.Beams switch { BeamSetting.Disable => "TO DISABLE", BeamSetting.Crew => "AT CREW", _ => "FULL POWER" }));
        var board = new Tile("SEND TEAM", GunColor, () => send(new Board(Us.Id)), "4", 30) { TooltipText = "Send a strike team across: near them, where their shield is down. Aim at a part and they wreck it first." };
        var boarding = !World.Off.Contains(Addition.Boarding);
        if (boarding) updates.Add(() => board.Show(false, Crews.WhyNotBoard(World, Us) is null));

        // Each kind of weapon has its trigger above and what goes with it below.
        var top = Ui.Row(6);
        foreach (var type in Us.Weapons.Select(w => w.Spec.Type).Distinct().Order())
        {
            var (name, key) = type switch { WeaponType.Beam => ("BEAMS", "B"), WeaponType.Pulse => ("PULSE GUNS", "N"), WeaponType.Tractor => ("TRACTOR", "Z"), _ => ("TORPEDOES", "M") };
            var tile = new Tile(name, GunColor, () => ToggleFire(type), key, 30);
            var (on, off) = type == WeaponType.Tractor ? ("PULLING", "TRACTOR") : ($"{name} ON", name);
            updates.Add(() => tile.Show(Us.Firing.Contains(type), World.Find(Us.Target) is Ship or Rock, Us.Firing.Contains(type) ? on : off));
            tile.AccessibilityName = name;
            var pair = Ui.Column(4, tile);
            if (type == WeaponType.Beam) pair.AddChild(setting);
            if (type == WeaponType.Torpedo) pair.AddChild(salvo);
            if (type == WeaponType.Tractor && boarding) pair.AddChild(board);
            top.AddChild(pair);
        }
        if (!boarding) board.QueueFree();
        else if (board.GetParent() is null) top.AddChild(board); // a ship without a tractor beam
        if (Us.Spec.Original is { Torpedoes: { Count: > 1 } kinds })
        {
            var type = new Tile("", GunColor, () => send(new ChooseTorpedo(Us.Id, (Us.TorpedoKind + 1) % kinds.Count)), height: 30) { AccessibilityName = "TORPEDO TYPE", TooltipText = "Load the next kind of torpedo. The tubes are emptied and load again." };
            updates.Add(() => type.Show(false, true, Us.Torpedo!.Name.ToUpperInvariant()));
            salvo.GetParent()?.AddChild(type);
        }

        // One lamp for each weapon, or for each battery on ships with many.
        var batteries = Batteries();
        var lamps = Ui.Grid(batteries.Count > 8 ? 3 : 2, batteries.Select(battery =>
        {
            var lamp = new Lamp(battery.Name);
            updates.Add(() =>
            {
                if (battery.Guns.Count == 1) lamp.Show(Describe(battery.Guns[0]), Shade(World.StateOf(Us, battery.Guns[0])));
                else ShowBattery(lamp, battery.Guns);
            });
            return (Control)lamp;
        }));
        lamps.AddThemeConstantOverride("v_separation", 2);

        // Aiming at a kind of part picks the first one that still works.
        var aim = Ui.Row(5);
        foreach (var (kind, title) in new (SubsystemKind?, string)[] {
            (null, "WHOLE SHIP"), (SubsystemKind.WeaponControl, "GUNS"), (SubsystemKind.Engines, "ENGINES"), (SubsystemKind.Shields, "SHIELDS"), (SubsystemKind.Sensors, "SENSORS") })
        {
            Part? Pick() => TargetShip is not { } them || kind is null ? null
                : kind == SubsystemKind.WeaponControl ? them.Weapons.FirstOrDefault(w => w.Works)
                : them.Subsystems.FirstOrDefault(p => p.Spec.Kind == kind && p.Works);
            bool Aimed() => TargetShip is { } them && (kind is null ? Us.TargetPart is null
                : them.Parts.FirstOrDefault(p => p.Id == Us.TargetPart) is { } part
                    && (part is Weapon ? kind == SubsystemKind.WeaponControl : (part as Subsystem)?.Spec.Kind == kind));
            var tile = new Tile(title, GunColor, () => send(new SetTarget(Us.Id, Us.Target, Pick()?.Id)), height: 40) { TooltipText = "Aim at this part. Needs a scan." };
            tile.AccessibilityName = $"Aim: {title}";
            updates.Add(() => tile.Show(Aimed(), TargetShip is not null && (kind is null || Scanned(Us.Target) && Pick() is not null)));
            aim.AddChild(tile);
        }
        return Ui.Column(7, top, lamps, Ui.Section("Aim at"), aim);
    }

    /// <summary>At most twelve lamps fit. Past eight weapons, those of one kind
    /// that face the same way share one.</summary>
    private List<(string Name, List<Weapon> Guns)> Batteries()
    {
        var all = Us.Weapons.OrderBy(w => w.Spec.Type).ToList();
        if (all.Count <= 8) return [.. all.Select(w => (w.Name, new List<Weapon> { w }))];
        var groups = Group(w => Way(w));
        return groups.Count <= 12 ? groups : Group(w => Way(w) is "Fore" or "Aft" ? Way(w) : "Side");

        List<(string, List<Weapon>)> Group(Func<Weapon, string> way) => [.. all.GroupBy(w => (w.Spec.Type, Way: way(w)))
            .Select(g => (g.Count() == 1 ? g.First().Name : $"{g.Key.Way} {g.Key.Type switch { WeaponType.Beam => "beams", WeaponType.Pulse => "guns", WeaponType.Torpedo => "tubes", _ => "tractors" }}", g.ToList()))];
        static string Way(Weapon w) => Combat.FacingOf(w.Spec.Forward) switch
        {
            Facing.Front => "Fore", Facing.Rear => "Aft", Facing.Left => "Port", Facing.Right => "Stbd", Facing.Top => "Upper", _ => "Lower"
        };
    }

    private void ShowBattery(Lamp lamp, List<Weapon> guns)
    {
        var working = guns.Where(w => w.Works).ToList();
        if (working.Count == 0) { lamp.Show(guns.All(w => w.Gone) ? "LOST" : "OUT", Ui.Alarm); return; }
        var states = working.Select(w => World.StateOf(Us, w)).ToList();
        int firing = states.Count(s => s == WeaponState.Firing), ready = states.Count(s => s == WeaponState.Ready);
        var broken = working.Count < guns.Count ? $" · {guns.Count - working.Count} OUT" : "";
        if (firing > 0) lamp.Show($"{firing} FIRING{broken}", Ui.Current);
        else if (ready > 0) lamp.Show($"{ready} ready{broken}", broken == "" ? Ui.Current : Ui.Twilight);
        else
        {
            // What stops most of them.
            var usual = states.GroupBy(s => s).OrderByDescending(g => g.Count()).First().Key;
            lamp.Show((usual == WeaponState.Charging ? "charging" : Describe(working[states.IndexOf(usual)])) + broken, Shade(usual));
        }
    }

    public void ToggleFire(WeaponType type) => send(Us.Firing.Contains(type) ? new CeaseFire(Us.Id, type) : new OpenFire(Us.Id, type));

    private bool Scanned(string? id) => Us.Contacts.FirstOrDefault(c => c.Id == id)?.Scanned == true;

    /// <summary>What a weapon is doing, or what is stopping it.</summary>
    private string Describe(Weapon weapon)
    {
        var load = weapon.Spec.Type == WeaponType.Torpedo ? $"{weapon.Ready} of {weapon.Ready + weapon.Aboard} ready" : "";
        return World.StateOf(Us, weapon) switch
        {
            WeaponState.Ready => load == "" ? "ready" : load,
            WeaponState.Firing => "FIRING",
            WeaponState.Charging => load == "" ? $"{weapon.Charge * 100:0}%" : $"{weapon.Aboard} left",
            WeaponState.OutOfRange => "too far",
            WeaponState.OutOfArc => "no angle",
            WeaponState.Blocked => "blocked",
            WeaponState.Shielded => "their shield",
            WeaponState.NoTarget => "–",
            WeaponState.NoFireControl => "NO CONTROL",
            WeaponState.NoPower => "NO POWER",
            WeaponState.Empty => "NONE LEFT",
            WeaponState.Gone => "LOST",
            _ => $"OUT · {Healed(weapon)}",
        };
    }

    /// <summary>How far a part that is out has come toward working again.</summary>
    public static string Mending(Part part) => part.Gone ? "· lost" : $"· repair {Healed(part)}";

    private static string Healed(Part part) => part.DisabledAt > 0 ? $"{part.Condition / (part.Strength * part.DisabledAt) * 100:0}%" : "0%";

    private static Color Shade(WeaponState state) => state switch
    {
        WeaponState.Ready or WeaponState.Firing => Ui.Current,
        WeaponState.NoFireControl or WeaponState.NoPower or WeaponState.Empty or WeaponState.Disabled or WeaponState.Destroyed or WeaponState.Gone => Ui.Alarm,
        WeaponState.NoTarget or WeaponState.OutOfArc => Ui.Dim,
        _ => Ui.Twilight,
    };

    // ---- Our ship ----

    private Control OwnShip()
    {
        var picture = new ShieldPicture();
        var shields = new Tile("SHIELDS", ShipColor, ToggleShields, "G", 38);
        var lamps = Ui.Column(2);
        foreach (var (kind, title) in new[] {
            (SubsystemKind.Engines, "Engines"), (SubsystemKind.Shields, "Shield emitter"), (SubsystemKind.Sensors, "Sensors"),
            (SubsystemKind.WeaponControl, "Fire control"), (SubsystemKind.Power, "Power plant"), (SubsystemKind.Repair, "Repair crews") })
        {
            var parts = Us.Subsystems.Where(p => p.Spec.Kind == kind).ToList();
            if (parts.Count == 0) continue;
            var lamp = new Lamp(title);
            updates.Add(() =>
            {
                var working = parts.Count(p => p.Works);
                var worst = parts.MinBy(p => p.Condition / p.Strength)!;
                if (parts.All(p => p.Gone)) lamp.Show("LOST", Ui.Alarm);
                else if (working == 0) lamp.Show($"OUT · {Healed(worst)}", Ui.Alarm);
                else if (working < parts.Count) lamp.Show($"{working} of {parts.Count}", Ui.Twilight);
                else lamp.Show(worst.Condition / worst.Strength is < 0.995 and var c ? $"{c * 100:0}%" : "good", Ui.Current);
            });
            lamps.AddChild(lamp);
        }
        var (hull, crew, morale) = (new Lamp("Hull"), new Lamp("Crew"), new Lamp("Morale"));
        lamps.AddChild(hull);
        if (!World.Off.Contains(Addition.Boarding)) lamps.AddChild(crew); else crew.QueueFree();
        if (!World.Off.Contains(Addition.Morale)) lamps.AddChild(morale); else morale.QueueFree();
        updates.Add(() =>
        {
            picture.Show(Us);
            shields.Show(Us.ShieldsRaised, !Us.Surrendered, Us.ShieldsRaised ? "SHIELDS UP" : "SHIELDS DOWN");
            var left = Us.Hull / Us.Spec.Hull;
            hull.Show($"{left * 100:0}%", left > 0.6 ? Ui.Current : left > 0.3 ? Ui.Twilight : Ui.Alarm);
            if (IsInstanceValid(morale)) morale.Show(Spirit(Us.Morale), Us.Shaken ? Ui.Alarm : Us.Morale < 45 ? Ui.Twilight : Ui.Current);
            var aboard = Us.Boarders.Sum(b => b.People);
            if (IsInstanceValid(crew)) crew.Show(aboard > 0 ? $"{Us.Crew:0} · {aboard:0} BOARDERS" : $"{Us.Crew:0} · {Us.StrikeTeam:0} team", aboard > 0 ? Ui.Alarm : Ui.Current);
        });
        shields.AccessibilityName = "SHIELDS";
        shields.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        var left = Ui.Column(8, picture, shields);
        left.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        var drills = Ui.Row(5);
        foreach (var (drill, title, key) in new[] { (Drill.HardTurn, "HARD TURN", "1"), (Drill.ReinforceShield, "REINFORCE", "2"), (Drill.Overload, "OVERLOAD", "3") })
        {
            var tile = new Tile(title, ShipColor, () => Do(drill), key, 40) { AccessibilityName = title };
            updates.Add(() =>
            {
                var (needs, rest) = (Crews.Of(drill).Needs, Crews.RestLeft(World, Us, drill));
                tile.TooltipText = drill switch { Drill.HardTurn => "Turn much faster for a few seconds", Drill.Overload => "Stronger beams for a few seconds", _ => "Move power from the other shields to the one facing the target" }
                    + $". Takes a {Crews.Rank(needs)} crew; ours is {Crews.Rank(Us.Experience)}.";
                var doing = Crews.Doing(World, Us, drill);
                tile.Show(doing, Crews.Knows(Us, drill) && rest <= 0 && !Us.Surrendered, rest > 0 && !doing ? $"{title} {rest:0}" : title);
            });
            drills.AddChild(tile);
        }
        var ram = new Tile("RAM", ShipColor, Ram, "6", 40) { AccessibilityName = "RAM" };
        updates.Add(() =>
        {
            var ready = !Us.Surrendered && Us.Effect(PowerSystem.Engines) > 0;
            if (World.Find(Us.Target) is Rock rock)
            {
                ram.TooltipText = Us.ShieldsRaised ? $"Shoulder it aside with the forward shield. It would change course by {Rocks.ShoulderPush(Us, rock):0.0} m/s, away from where we stand." : "Lean on it with the engines. With shields up we could throw it aside.";
                ram.Show(Us.Maneuver.Kind == ManeuverKind.Ram, ready, "SHOULDER");
                return;
            }
            var target = World.FindShip(Us.Target) is { Destroyed: false } enemy && enemy.Faction != Us.Faction ? enemy : null;
            ram.TooltipText = target is null ? "Run into an enemy ship. Choose a target first." : Odds(Us, target) + " Press again to turn away.";
            ram.Show(Us.Maneuver.Kind == ManeuverKind.Ram, target is not null && ready, "RAM");
        });
        drills.AddChild(ram);
        return Ui.Column(6, Ui.Row(8, left, lamps), drills);
    }

    /// <summary>A last resort. Pressed again, the ship turns away.</summary>
    public void Ram() => Maneuver(Us.Maneuver.Kind == ManeuverKind.Ram ? ManeuverKind.Evade : ManeuverKind.Ram);

    /// <summary>What ramming would cost, in words.</summary>
    public static string Odds(Ship us, Ship target)
    {
        var cost = Collisions.Cost(us, target, Collisions.RammingSpeed(us, target));
        return $"Ramming them would take {Share(cost.Ours, us)}, and {Share(cost.Theirs, target).Replace("our", "their")}.";
        static string Share(double cost, Ship ship) => cost >= ship.Hull / ship.Spec.Hull ? "all of our hull" : $"about {cost * 100:0}% of our hull";
    }

    /// <summary>What matters about a rock. Its weight and weak side take a scan.</summary>
    private string About(Rock rock)
    {
        var known = !Scanned(rock.Id) ? "Not scanned" : $"{(rock.Mass >= 1e6 ? $"{rock.Mass / 1e6:0}m" : $"{rock.Mass:0}")} tonnes · {rock.Condition / rock.Strength * 100:0}%"
            + (rock.Flaw is null ? "" : rock.ShowsFlawTo(Us.Position) ? "\nWeak side faces us" : "\nWeak side faces away");
        return $"\n{Markers.Fate(World, rock) ?? "Drifting free"}\n{known}";
    }

    /// <summary>Morale in a word.</summary>
    public static string Spirit(double morale) => morale switch { < 15 => "broken", < 30 => "shaken", < 45 => "low", < 75 => "steady", _ => "high" };

    public void Do(Drill drill) => send(new DoDrill(Us.Id, drill));
    public void ToggleBeams() => send(new SetBeams(Us.Id, (BeamSetting)(((int)Us.Beams + 1) % (World.Off.Contains(Addition.Boarding) ? 2 : 3))));

    public void ToggleShields() => send(new SetShields(Us.Id, !Us.ShieldsRaised));

    // ---- Power ----

    private Control Power()
    {
        var scales = Ui.Row(2);
        foreach (var (system, title) in new[] {
            (PowerSystem.Engines, "ENG"), (PowerSystem.Shields, "SHLD"), (PowerSystem.Weapons, "WPN"), (PowerSystem.Sensors, "SENS") })
        {
            var scale = new Scale(title, PowerColor, 0, 125, 25) { CustomMinimumSize = new(34, 110) };
            scale.Chosen += v => send(new SetPower(Us.Id, system, v / 100));
            updates.Add(() => scale.Show(Us.Power[system] * 100, Us.Power[system] * Us.Supply * 100));
            scales.AddChild(scale);
        }
        scales.SizeFlagsVertical = SizeFlags.ExpandFill;
        var battery = new Lamp("Battery");
        updates.Add(() =>
        {
            var left = Us.Spec.Power.Battery > 0 ? Us.Battery / Us.Spec.Power.Battery : 0;
            if (Us.Spec.Original is { Reserve: > 0 } original)
            {
                battery.Show($"{left * 100:0}% · {Us.Reserve / original.Reserve * 100:0}%{(Us.Supply < 0.995 ? " SHORT" : "")}", Us.Supply < 0.995 ? Ui.Alarm : left > 0.3 ? Ui.Current : Ui.Twilight);
                return;
            }
            battery.Show(Us.Supply < 1 ? "EMPTY" : $"{left * 100:0}%", Us.Supply < 1 ? Ui.Alarm : left > 0.3 ? Ui.Current : Ui.Twilight);
        });
        return Ui.Column(6, scales, battery);
    }

    // ---- Target ----

    private string OurPeople(Ship them) => them.Boarders.Where(b => b.From == Us.Id).Sum(b => b.People) is > 0 and var ours ? $", {ours:0} of ours" : "";

    private Control Target(SpaceView space, Action nextTarget)
    {
        var viewer = new Viewer(space, () => World.Find(Us.Target), Us);
        var name = Ui.Strong("", size: 15);
        var facts = Ui.Text("", Ui.Dim, 13);
        var picture = new ShieldPicture { CustomMinimumSize = new(76, 62) };
        updates.Add(() =>
        {
            var thing = World.Find(Us.Target);
            name.Text = thing is null ? "NO TARGET" : Callouts.Name(World, thing.Id).ToUpperInvariant();
            facts.Text = thing is null ? "Press NEXT"
                : $"{Markers.Kilometers(Us.Position.DistanceTo(thing.Position) - thing.Radius)}   {thing.Velocity.Length:0} m/s"
                    + (thing is not Ship them ? "" : them.Faction == Us.Faction ? "\nOurs" : them.Surrendered ? "\nSurrendered" : Scanned(them.Id) ? $"\nHull {them.Hull / them.Spec.Hull * 100:0}%" + (World.Off.Contains(Addition.Boarding) ? "" : $"\nCrew {them.Crew:0}{OurPeople(them)}") : "\nNot scanned") + (thing is Rock rock ? About(rock) : "");
            picture.Visible = thing is not Rock;
            picture.Show(Scanned(Us.Target) ? thing as Ship : null);
        });
        var next = new Tile("NEXT", SensorColor, nextTarget, "⇧⇥", 34) { TooltipText = "Shift+Tab" };
        var scan = new Tile("SCAN", SensorColor, () => send(new Scan(Us.Id, Us.Target ?? "")), "T", 34);
        var hail = new Tile("HAIL", SensorColor, () => drawers.Toggle("HAIL"), "Y", 34);
        updates.Add(() =>
        {
            scan.Show(Us.Scanning is not null, Us.Target is not null, Us.Scanning is null ? "SCAN" : $"SCANNING {Us.ScanProgress * 100:0}%");
            hail.Show(drawers.Shown == "HAIL", TargetShip is not null);
        });
        scan.AccessibilityName = "SCAN";
        var words = Ui.Column(2, name, facts);
        var tiles = Ui.Row(5, next, scan, hail);
        tiles.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        return Ui.Column(5, viewer, Ui.Row(4, words, picture), tiles);
    }
}

/// <summary>A close-up of the target, seen from our side.</summary>
public partial class Viewer : SubViewportContainer
{
    private readonly SpaceView space;
    private readonly Func<ISpaceObject?> target;
    private readonly Ship us;
    private readonly SubViewport screen = new() { HandleInputLocally = false, Msaa3D = Viewport.Msaa.Msaa2X };
    private readonly Camera3D camera = new() { Fov = 35, Near = 0.2f, Far = 20000 };

    public Viewer(SpaceView space, Func<ISpaceObject?> target, Ship us)
    {
        (this.space, this.target, this.us) = (space, target, us);
        Stretch = true;
        CustomMinimumSize = new(0, 96);
        SizeFlagsVertical = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(screen);
        screen.AddChild(camera);
    }

    public override void _Process(double delta)
    {
        var thing = target();
        screen.RenderTargetUpdateMode = thing is null ? SubViewport.UpdateMode.Disabled : SubViewport.UpdateMode.Always;
        Modulate = thing is null ? Colors.Transparent : Colors.White;
        if (thing is null || space.PlaceOf(thing.Id) is not { } at || space.PlaceOf(us.Id) is not { } eye) return;
        var toward = (at - eye).Normalized();
        if (!toward.IsNormalized()) return;
        var up = Mathf.Abs(toward.Y) > 0.98f ? Vector3.Right : Vector3.Up;
        camera.LookAtFromPosition(at - toward * ((float)thing.Radius / SpaceView.MetersPerUnit * 3.6f) + up * 0.6f, at, up);
    }
}
