// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>Turns what happens in the simulation into what the crew says.</summary>
public static class Callouts
{
    /// <summary>What an officer says about an event, or null if no one would.</summary>
    public static (string Who, string Text, Color Color)? For(World w, SimEvent e)
    {
        var ours = e.Ship == Cast.Player;
        var ship = Name(w, e.Ship);
        var other = Name(w, e.Other);
        var part = PartName(w, e.Ship, e.Detail);
        return e.Kind switch
        {
            EventKind.Refused when ours => Say("Vance", $"We can't do that, Captain: {e.Detail}."),
            EventKind.Detected when ours => Say("Calder", $"Contact: {other}."),
            EventKind.LostContact when ours => Say("Calder", $"We've lost contact with {other}."),
            EventKind.ScanStarted when ours => Say("Ilsk", $"Scanning {other}."),
            EventKind.ScanCompleted when ours => Say("Ilsk", w.BodyById(e.Other) is { } body ? body.Findings : $"Scan of {other} complete."),
            EventKind.ScanBroken when ours => Say("Ilsk", $"We've lost the scan of {other}."),
            EventKind.Hailed when ours && Words(w, e.Detail) is { } words => Say("You", words, Ui.Ink),
            EventKind.Replied => Reply(w, e.Detail) is { } reply && !reply.StartsWith('(') ? Say("You", reply, Ui.Ink) : null,
            EventKind.CrewOrdered => Say("You", Words(w, e.Detail) ?? "", Ui.Ink),
            EventKind.Said => Say(e.Other!, e.Detail!, e.Amount > 0 ? Ui.Alarm : IsStranger(w, e.Other!) ? Ui.Twilight : Ui.Current),
            EventKind.Reported => Say(e.Other!, $"Report: {e.Detail}. It's under MISSION."),
            EventKind.ObjectiveChanged => Say("Objective", $"{(e.Other == "Open" ? "New" : e.Other)}: {e.Detail}.", e.Other == "Failed" ? Ui.Alarm : Ui.Ink),
            EventKind.HoldRaised => Say(e.Other!, e.Detail!, Ui.Alarm),
            EventKind.HoldAnswered => Say("You", e.Detail!, Ui.Ink),
            EventKind.Hailed when ours => Say("Desmet", $"Message sent to {other}."),
            EventKind.Hailed when e.Other == Cast.Player => Say("Desmet", $"{ship} is hailing us."),
            EventKind.Answered when HasSpoken(w, e) => null,
            EventKind.Answered when e.Other == Cast.Player => Say(ship, e.Detail switch
            {
                "Accepted" => "Agrees.", "Refused" => "Refuses.", _ => "Acknowledges."
            }, Ui.Twilight),
            EventKind.ShieldDown when ours => Say("Calder", $"{Side(e.Detail)} shield is down!", Ui.Alarm),
            EventKind.ShieldDown => Say("Calder", $"Their {Side(e.Detail).ToLowerInvariant()} shield is down."),
            EventKind.PartDisabled when ours => Say("Oduya", $"{part} is out. We're on it.", Ui.Alarm),
            EventKind.PartDisabled => Say("Calder", $"Their {part.ToLowerInvariant()} is out."),
            EventKind.PartDestroyed when ours => Say("Oduya", $"The {part.ToLowerInvariant()} is destroyed. We'll try to patch it up.", Ui.Alarm),
            EventKind.PartDestroyed => Say("Calder", $"Their {part.ToLowerInvariant()} is destroyed."),
            EventKind.SectionLost when ours => Say("Oduya", $"The {SectionName(w, e)} has broken away!", Ui.Alarm),
            EventKind.SectionLost => Say("Calder", $"Their {SectionName(w, e)} is breaking away."),
            EventKind.PartRepaired when ours => Say("Oduya", $"{part} is working again."),
            EventKind.PowerShort when ours => Say("Oduya", "The battery is empty. We're short of power.", Ui.Alarm),
            EventKind.BrokeOff => Say("Vance", $"{ship} is breaking off."),
            EventKind.Escaped => Say("Vance", $"{ship} has got away."),
            EventKind.Surrendered when ours => Say("Vance", "We have surrendered.", Ui.Alarm),
            EventKind.Surrendered => Say(w.FindShip(e.Ship)?.Captain?.Name ?? "Vance", LastWords(w.FindShip(e.Ship)?.Captain, ship), Ui.Twilight),
            EventKind.Wavering => Say("Ilsk", $"{Captain(w, e.Ship)} is losing heart. They may be close to giving up."),
            EventKind.Shaken when ours => Say("Vance", "The crew is shaken, Captain. We need something to go right.", Ui.Alarm),
            EventKind.Shaken => Say("Ilsk", $"The crew of {ship} is losing heart."),
            EventKind.Ramming when ours && w.FindShip(e.Other) is { } target => Say("Vance", $"Ramming course, Captain. {Deck.Odds(w.FindShip(e.Ship)!, target)}"),
            EventKind.Ramming when ours => Say("Vance", w.FindShip(e.Ship)!.ShieldsRaised ? "Putting our shoulder to it, Captain. The forward shield will take the blow." : "Easing up to it, Captain. With the shields down all we can do is lean on it."),
            EventKind.Deflected when e.Other == Cast.Player => Say("Calder", $"It's turning! We've changed its course by {e.Amount:0.0} meters a second."),
            EventKind.Broken when e.Other == Cast.Player => Say("Calder", $"{e.Detail} is breaking up!"),
            EventKind.Broken => Say("Calder", $"{e.Detail} has broken up."),
            EventKind.Struck => Say("Calder", $"{e.Detail} has struck {Name(w, e.Other)}.", Ui.Alarm),
            EventKind.Ramming => Say("Vance", $"{ship} is turning straight for us. They mean to ram!", Ui.Alarm),
            EventKind.TrackpointReached when ours => Say("Vance", $"Trackpoint reached. {e.Amount:0} to go."),
            EventKind.Charging when ours => Say("Oduya", $"Charging the drive. About {Math.Ceiling(e.Amount):0} seconds, once we're facing it."),
            EventKind.Charging => Sighted(w, e) ? Say("Calder", $"{ship} is charging to ride a current! Hit the engines and they can't.", Ui.Alarm) : null,
            EventKind.Departed when ours => Say("Vance", "We're in the current."),
            EventKind.Departed => Sighted(w, e) ? Say("Calder", $"{ship} has gone into a current.") : null,
            EventKind.Arrived when ours => Say("Vance", e.Amount < 400 ? "We're out, Captain. Right on the mark." : $"We're out, Captain. {e.Amount / 1000:0.0} kilometers off the mark."),
            EventKind.Arrived => Sighted(w, e) ? Say("Calder", $"{ship} has come out of a current!", Ui.Alarm) : null,
            EventKind.RideBroken when ours => Say("Oduya", $"We've lost the charge, Captain: {e.Detail}.", Ui.Alarm),
            EventKind.RideBroken => Sighted(w, e) ? Say("Calder", $"{ship} has lost its charge. It isn't going anywhere.") : null,
            EventKind.CourseDone when ours => Say("Vance", "End of the plotted course, Captain. All stop."),
            EventKind.CollisionAhead when ours && e.Detail == "Ram" => Say("Vance", "All hands, brace for impact!", Ui.Alarm),
            EventKind.CollisionAhead when ours && e.Detail == "Ramming" => Say("Vance", $"{other} is ramming us! Turn away!", Ui.Alarm),
            EventKind.CollisionAhead when ours => Say("Vance", $"We're going to hit {other}! Turn away!", Ui.Alarm),
            EventKind.Collided when ours => Say("Oduya", $"We've hit {other}! Damage all over the ship.", Ui.Alarm),
            EventKind.Mutiny when e.Detail == "fight" => Say(e.Other!, $"The captain is relieved of command. {ship} fights on!", Ui.Alarm),
            EventKind.Mutiny => Say(e.Other!, "The captain is in irons. We will not die for this.", Ui.Twilight),
            EventKind.Boarded when ours => Say("Calder", $"Strike team aboard! {e.Amount:0} of them{Near(part)}.", Ui.Alarm),
            EventKind.Boarded => Say("Calder", $"Strike team is across. {e.Amount:0} aboard {ship}{Near(part)}."),
            EventKind.BoardersLost when ours => Say("Calder", "We've thrown them off the ship."),
            EventKind.BoardersLost => Say("Calder", $"We've lost our strike team on {ship}.", Ui.Alarm),
            EventKind.Captured when ours => Say("Vance", "They have the bridge. The ship is taken.", Ui.Alarm),
            EventKind.Captured => Say("Vance", $"{ship} is ours, Captain. Target it and press HAIL to give it orders."),
            EventKind.DrillDone when ours => Say(e.Detail == "HardTurn" ? "Vance" : e.Detail == "Overload" ? "Calder" : "Oduya", e.Detail switch
            {
                "HardTurn" => "Hard over! Hold on!", "Overload" => "Beams are overloaded. A few seconds, no more.", _ => "Moving power to that shield."
            }),
            EventKind.ShipDestroyed when ours => Say("Vance", "The ship is lost.", Ui.Alarm),
            EventKind.ShipDestroyed => Say("Calder", $"{ship} is destroyed."),
            _ => null
        };

        static (string, string, Color)? Say(string who, string text, Color? color = null) => (who, text, color ?? Ui.Current);
    }

