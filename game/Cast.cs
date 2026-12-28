// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;

namespace FirstLight.Game;

/// <summary>Who is who in the game being played, for everything that draws it.</summary>
public static class Cast
{
    private static readonly Dictionary<string, ShipPackage> packages = [];

    /// <summary>The ship the player commands now: their own, or one they took.</summary>
    public static string Player { get; set; } = "";

    /// <summary>The player's side.</summary>
    public static string Side { get; private set; } = "";

    /// <summary>The package each ship was made from, by the ship's id.</summary>
    public static ShipPackage PackageOf(string ship) => packages[ship];

    /// <summary>Call once a new world is set up.</summary>
    public static void Begin(World world, IEnumerable<KeyValuePair<string, ShipPackage>> ships)
    {
        packages.Clear();
        foreach (var (ship, package) in ships) packages[ship] = package;
        Player = world.Player!;
        Side = world.FindShip(Player)!.Faction;
    }

    /// <summary>Finds out now, rather than in space, if a model cannot be read.</summary>
    public static ShipPackage Checked(ShipPackage package)
    {
        foreach (var piece in ShipLoader.Load(package).Pieces.Values) piece.Free();
        return package;
    }
}
