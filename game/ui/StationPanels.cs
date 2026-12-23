// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>
/// The bottom of the screen: our ship on the left, the stations in the middle,
/// the target on the right. Panels are built once and updated in place.
/// </summary>
public partial class StationPanels : Control
{
    public const float Height = 262, SideWidth = 340;

    private readonly Session session;
    private readonly Action<ICommand> send;
    private readonly List<Action> updates = [];
    private readonly TabContainer stations = new();
    private readonly VBoxContainer log = Ui.Column(3);
    private double distance; // for maneuvers; 0 means the usual one
    private Vec3 heading;
    private double speed;

    private World World => session.World;
    private Ship Us => World.FindShip(Sandbox.Player)!;
    private Ship? TargetShip => World.FindShip(Us.Target);

    public StationPanels(Session session, Action<ICommand> send)
    {
        (this.session, this.send) = (session, send);
        heading = Us.Bow;
        MouseFilter = MouseFilterEnum.Ignore;

        var row = Ui.Row(8, Side(OwnShip()), stations, Side(Target()));
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(row);
        stations.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        stations.AddThemeStyleboxOverride("panel", Ui.Box(new Color(Ui.Hull, 0.88f), Ui.Line));
        Add("Helm", Helm());
        Add("Tactical", Tactical());
        Add("Science", Science());
        Add("Engineering", Engineering());
        Add("Communications", Communications());
        Add("Log", Ui.Scroll(log));
        Add("Practice", Practice());
        Refresh();

        static Control Side(Control content)
        {
            var panel = Ui.Panel(content, opacity: 0.88f);
            panel.CustomMinimumSize = new(SideWidth, 0);
            panel.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            return panel;
        }
        void Add(string name, Control content)
        {
            content.Name = name;
            stations.AddChild(content);
        }
    }

    public void Open(int station) => stations.CurrentTab = Math.Clamp(station, 0, stations.GetTabCount() - 1);

    public void Refresh()
    {
        foreach (var update in updates) update();
    }

    public void AddToLog(string time, string who, string text, Color color)
    {
        var line = Ui.Row(10, Ui.Inline(Ui.Small(time)), Ui.Inline(Ui.Small(who, color)), Ui.Text(text, size: 14));
        log.AddChild(line);
        log.MoveChild(line, 0); // newest first
        if (log.GetChildCount() > 120) log.GetChild(log.GetChildCount() - 1).QueueFree();
    }

    // ---- The two ends ----

    private Control OwnShip()
    {
        var picture = new ShieldPicture();
        var name = Ui.Strong(Us.Spec.Name);
        var facts = Ui.Text("", Ui.Dim, 14);
        updates.Add(() =>
        {
            picture.Show(Us);
            facts.Text = $"Speed {Us.Velocity.Length:0} m/s\nHeading {Bearing(Us.Bow)}\nBattery {Share(Us.Battery, Us.Spec.Power.Battery)}\n"
                + (Us.Supply < 1 ? $"Power short: {Us.Supply * 100:0}%" : "Power steady")
                + $"\nShields {(Us.ShieldsRaised ? "up" : "down")}\nHull {Share(Us.Hull, Us.Spec.Hull)}";
        });
        return Ui.Column(6, name, Ui.Small(Us.Spec.Class), Ui.Row(12, picture, facts));
    }

    private Control Target()
    {
        var picture = new ShieldPicture();
        var name = Ui.Strong("");
        var kind = Ui.Small("");
        var facts = Ui.Text("", Ui.Dim, 14);
        updates.Add(() =>
        {
            var thing = World.Find(Us.Target);
            var scanned = Us.Contacts.FirstOrDefault(c => c.Id == Us.Target)?.Scanned == true;
            picture.Visible = scanned && thing is Ship;
            picture.Show(thing as Ship);
            name.Text = thing is null ? "No target" : Callouts.Name(World, thing.Id);
            if (thing is null)
            {
                kind.Text = "";
                facts.Text = "Click a contact in the view, or press Tab.";
                return;
            }
            kind.Text = thing is Ship ship ? ship.Spec.Class + (ship.Surrendered ? " · surrendered" : "") : "Object";
            facts.Text = $"{Markers.Kilometers(Us.Position.DistanceTo(thing.Position) - thing.Radius)}\n{thing.Velocity.Length:0} m/s\n"
                + $"Bearing {Bearing(thing.Position - Us.Position)}" + (thing is Ship && !scanned ? "\nScan it to see its shields, hull and parts." : "");
        });
        return Ui.Column(6, name, kind, Ui.Row(12, picture, facts));
    }