    /// <summary>The words of something the mission lets the player say or order.</summary>
    private static string? Words(World w, string? topic) => w.Mission?.Mission.Topics?.FirstOrDefault(t => t.Id == topic)?.Words + "." is { Length: > 1 } words ? words : null;

    private static string? Reply(World w, string? id) => w.Mission?.Mission.Conversations?.SelectMany(c => c.Parts).SelectMany(p => p.Replies ?? []).FirstOrDefault(r => r.Id == id)?.Words;

    /// <summary>True for the captains of other ships and their seconds.</summary>
    public static bool IsStranger(World w, string who) => w.Mission?.Mission.Ships.Any(s =>
        s.Id != w.Mission.Mission.Player && s.Captain is { } c && (c.Name.Contains(who) || c.Second?.Name.Contains(who) == true)) == true;

    /// <summary>True if the mission has given the ship's answer in words already.</summary>
    private static bool HasSpoken(World w, SimEvent e) => e.Detail == "Heard" && w.FindShip(e.Ship)?.Captain is { } captain
        && w.Events.Reverse().TakeWhile(x => x.Tick > e.Tick - 4 * World.TicksPerSecond).Any(x => x.Kind == EventKind.Said && captain.Name.Contains(x.Other!));

    private static string Near(string part) => part == "" ? "" : $", making for the {part.ToLowerInvariant()}";

