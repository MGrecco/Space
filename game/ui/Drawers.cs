// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>Panels that slide over the right of the view for what is needed less
/// often: hails, repairs, findings, the log and practice. One is open at a time.</summary>
public partial class Drawers : Control
{
    private static readonly Color Color = new("#a98be8");
    private readonly Session session;
    private readonly Action<ICommand> send;
    private readonly Action<string> takeCommand;
    private readonly List<Action> updates = [];
    private readonly Dictionary<string, Control> panels = [];
    private readonly VBoxContainer log = Ui.Column(3);
    private readonly VBoxContainer tabs = Ui.Column(5);

    private World World => session.World;
    private Ship Us => World.FindShip(Cast.Player)!;
    private Ship? TargetShip => World.FindShip(Us.Target);

    /// <summary>The name of the open drawer, or empty.</summary>
    public string Shown { get; private set; } = "";

    public Drawers(Session session, Action<ICommand> send, Action restart, Action<string> takeCommand)
    {
        (this.session, this.send, this.takeCommand) = (session, send, takeCommand);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(tabs);
        (tabs.AnchorLeft, tabs.AnchorRight) = (1, 1);
        (tabs.OffsetLeft, tabs.OffsetRight, tabs.OffsetTop, tabs.OffsetBottom) = (-104, 0, 0, 200);
        Add("HAIL", "Y", Hails());
        Add("REPAIRS", "U", Repairs());
        Add("FINDINGS", "J", Findings());
        Add("LOG", "P", Ui.Scroll(log));
        Add("PRACTICE", "0", Practice(restart));

        void Add(string name, string key, Control content)
        {
            var tile = new Tile(name, Color, () => Toggle(name), key, 34);
            updates.Add(() => tile.Show(Shown == name));
            tabs.AddChild(tile);
            var station = new Station(name, Color, 430, content) { Visible = false };
            AddChild(station);
            (station.AnchorLeft, station.AnchorRight, station.AnchorBottom) = (1, 1, 1);
            (station.OffsetLeft, station.OffsetRight) = (-544, -112);
            panels[name] = station;
        }
    }

    public void Toggle(string name)
    {
        Shown = Shown == name ? "" : name;
        foreach (var (key, panel) in panels) panel.Visible = key == Shown;
        Refresh();
    }

    public void Refresh()
    {
        foreach (var update in updates) update();
    }

    public void AddToLog(string time, string who, string text, Color color)
    {
        var line = Ui.Row(8, Ui.Inline(Ui.Small(time)), Ui.Inline(Ui.Small(who, color)), Ui.Text(text, size: 13));
        log.AddChild(line);
        log.MoveChild(line, 0); // newest first
        if (log.GetChildCount() > 120) log.GetChild(log.GetChildCount() - 1).QueueFree();
    }