    // ---- Stations ----

    private Control Helm()
    {
        var orders = Ui.Inline(Ui.Text("", Ui.Current, 15));
        updates.Add(() => orders.Text = "Now: " + Describe(Us.Maneuver));

        var speeds = Ui.Row(6, Word("Speed"));
        foreach (var share in new[] { 0.0, 0.25, 0.5, 0.75, 1 })
            speeds.AddChild(Ui.Plain($"{share * 100:0}%", () => Course(CurrentHeading(), share)));
        speeds.AddChild(Ui.Plain("Full stop", () => send(new SetManeuver(Us.Id, ManeuverKind.FullStop))));

        var turns = Ui.Row(6, Word("Turn"),
            Ui.Plain("Port 45°", () => Turn(45, 0)), Ui.Plain("Starboard 45°", () => Turn(-45, 0)), Ui.Plain("Come about", () => Turn(180, 0)),
            Ui.Plain("Climb 30°", () => Turn(0, 30)), Ui.Plain("Dive 30°", () => Turn(0, -30)), Ui.Plain("Level off", () => Turn(0, 0, level: true)));

        var pick = new OptionButton();
        foreach (var km in new[] { 0, 2, 5, 10, 20 }) pick.AddItem(km == 0 ? "Usual distance" : $"{km} km");
        pick.ItemSelected += i => distance = new[] { 0, 2000, 5000, 10000, 20000 }[i];
        var maneuvers = Ui.Row(6, Word("Target"));
        foreach (var (kind, label) in new[] {
            (ManeuverKind.Intercept, "Intercept"), (ManeuverKind.Follow, "Follow"), (ManeuverKind.KeepDistance, "Keep distance"),
            (ManeuverKind.Orbit, "Orbit"), (ManeuverKind.Skirmish, "Skirmish"), (ManeuverKind.Evade, "Evade") })
        {
            var button = Ui.Plain(label, () => send(new SetManeuver(Us.Id, kind, Us.Target, distance)));
            updates.Add(() => button.Disabled = Us.Target is null);
            maneuvers.AddChild(button);
        }
        maneuvers.AddChild(pick);
        return Ui.Column(9, orders, speeds, turns, maneuvers,
            Ui.Text("Right-click in the view to turn toward that point. Or fly by hand: W and S pitch, A and D turn, Q and E roll, R and F change speed.", Ui.Dim, 13));
    }

    /// <summary>Sets a course and remembers it, so that turns add up.</summary>
    public void Course(Vec3 direction, double share)
    {
        (heading, speed) = (direction.Direction(Vec3.Ahead), share);
        send(new SetCourse(Us.Id, heading, speed));
    }

    public double SpeedOrdered => Us.Maneuver.Kind is ManeuverKind.Course or ManeuverKind.Helm ? Us.Maneuver.Speed
        : Us.Spec.Engines is { } e ? Math.Clamp(Us.Velocity.Length / e.MaxSpeed, 0, 1) : 0;

    private Vec3 CurrentHeading() => Us.Maneuver.Kind == ManeuverKind.Course ? heading : Us.Bow;

    private void Turn(double port, double climb, bool level = false)
    {
        var from = CurrentHeading();
        var flat = Math.Sqrt(from.X * from.X + from.Z * from.Z);
        var yaw = Exact.Atan2(-from.X, -from.Z) + Exact.Radians(port);
        var pitch = level ? 0 : Math.Clamp(Exact.Atan2(from.Y, flat) + Exact.Radians(climb), -1.4, 1.4);
        Course(new(-Exact.Sin(yaw) * Exact.Cos(pitch), Exact.Sin(pitch), -Exact.Cos(yaw) * Exact.Cos(pitch)), SpeedOrdered);
    }

