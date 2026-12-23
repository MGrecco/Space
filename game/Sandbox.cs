// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>
/// The practice range: two ships from any packages, a moon and a wreck. It
/// stands in until milestone 5, when mission files set up the world instead.
/// </summary>
public static class Sandbox
{
    /// <summary>The two ships' names in the simulation, whatever ships they are.</summary>
    public const string Player = "player", Other = "other";

    /// <summary>Which packages they are, chosen in the practice drawer or with
    /// --player= and --other= when starting the game.</summary>
    public static string PlayerShip { get; set; } = Chosen("--player=", "meridian");
    public static string OtherShip { get; set; } = Chosen("--other=", "gilded-oath");

    private static readonly Dictionary<string, ShipPackage> packages = [];
    public static ShipPackage PackageOf(string ship) => packages[ship];

    /// <summary>What was wrong with a chosen package, if it could not be used.</summary>
    public static string? Problem { get; private set; }

    private static string Chosen(string option, string usual) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(option))?[option.Length..] ?? usual;

    public static IEnumerable<ICommand> Setup()
    {
        Problem = null;
        packages[Player] = Load(PlayerShip, "meridian");
        packages[Other] = Load(OtherShip, "gilded-oath");
        yield return new AddFaction(new Faction("concord", "The Concord", new Shift(10, 40, 60), new Dictionary<Gesture, Shift>()));
        // How the Throne takes what you do; the numbers are the browser demo's.
        yield return new AddFaction(new Faction("throne", "The Throne", new Shift(20, 35, 60), new Dictionary<Gesture, Shift>
        {
            [Gesture.Courtesy] = new(0, 8, 5), [Gesture.Question] = new(0, 3, 0), [Gesture.Demand] = new(8, -6, -8),
            [Gesture.Warning] = new(20, -10, -10), [Gesture.ShieldsRaised] = new(20, -15, 0),
            [Gesture.WeaponsLocked] = new(10, -10, 0), [Gesture.Attack] = new(30, -40, -10),
        }));
        yield return new AddShip(Player, packages[Player].Ship, "concord", Vec3.Zero, Vec3.Ahead);
        yield return new AddShip(Other, packages[Other].Ship, "throne", new Vec3(9000, 1500, -26000), new Vec3(-0.4, 0, 1), new Order(OrderKind.Approach, Player, 7000));
        // An example of a line that belongs to one situation. Missions add these.
        yield return new AddTopic(new Topic("wreck", Other, "Ask about the wreck", Gesture.Question));
        var orr = new Vec3(-46000, -34000, -62000);
        yield return new AddBody("orr", "Orr", orr, 45000, "A small grey moon. No air, no water. Something metallic lies near its north pole.");
        yield return new AddBody("wreck", "Wreck", orr * (1 - 45300 / orr.Length) + new Vec3(0, 900, 0), 350, "It left the Aether violently. The failure pattern is unknown.");
    }

    /// <summary>A package, or one of the game's own ships if it cannot be used.</summary>
    private static ShipPackage Load(string id, string instead)
    {
        try
        {
            var package = ShipPackage.Load(ShipLoader.Folders(), id);
            foreach (var piece in ShipLoader.Load(package).Pieces.Values) piece.Free(); // finds a broken model now
            return package;
        }
        catch (Exception e) when (e is ContentException or IOException or UnauthorizedAccessException)
        {
            GD.PushError(e.Message);
            Problem = e.Message;
            return ShipPackage.Load(ShipLoader.Folders(), instead);
        }
    }
}