    private Control Hails()
    {
        // General tones that fit any encounter, two to a row.
        var general = Ui.Grid(2, new[] {
            (Gesture.Courtesy, "GREET"), (Gesture.Question, "ASK INTENTIONS"), (Gesture.Request, "ASK FOR HELP"),
            (Gesture.Offer, "OFFER TERMS"), (Gesture.Warning, "WARN"), (Gesture.Demand, "DEMAND SURRENDER") }.Select(option =>
        {
            var (tone, title) = option;
            var tile = new Tile(title, Color, () => send(new Hail(Us.Id, Us.Target ?? "", tone)), height: 44) { SizeFlagsVertical = SizeFlags.Fill };
            updates.Add(() => tile.Show(false, TargetShip is { Destroyed: false, Surrendered: false }));
            return (Control)tile;
        }));

        // What this situation adds, for the ship that is targeted.
        var topics = Ui.Column(6);
        var listed = "";
        updates.Add(() =>
        {
            var now = World.Topics.Where(t => t.Ship == Us.Target && TargetShip is { Destroyed: false } them && them.Faction != Us.Faction).ToList();
            var key = string.Join("|", now.Select(t => t.Id + t.Words));
            if (key == listed) return;
            listed = key;
            Ui.Clear(topics);
            foreach (var topic in now)
            {
                var tile = new Tile(topic.Words.ToUpperInvariant(), Ui.Twilight, () => send(new Hail(Us.Id, topic.Ship, topic.Tone, topic.Id)), height: 40);
                topics.AddChild(tile);
            }
        });
        // A ship on our side takes orders instead.
        var orders = Ui.Column(6, Ui.Text("This ship is ours.", Ui.Dim, 13),
            new Tile("TAKE COMMAND", Ui.Current, () => takeCommand(Us.Target!)), new Tile("FOLLOW US", Color, () => Tell(OrderKind.Approach)), new Tile("HOLD STILL HERE", Color, () => Tell(OrderKind.Hold)));
        void Tell(OrderKind kind) => send(new SetOrder(Us.Target!, new Order(kind, Us.Id, 3000)));
        var column = Ui.Column(8, orders, general, topics);
        updates.Add(() => (orders.Visible, general.Visible) = TargetShip is { Destroyed: false } them && them.Faction == Us.Faction ? (true, false) : (false, true));
        var stance = Ui.Column(5);
        updates.Add(() =>
        {
            Ui.Clear(stance);
            if (TargetShip is not { } them) stance.AddChild(Ui.Text("Target a ship to speak to it.", Ui.Dim, 13));
            else if (them.Faction == Us.Faction) return;
            else if (!them.Stances.TryGetValue(Us.Id, out var view)) stance.AddChild(Ui.Text("They have formed no view of us yet.", Ui.Dim, 13));
            else
            {
                // The escalation ladder: how far we have gone against them.
                stance.AddChild(Ui.Row(4, [.. Ladder.Select(step => { var rung = Ui.Small(step.Words, Comms.EscalationWith(World, them.Id) >= step.Is ? step.Is >= Escalation.Threat ? Ui.Alarm : Ui.Current : Ui.Line); rung.SizeFlagsHorizontal = SizeFlags.ExpandFill; return (Control)rung; })]));
                if (them.Captain is { } captain) stance.AddChild(Ui.Text($"Captain {captain.Name}{(captain.Second is { } second ? $". Second in command: {second.Name}" : "")}", size: 14));
                stance.AddChild(Ui.Meter("Fear of us", "", view.Fear, Ui.Alarm));
                stance.AddChild(Ui.Meter("Trust in us", "", view.Trust, Ui.Current));
                stance.AddChild(Ui.Meter("Their captain's standing", "with their crew", view.Standing, Ui.Twilight));
                if (Us.Contacts.Any(c => c.Id == them.Id && c.Scanned)) stance.AddChild(Ui.Meter("Their crew's morale", Deck.Spirit(them.Morale), them.Morale, Ui.Twilight));
            }
        });
        var surrender = new Tile("SURRENDER OUR SHIP", Ui.Alarm, () => send(new Surrender(Us.Id)), height: 38) { SizeFlagsVertical = SizeFlags.ShrinkEnd, TooltipText = "Possible only with no working weapons and no shields" };
        updates.Add(() => surrender.Show(Us.Surrendered, !Us.CanFight && !Us.CanShield && !Us.Surrendered));
        stance.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(stance);
        column.AddChild(surrender);
        return column;
    }

    private static readonly (Escalation Is, string Words)[] Ladder = [(Escalation.Talk, "TALK"), (Escalation.ShieldsUp, "SHIELDS UP"), (Escalation.Threat, "THREAT"), (Escalation.Force, "FORCE")];