    private Control Tactical()
    {
        var shields = Ui.Plain("", () => send(new SetShields(Us.Id, !Us.ShieldsRaised)));
        var part = new OptionButton { CustomMinimumSize = new(190, 0) };
        var listed = "";
        part.ItemSelected += i => send(new SetTarget(Us.Id, Us.Target, i == 0 ? null : part.GetItemMetadata((int)i).AsString()));
        updates.Add(() =>
        {
            shields.Text = Us.ShieldsRaised ? "Lower shields" : "Raise shields";
            // Parts can be picked out only after a scan.
            var known = TargetShip is { } t && Us.Contacts.First(c => c.Id == t.Id).Scanned ? t : null;
            part.Disabled = known is null;
            var now = known?.Id ?? "";
            if (now == listed && part.ItemCount > 0) return;
            listed = now;
            part.Clear();
            part.AddItem(known is null ? "Aim: the whole ship" : "Aim: anywhere");
            foreach (var p in known?.Parts ?? [])
            {
                part.AddItem($"Aim: {p.Name}");
                part.SetItemMetadata(part.ItemCount - 1, p.Id);
            }
        });
        var actions = Ui.Row(6, shields);
        foreach (var type in Us.Weapons.Select(w => w.Spec.Type).Distinct())
        {
            var name = type switch { WeaponType.Beam => "beams", WeaponType.Pulse => "pulse guns", _ => "torpedoes at will" };
            var button = Ui.Plain("", () => send(Us.Firing.Contains(type) ? new CeaseFire(Us.Id, type) : new OpenFire(Us.Id, type)));
            updates.Add(() =>
            {
                var on = Us.Firing.Contains(type);
                button.Text = on ? $"Cease {name}" : $"Fire {name}";
                button.Disabled = TargetShip is null;
                button.AddThemeColorOverride("font_color", on ? Ui.Alarm : Ui.Ink);
            });
            actions.AddChild(button);
        }
        var launch = Ui.Plain("Launch one salvo", () => send(new Launch(Us.Id)));
        updates.Add(() => launch.Disabled = TargetShip is null);
        actions.AddChild(launch);
        actions.AddChild(part);

        var weapons = Ui.Column(5, Ui.Section("Weapons"));
        foreach (var weapon in Us.Weapons)
        {
            var state = Ui.Text("", size: 14);
            state.AutowrapMode = TextServer.AutowrapMode.Off;
            updates.Add(() =>
            {
                state.Text = $"{weapon.Name}: " + (weapon.Destroyed ? "destroyed" : !weapon.Works ? "out of action"
                    : weapon.FiringAt is not null ? "firing"
                    : weapon.Spec.Type == WeaponType.Torpedo ? $"{weapon.Ready} ready, {weapon.Aboard} in store"
                    : weapon.Charge >= 1 ? "charged" : $"charging {weapon.Charge * 100:0}%");
                state.AddThemeColorOverride("font_color", weapon.Works ? Ui.Ink : Ui.Alarm);
            });
            weapons.AddChild(state);
        }
        return Ui.Column(9, actions, Ui.Row(24, Power(), weapons));
    }

    private Control Power()
    {
        var rows = Ui.Column(5, Ui.Section("Power"));
        foreach (var system in Enum.GetValues<PowerSystem>())
        {
            var bar = Bar(125);
            var value = Fixed(Ui.Small(""), 44);
            updates.Add(() =>
            {
                bar.Value = Us.Power[system] * 100;
                value.Text = $"{Us.Power[system] * 100:0}%";
            });
            var less = Ui.Plain("−", () => send(new SetPower(Us.Id, system, Us.Power[system] - 0.25)));
            var more = Ui.Plain("+", () => send(new SetPower(Us.Id, system, Us.Power[system] + 0.25)));
            less.AccessibilityName = $"Less power to {system.ToString().ToLowerInvariant()}";
            more.AccessibilityName = $"More power to {system.ToString().ToLowerInvariant()}";
            foreach (var b in new[] { less, more }) foreach (var style in new[] { "normal", "hover", "pressed", "disabled", "focus" })
                b.AddThemeStyleboxOverride(style, Ui.Box(style == "hover" ? Ui.Line : Ui.Abyss, Ui.Line, 9, 0));
            rows.AddChild(Ui.Row(8, Fixed(Ui.Text(system.ToString(), size: 14), 74), less, bar, more, value));
        }
        return rows;
    }