    private static string Captain(World w, string? id) => w.FindShip(id)?.Captain is { } captain ? $"Captain {captain.Name}" : "Their captain";

    /// <summary>How a captain gives up depends on who they are.</summary>
    private static string LastWords(Captain? captain, string ship) => captain switch
    {
        null => $"{ship} surrenders.",
        { Care: >= 70 } => "Enough. I will not spend more lives on this. We surrender.",
        { Pride: >= 80 } => "Take the ship, then. You will not hear me beg.",
        { Resolve: >= 60 } => "The outcome is no longer in doubt. We are standing down.",
        _ => "Hold your fire! We surrender."
    };

    public static string Name(World w, string? id) => w.FindShip(id)?.Spec.Name ?? w.BodyById(id)?.Name ?? w.Rocks.FirstOrDefault(r => r.Id == id)?.Name ?? id ?? "";

    public static string PartName(World w, string? ship, string? part) =>
        w.FindShip(ship)?.Parts.FirstOrDefault(p => p.Id == part)?.Name ?? part ?? "";

    /// <summary>True if our own sensors would have shown it.</summary>
    private static bool Sighted(World w, SimEvent e) =>
        w.FindShip(Cast.Player) is { Here: true } us && w.FindShip(e.Ship) is { } them && us.Position.DistanceTo(them.Position) < us.Spec.Sensors.Range;

    private static string SectionName(World w, SimEvent e) =>
        (w.FindShip(e.Ship)?.Sections.FirstOrDefault(s => s.Id == e.Detail)?.Spec.Name ?? "hull").ToLowerInvariant();

    private static string Side(string? facing) => facing switch
    {
        "Front" => "Forward", "Rear" => "Aft", "Left" => "Port", "Right" => "Starboard", "Top" => "Upper", _ => "Lower"
    };

    public static Body? BodyById(this World w, string? id) => w.Bodies.FirstOrDefault(b => b.Id == id);
}