    private Control Repairs()
    {
        var original = Us.Spec.Original is not null;
        var column = Ui.Column(4, Ui.Text($"{Us.Spec.Repair.Teams} crews{(original ? ". They take parts in the order they were damaged. Press a part to repair it first. A destroyed part is beyond repair."
            : ", one part each. Press a part to repair it first. A destroyed part can be patched up, slowly; the hull cannot.")}", Ui.Dim, 13));
        if (original)
        {
            var hull = new Tile("Hull", Color, () => send(new SetRepairs(Us.Id, ["hull", .. Us.RepairsFirst.Where(id => id != "hull")])), height: 24) { AccessibilityName = "Repair Hull" };
            var left = new Lamp("");
            updates.Add(() =>
            {
                hull.Show(Us.RepairsFirst.FirstOrDefault() == "hull");
                var share = Us.Hull / Us.Spec.Hull;
                left.Show($"{share * 100:0}%", share > 0.6 ? Ui.Current : share > 0.3 ? Ui.Twilight : Ui.Alarm);
            });
            column.AddChild(Ui.Row(8, hull, left));
        }
        foreach (var part in Us.Parts)
        {
            var tile = new Tile(part.Name, Color, () => send(new SetRepairs(Us.Id, [part.Id, .. Us.RepairsFirst.Where(id => id != part.Id)])), height: 24);
            tile.AccessibilityName = $"Repair {part.Name}";
            var lamp = new Lamp("");
            updates.Add(() =>
            {
                tile.Show(Us.RepairsFirst.FirstOrDefault() == part.Id, !part.Gone, part.Name);
                var share = part.Condition / part.Strength;
                lamp.Show(part.Works ? $"{share * 100:0}%{(part.Wrecked ? " patched" : "")}" : part.Gone ? "LOST WITH ITS SECTION" : original && part.Destroyed ? "DESTROYED" : $"{(part.Destroyed ? "DESTROYED" : "OUT")} {Deck.Mending(part)}",
                    !part.Works ? Ui.Alarm : share > 0.8 ? Ui.Current : Ui.Twilight);
            });
            column.AddChild(Ui.Row(8, tile, lamp));
        }
        return Ui.Scroll(column);
    }

    private Control Findings()
    {
        var text = Ui.Text("", size: 14);
        updates.Add(() => text.Text = Describe());
        return Ui.Scroll(text);
    }

    private string Describe()
    {
        var contact = Us.Contacts.FirstOrDefault(c => c.Id == Us.Target);
        if (contact is null) return "Choose a target and scan it.";
        if (!contact.Scanned) return $"{Callouts.Name(World, contact.Id)} has not been scanned. {(World.Find(contact.Id) is { } thing && Sensors.ScanReach(Us, thing) is var reach && reach < Us.Spec.Sensors.ScanRange ? "It gives nothing away from afar: a scan needs us within" : "Scans reach")} {Markers.Kilometers(World.Find(contact.Id) is { } it ? Sensors.ScanReach(Us, it) : Us.Spec.Sensors.ScanRange)}.";
        if (TargetShip is not { } ship) return contact.Findings;
        var parts = ship.Parts.Select(p => $"{p.Name}: {(p.Destroyed ? "destroyed" : !p.Works ? "out" : $"{p.Condition / p.Strength * 100:0}%")}");
        return $"{ship.Spec.Name}{(ship.Spec.Class == "" ? "" : $", {ship.Spec.Class}")}. Top speed {ship.Spec.Engines?.MaxSpeed ?? 0:0} m/s.{(World.Off.Contains(Addition.Boarding) ? "" : $"\nCrew {ship.Crew:0}, {Crews.Rank(ship.Experience)}; {Crews.Defenders(ship):0} can bear arms. Morale: {Deck.Spirit(ship.Morale)}.")}{(ship.Faction == Us.Faction || ship.Destroyed ? "" : $"\n{Deck.Odds(Us, ship)}")}\n\n{string.Join("\n", parts)}";
    }

