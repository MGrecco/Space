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
        var ours = e.Ship == Sandbox.Player;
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
            EventKind.Hailed when ours => Say("Desmet", $"Message sent to {other}."),
            EventKind.Hailed when e.Other == Sandbox.Player => Say("Desmet", $"{ship} is hailing us."),
            EventKind.Answered when e.Other == Sandbox.Player => Say(ship, e.Detail switch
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
            EventKind.Surrendered => Say("Vance", $"{ship} surrenders."),
            EventKind.ShipDestroyed when ours => Say("Vance", "The ship is lost.", Ui.Alarm),
            EventKind.ShipDestroyed => Say("Calder", $"{ship} is destroyed."),
            _ => null
        };

        static (string, string, Color)? Say(string who, string text, Color? color = null) => (who, text, color ?? Ui.Current);
    }

    public static string Name(World w, string? id) => w.FindShip(id)?.Spec.Name ?? w.BodyById(id)?.Name ?? id ?? "";

    public static string PartName(World w, string? ship, string? part) =>
        w.FindShip(ship)?.Parts.FirstOrDefault(p => p.Id == part)?.Name ?? part ?? "";

    private static string SectionName(World w, SimEvent e) =>
        (w.FindShip(e.Ship)?.Sections.FirstOrDefault(s => s.Id == e.Detail)?.Spec.Name ?? "hull").ToLowerInvariant();

    private static string Side(string? facing) => facing switch
    {
        "Front" => "Forward", "Rear" => "Aft", "Left" => "Port", "Right" => "Starboard", "Top" => "Upper", _ => "Lower"
    };

    public static Body? BodyById(this World w, string? id) => w.Bodies.FirstOrDefault(b => b.Id == id);
}
