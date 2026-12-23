// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Hails, and how captains take what others do.</summary>
internal static class Comms
{
    private const int ThinkingTime = 3 * World.TicksPerSecond;

    public static string? Hail(World w, Ship ship, string target, Gesture tone)
    {
        if (tone > Gesture.Warning) return "that is not something to say";
        if (w.FindShip(target) is not { Destroyed: false } other || other == ship) return "no such ship to hail";
        if (!ship.Sees(target)) return "the ship is not on sensors";
        w.Report(EventKind.Hailed, ship.Id, target, tone.ToString());
        React(w, other, ship, tone);
        w.answers.Add(new(w.Time + ThinkingTime, target, ship.Id, tone));
        return null;
    }

    /// <summary>Sends the answers that are due. An offer is accepted if there is
    /// enough trust; any other hail is simply acknowledged.</summary>
    public static void Answer(World w)
    {
        for (var i = 0; i < w.answers.Count; i++)
        {
            var a = w.answers[i];
            if (a.At > w.Time) continue;
            w.answers.RemoveAt(i--);
            if (w.FindShip(a.From) is not { Destroyed: false } from || w.FindShip(a.To) is not { Destroyed: false }) continue;
            var reply = a.Tone != Gesture.Offer ? "Heard"
                : StanceOf(w, from, a.To).Trust >= w.factions[from.Faction].TrustToAccept ? "Accepted" : "Refused";
            w.Report(EventKind.Answered, a.From, a.To, reply);
        }
    }

    /// <summary>Everyone who can see a ship takes note of what it does.</summary>
    public static void Notice(World w, Ship actor, Gesture gesture)
    {
        foreach (var other in w.ships) if (other != actor && !other.Destroyed && other.Sees(actor.Id)) React(w, other, actor, gesture);
    }

    public static void React(World w, Ship captain, Ship actor, Gesture gesture)
    {
        var values = w.factions[captain.Faction].Values;
        StanceOf(w, captain, actor.Id).Take(gesture, values.TryGetValue(gesture, out var shift) ? shift : default);
    }

    private static Stance StanceOf(World w, Ship captain, string other)
    {
        if (!captain.stances.TryGetValue(other, out var stance))
            captain.stances[other] = stance = new Stance(w.factions[captain.Faction].FirstStance);
        return stance;
    }
}
