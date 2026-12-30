// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>
/// The practice range: two ships from any packages, a moon and a wreck, to try
/// things out.
/// </summary>
public static class Sandbox
{
    /// <summary>The two ships' names in the simulation, whatever ships they are.</summary>
    public const string Own = "player", Other = "other";

    private const string Side = "concord";

    /// <summary>Which packages they are, chosen in the practice drawer or with
    /// --player= and --other= when starting the game.</summary>
    public static string PlayerShip { get; set; } = Chosen("--player=", "meridian");
    public static string OtherShip { get; set; } = Chosen("--other=", "gilded-oath");

    /// <summary>Captains to face. Some of their seconds would take the ship from
    /// them, given a reason.</summary>
    public static readonly Dictionary<string, (string Is, Captain Captain)> Captains = new()
    {
        ["hask"] = ("proud, and weary of war", new("Severin Hask", Resolve: 55, Pride: 60, Care: 75, new("Dravec", Loyalty: 20, Resolve: 92, Pride: 85, Care: 10))),
        ["marrek"] = ("careful with lives", new("Ysolde Marrek", Resolve: 25, Pride: 30, Care: 90, new("Tamsin Orr", Loyalty: 75, Resolve: 45, Pride: 40, Care: 70))),
        ["thull"] = ("would rather die", new("Corvane Thull", Resolve: 97, Pride: 95, Care: 5, new("Ilen Sarro", Loyalty: 12, Resolve: 30, Pride: 25, Care: 80))),
        ["venn"] = ("cold and exact", new("Adrec Venn", Resolve: 65, Pride: 35, Care: 35, new("Pell Astor", Loyalty: 85, Resolve: 65, Pride: 60, Care: 40))),
    };

    /// <summary>The captain chosen to face, or "any" for whoever turns up. The
    /// automatic tours always face the same one.</summary>
    public static string TheirCaptain { get; set; } = Chosen("--captain=", OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--tour=")) ? "hask" : "any");

    private static readonly Dictionary<string, ShipPackage> packages = [];
    public static IReadOnlyDictionary<string, ShipPackage> Packages => packages;

    /// <summary>What was wrong with a chosen package, if it could not be used.</summary>
    public static string? Problem { get; private set; }

    private static string Chosen(string option, string usual) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(option))?[option.Length..] ?? usual;

    public static IEnumerable<ICommand> Setup()
    {
        Problem = null;
        packages[Own] = Load(PlayerShip, "meridian");
        packages[Other] = Load(OtherShip, "gilded-oath");
        // Our own additions are off, unless they are asked for.
        if (!OS.GetCmdlineUserArgs().Contains("--with-additions"))
            foreach (var addition in Enum.GetValues<Addition>()) yield return new TurnOff(addition);
        yield return new AddFaction(new Faction(Side, "The Concord", new Shift(10, 40, 60), new Dictionary<Gesture, Shift>(), Shame: 35, Discipline: 75));
        // How the Throne takes what you do; the numbers are the browser demo's.
        yield return new AddFaction(new Faction("throne", "The Throne", new Shift(20, 35, 60), new Dictionary<Gesture, Shift>
        {
            [Gesture.Courtesy] = new(0, 8, 5), [Gesture.Question] = new(0, 3, 0), [Gesture.Demand] = new(8, -6, -8),
            [Gesture.Warning] = new(20, -10, -10), [Gesture.ShieldsRaised] = new(20, -15, 0),
            [Gesture.WeaponsLocked] = new(10, -10, 0), [Gesture.Attack] = new(30, -40, -10),
        }, Shame: 65, Discipline: 50, WeaponColor: "#b366ff"));
        // Who commands is chance, but the choice is part of the command log, so a
        // recorded game still plays back exactly.
        var captain = Captains.TryGetValue(TheirCaptain, out var chosen) ? chosen.Captain : Captains.Values.ElementAt(Random.Shared.Next(Captains.Count)).Captain;
        yield return new AddShip(Own, packages[Own].Ship, Side, Vec3.Zero, Vec3.Ahead);
        yield return new AddShip(Other, TheirShip(), "throne", new Vec3(9000, 1500, -26000), new Vec3(-0.4, 0, 1), new Order(OrderKind.Approach, Own, 7000), captain);
        // An example of a line that belongs to one situation.
        yield return new AddTopic(new Topic("wreck", Other, "Ask about the wreck", Gesture.Question));
        var orr = new Vec3(-46000, -34000, -62000);
        yield return new AddBody("orr", "Orr", orr, 45000, "A small grey moon. No air, no water. Something metallic lies near its north pole.");
        yield return new AddBody("wreck", "Wreck", orr * (1 - 45300 / orr.Length) + new Vec3(0, 900, 0), 350, "It left the Aether violently. The failure pattern is unknown.");
        // Somewhere to ride a current to.
        yield return new AddBody("derelict", "Derelict", new Vec3(270000, 14000, 120000), 220, "A freighter, abandoned in good order: the boats are gone. Something in the hold still burns.", Charted: true);
        yield return new TakeCommand(Own);
    }

    /// <summary>Something to move: a fragment that will just strike Orr in under six
    /// minutes, and a smaller rock that travels beside it.</summary>
    public static IEnumerable<ICommand> Rocks()
    {
        var way = new Vec3(0, 0, -200);
        yield return new AddRock("fragment", "Fragment", new(-13700, -7100, 23000), way, 400, Flaw: new(0.9, 0.4, 0.2), Findings: "Rock and frozen metal, still hot at the heart. One side is cracked deep.");
        yield return new AddRock("stray", "Stray", new(-9000, -4000, 17000), way, 120, Findings: "Solid rock. Light enough to throw.");
    }

    /// <summary>For checking boarding: --their-crew= sets how many they are.</summary>
    private static ShipSpec TheirShip() =>
        int.TryParse(Chosen("--their-crew=", ""), out var few) ? packages[Other].Ship with { Crew = new(few, 0) } : packages[Other].Ship;

    /// <summary>A package, or one of the game's own ships if it cannot be used.</summary>
    private static ShipPackage Load(string id, string instead)
    {
        try
        {
            return Cast.Checked(ShipLoader.Find(id));
        }
        catch (Exception e) when (e is ContentException or IOException or UnauthorizedAccessException)
        {
            GD.PushError(e.Message);
            Problem = e.Message;
            return ShipPackage.Load(ShipLoader.Folders(), instead);
        }
    }
}