    /// <summary>Tells the other ship what to do, for trying things out.</summary>
    private Control Practice(Action restart)
    {
        var column = Ui.Column(6, Ui.Text("Give the other ship an order:", Ui.Dim, 13));
        foreach (var (kind, title, distance) in new[] {
            (OrderKind.Hold, "HOLD STILL", 0), (OrderKind.Approach, "APPROACH US", 7000), (OrderKind.Orbit, "ORBIT US", 6000),
            (OrderKind.Attack, "ATTACK US", 0), (OrderKind.Flee, "FLEE", 0) })
        {
            var tile = new Tile(title, Color, () => send(new SetOrder(Sandbox.Other, new Order(kind, Us.Id, distance))), height: 30);
            updates.Add(() => tile.Show(World.FindShip(Sandbox.Other)?.Order?.Kind == kind));
            column.AddChild(tile);
        }
        var tow = new Tile("LET US TOW THEM", Color, () => send(new AcceptTow(Sandbox.Other, World.FindShip(Sandbox.Other)?.TowedBy is null ? Us.Id : null)), height: 30) { TooltipText = "Our tractor beam is welcome and is no attack" };
        updates.Add(() => tow.Show(World.FindShip(Sandbox.Other)?.TowedBy is not null, Us.Id != Sandbox.Other));
        column.AddChild(tow);
        var rocks = new Tile("SEND A FRAGMENT", Color, () => { foreach (var command in Sandbox.Rocks()) send(command); }, height: 30) { TooltipText = "A great rock on its way to Orr, and a small one beside it. Tow, shoulder, throw or break them" };
        updates.Add(() => rocks.Show(World.Rocks.Count > 0, World.Rocks.Count == 0));
        column.AddChild(rocks);
        column.AddChild(Ui.Text("Their captain (starts again):", Ui.Dim, 13));
        column.AddChild(Ui.Grid(2, Sandbox.Captains.Select(c => (Id: c.Key, Title: c.Value.Captain.Name.ToUpperInvariant(), c.Value.Is)).Append(("any", "WHOEVER COMES", "a surprise")).Select(option =>
        {
            var (id, title, manner) = option;
            var tile = new Tile(title, Ui.Twilight, () => { Sandbox.TheirCaptain = id; restart(); }, height: 30) { SizeFlagsVertical = SizeFlags.Fill, TooltipText = char.ToUpperInvariant(manner[0]) + manner[1..], AccessibilityName = $"Captain {id}" };
            updates.Add(() => tile.Show(Sandbox.TheirCaptain == id));
            return (Control)tile;
        })));
        // Any ship that is installed can be flown, or fought.
        var ships = ShipPackage.List(ShipLoader.Folders());
        foreach (var (words, color, now, choose) in new (string, Color, Func<string>, Action<string>)[] {
            ("Fly a ship (starts again):", Ui.Current, () => Sandbox.PlayerShip, id => Sandbox.PlayerShip = id),
            ("Face a ship (starts again):", Ui.Twilight, () => Sandbox.OtherShip, id => Sandbox.OtherShip = id) })
        {
            column.AddChild(Ui.Text(words, Ui.Dim, 13));
            column.AddChild(Ui.Grid(ships.Count > 8 ? 3 : 2, ships.Select(id =>
            {
                var tile = new Tile(id.Replace('-', ' ').ToUpperInvariant(), color, () => { choose(id); restart(); }, height: 30) { SizeFlagsVertical = SizeFlags.Fill };
                tile.AccessibilityName = $"{(color == Ui.Current ? "Fly" : "Face")} {id}";
                updates.Add(() => tile.Show(now() == id));
                return (Control)tile;
            })));
        }
        if (ShipLoader.OriginalShips.Any()) column.AddChild(Originals(restart));
        return Ui.Scroll(column);
    }

    private const int MostShown = 10;

    /// <summary>Ships of the original game. There can be hundreds, so they are found by
    /// typing part of a name.</summary>
    private static Control Originals(Action restart)
    {
        var ships = ShipLoader.OriginalShips.ToList();
        var found = Ui.Column(4);
        var search = new LineEdit { PlaceholderText = $"Find one of {ships.Count} by name", CustomMinimumSize = new(0, 32), AccessibilityName = "Find a ship" };
        search.TextChanged += List;
        search.TextSubmitted += _ => search.ReleaseFocus();
        List("");
        return Ui.Column(6, Ui.Text("Ships of the original game, with their true numbers:", Ui.Dim, 13), search, found);

        void List(string words)
        {
            Ui.Clear(found);
            var fits = ships.Where(id => id[(id.IndexOf(':') + 1)..].Contains(words.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var id in fits.Take(MostShown))
            {
                var fly = new Tile("FLY", Ui.Current, () => { Sandbox.PlayerShip = id; restart(); }, height: 28) { AccessibilityName = $"Fly {id}" };
                var face = new Tile("FACE", Ui.Twilight, () => { Sandbox.OtherShip = id; restart(); }, height: 28) { AccessibilityName = $"Face {id}" };
                fly.Show(Sandbox.PlayerShip == id);
                face.Show(Sandbox.OtherShip == id);
                foreach (var tile in new[] { fly, face }) (tile.SizeFlagsHorizontal, tile.CustomMinimumSize) = (SizeFlags.ShrinkEnd, new(70, 28));
                var name = Ui.Inline(Ui.Small(id[(id.IndexOf(':') + 1)..], Ui.Ink));
                name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                found.AddChild(Ui.Row(6, name, fly, face));
            }
            if (fits.Count > MostShown) found.AddChild(Ui.Small($"and {fits.Count - MostShown} more"));
        }
    }
}