    private Control Science()
    {
        var progress = Bar(100);
        var state = Ui.Inline(Ui.Text("", Ui.Dim, 14));
        var scan = Ui.Plain("Scan target", () => send(new Scan(Us.Id, Us.Target ?? "")));
        updates.Add(() =>
        {
            scan.Disabled = Us.Target is null || Us.Scanning is not null;
            progress.Value = Us.ScanProgress * 100;
            state.Text = Us.Scanning is { } id ? $"Scanning {Callouts.Name(World, id)}" : $"Scans reach {Markers.Kilometers(Us.Spec.Sensors.ScanRange)}";
        });
        var contacts = Ui.Column(5);
        var findings = Ui.Text("", size: 14);
        var shown = "";
        updates.Add(() =>
        {
            var now = string.Join(",", Us.Contacts.Where(c => c.InRange).Select(c => c.Id));
            if (now != shown || contacts.GetChildCount() == 0)
            {
                shown = now;
                Ui.Clear(contacts);
                contacts.AddChild(Ui.Section("Contacts"));
                foreach (var c in Us.Contacts.Where(c => c.InRange))
                    contacts.AddChild(Ui.Plain(Callouts.Name(World, c.Id), () => send(new SetTarget(Us.Id, c.Id))));
            }
            findings.Text = Findings();
        });
        contacts.CustomMinimumSize = new(170, 0);
        contacts.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        return Ui.Row(20, Ui.Scroll(contacts), Ui.Column(8, Ui.Row(12, scan, state), progress, Ui.Scroll(findings)));
    }

    private string Findings()
    {
        var contact = Us.Contacts.FirstOrDefault(c => c.Id == Us.Target);
        if (contact is null) return "Choose a contact to scan.";
        if (!contact.Scanned) return "Not scanned yet.";
        if (TargetShip is not { } ship) return contact.Findings;
        var broken = ship.Parts.Where(p => !p.Works).Select(p => p.Name + (p.Destroyed ? " (destroyed)" : " (out)")).ToList();
        return $"{ship.Spec.Name}, {ship.Spec.Class}. Weapons: {string.Join(", ", ship.Weapons.Select(w => w.Name))}. "
            + $"Top speed {ship.Spec.Engines?.MaxSpeed ?? 0:0} m/s. Damaged: {(broken.Count == 0 ? "nothing" : string.Join(", ", broken))}.";
    }

    private Control Engineering()
    {
        var grid = Ui.Grid(3, Us.Parts.Select(part =>
        {
            var bar = Bar(100);
            var first = Ui.Plain("First", () => send(new SetRepairs(Us.Id, [part.Id, .. Us.RepairsFirst.Where(id => id != part.Id)])));
            first.AccessibilityName = $"Repair {part.Name} first";
            first.AddThemeFontSizeOverride("font_size", 12);
            var name = Fixed(Ui.Text(part.Name, size: 14), 110);
            updates.Add(() =>
            {
                var share = (float)(part.Condition / part.Strength);
                bar.Value = share * 100;
                bar.Modulate = ShieldPicture.Health(share);
                name.AddThemeColorOverride("font_color", part.Works ? Ui.Ink : Ui.Alarm);
                first.Disabled = part.Destroyed;
                first.Text = part.Destroyed ? "Lost" : Us.RepairsFirst.FirstOrDefault() == part.Id ? "First ✓" : "First";
            });
            return (Control)Ui.Row(6, name, bar, first);
        }));
        var teams = Us.Spec.Repair.Teams;
        return Ui.Column(8, Ui.Text($"{teams} repair teams, one part each. Parts below half strength stop working; destroyed parts and the hull cannot be repaired in flight.", Ui.Dim, 13), Ui.Scroll(grid));
    }

