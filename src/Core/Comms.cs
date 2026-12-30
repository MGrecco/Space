// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Hails, and how captains take what others do.</summary>
public static class Comms
{
    /// <summary>How far each gesture goes on the escalation ladder.</summary>
    private static readonly Dictionary<Gesture, Escalation> Steps = new()
    {
        [Gesture.ShieldsRaised] = Escalation.ShieldsUp, [Gesture.Warning] = Escalation.Threat, [Gesture.Demand] = Escalation.Threat,
        [Gesture.WeaponsLocked] = Escalation.Threat, [Gesture.Attack] = Escalation.Force,
    };

    /// <summary>How far the player has gone against a ship so far.</summary>
    public static Escalation EscalationWith(World w, string ship) =>
        w.FindShip(ship)?.stances.TryGetValue(w.Player ?? "", out var stance) != true ? Escalation.Talk
        : stance!.seen.Keys.Select(g => Steps.GetValueOrDefault(g)).DefaultIfEmpty().Max();

    private const int ThinkingTime = 3 * World.TicksPerSecond;

    internal static string? Hail(World w, Ship ship, string target, Gesture tone, string? about)
    {
        if (about is not null)
        {
            if (w.topics.Find(t => t.Id == about && t.Ship == target) is not { } topic) return "there is nothing to say about that";
            tone = topic.Tone;
        }
        if (tone > Gesture.Demand) return "that is not something to say";
        if (w.FindShip(target) is not { Destroyed: false } other || other == ship) return "no such ship to hail";
        if (!ship.Sees(target)) return "the ship is not on sensors";
        w.Report(EventKind.Hailed, ship.Id, target, about ?? tone.ToString());
        React(w, other, ship, tone);
        w.answers.Add(new(w.Time + ThinkingTime, target, ship.Id, tone, about));
        return null;
    }

    /// <summary>Sends the answers that are due. Offers and requests are accepted
    /// if there is enough trust, and demands if the captain sees no way out; any
    /// other hail, and any topic, is acknowledged for the caller to follow up.</summary>
    internal static void Answer(World w)
    {
        for (var i = 0; i < w.answers.Count; i++)
        {
            var a = w.answers[i];
            if (a.At > w.Time) continue;
            w.answers.RemoveAt(i--);
            if (w.FindShip(a.From) is not { Destroyed: false } from || w.FindShip(a.To) is not { Destroyed: false } to) continue;
            // In a conversation the captain answers in words.
            var (stance, faction) = (StanceOf(w, from, a.To), w.factions[from.Faction]);
            bool? agrees = a.Topic is not null ? null : a.Tone switch
            {
                Gesture.Offer or Gesture.Request => stance.Trust >= faction.TrustToAccept,
                Gesture.Demand => !from.CanFight || (from.Captain is null
                    ? stance.Fear >= faction.FearToYield && from.Hull <= from.Spec.Hull / 2
                    : Command.WouldYield(w, from, to)),
                _ => null
            };
            var obeys = agrees == true && a.Tone == Gesture.Demand && from.Order is not null && !from.Surrendered;
            if (obeys && !Command.Strikes(w, from, to)) agrees = obeys = false;
            w.Report(EventKind.Answered, a.From, a.To, agrees switch { true => "Accepted", false => "Refused", _ => "Heard" });
            // Ships with a player at the helm decide for themselves.
            if (obeys) Reducer.GiveUp(w, from);
        }
    }

    /// <summary>Everyone who can see a ship takes note of what it does.</summary>
    internal static void Notice(World w, Ship actor, Gesture gesture)
    {
        foreach (var other in w.ships) if (other != actor && !other.Destroyed && other.Sees(actor.Id)) React(w, other, actor, gesture);
    }

    internal static void React(World w, Ship captain, Ship actor, Gesture gesture)
    {
        var values = w.factions[captain.Faction].Values;
        StanceOf(w, captain, actor.Id).Take(gesture, values.TryGetValue(gesture, out var shift) ? shift : default);
    }

    internal static Stance StanceOf(World w, Ship captain, string other)
    {
        if (!captain.stances.TryGetValue(other, out var stance))
            captain.stances[other] = stance = new Stance(w.factions[captain.Faction].FirstStance);
        return stance;
    }
}