    private Control Communications()
    {
        var hails = Ui.Row(6);
        foreach (var (tone, label) in new[] {
            (Gesture.Courtesy, "Greet them"), (Gesture.Question, "Ask their purpose"), (Gesture.Claim, "Assert our claim"),
            (Gesture.Offer, "Offer terms"), (Gesture.Warning, "Warn them off") })
        {
            var button = Ui.Plain(label, () => send(new Hail(Us.Id, Us.Target ?? "", tone)));
            updates.Add(() => button.Disabled = TargetShip is null);
            hails.AddChild(button);
        }
        var stance = Ui.Column(6);
        updates.Add(() =>
        {
            Ui.Clear(stance);
            if (TargetShip is not { } them || !them.Stances.TryGetValue(Us.Id, out var view))
            {
                stance.AddChild(Ui.Text(TargetShip is null ? "Target a ship to speak to it." : "They have formed no view of us yet.", Ui.Dim, 14));
                return;
            }
            stance.AddChild(Ui.Meter("Fear of us", "", view.Fear, Ui.Alarm));
            stance.AddChild(Ui.Meter("Trust in us", "", view.Trust, Ui.Current));
            stance.AddChild(Ui.Meter("Their captain's standing", "with their own crew", view.Standing, Ui.Twilight));
        });
        var surrender = Ui.Plain("Surrender", () => send(new Surrender(Us.Id)));
        updates.Add(() =>
        {
            surrender.Disabled = Us.CanFight || Us.CanShield || Us.Surrendered;
            surrender.TooltipText = "Possible only with no working weapons and no shields";
        });
        var end = Ui.Row(12, surrender, Ui.Text("Surrender is possible only with no working weapons and no shields.", Ui.Dim, 13));
        return Ui.Column(12, hails, stance, end);
    }

    /// <summary>Tells the other ship what to do, for trying things out.</summary>
    private Control Practice()
    {
        var now = Ui.Inline(Ui.Text("", Ui.Current, 15));
        updates.Add(() => now.Text = $"The Gilded Oath's order: {World.FindShip(Sandbox.Other)?.Order?.Kind.ToString() ?? "none"}");
        var row = Ui.Row(6);
        foreach (var (kind, label, distance) in new[] {
            (OrderKind.Hold, "Hold still", 0), (OrderKind.Approach, "Approach us", 7000), (OrderKind.Orbit, "Orbit us", 6000),
            (OrderKind.Attack, "Attack us", 0), (OrderKind.Flee, "Flee", 0) })
            row.AddChild(Ui.Plain(label, () => send(new SetOrder(Sandbox.Other, new Order(kind, Us.Id, distance)))));
        return Ui.Column(10, now, row, Ui.Text("This tab is only for practice. Missions will give ships their orders from milestone 5.", Ui.Dim, 13));
    }

    // ---- Small helpers ----

    private static Label Word(string text) => Fixed(Ui.Text(text, Ui.Dim, 14), 52);

    private static Label Fixed(Label label, float width)
    {
        label.AutowrapMode = TextServer.AutowrapMode.Off;
        label.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        label.CustomMinimumSize = new(width, 0);
        label.ClipText = true;
        return label;
    }

    private static ProgressBar Bar(double most)
    {
        var bar = new ProgressBar { MaxValue = most, ShowPercentage = false, CustomMinimumSize = new(60, 8), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = Ui.Line });
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Ui.Current });
        return bar;
    }

    private static string Share(double value, double most) => most > 0 ? $"{value / most * 100:0}%" : "none";

    private static string Bearing(Vec3 d)
    {
        var turn = (Exact.Degrees(Exact.Atan2(d.X, -d.Z)) + 360) % 360;
        var climb = Exact.Degrees(Exact.Atan2(d.Y, Math.Sqrt(d.X * d.X + d.Z * d.Z)));
        return $"{turn:000}° {(climb < -0.5 ? "−" : "+")}{Math.Abs(climb):00}°";
    }

    private string Describe(Maneuver m) => m.Kind switch
    {
        ManeuverKind.FullStop => "full stop",
        ManeuverKind.Course => $"course {Bearing(m.Heading)} at {m.Speed * 100:0}%",
        ManeuverKind.Helm => $"by hand at {m.Speed * 100:0}%",
        ManeuverKind.KeepDistance => $"keeping our distance from {Callouts.Name(World, m.Target)}",
        ManeuverKind.Skirmish => $"skirmishing with {Callouts.Name(World, m.Target)}",
        ManeuverKind.Evade => $"evading {Callouts.Name(World, m.Target)}",
        _ => $"{m.Kind.ToString().ToLowerInvariant()} {Callouts.Name(World, m.Target)}",
    };
}
