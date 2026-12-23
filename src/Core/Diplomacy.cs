// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Things one ship does that another captain takes a view of. The first
/// six are the tones a hail can take, whatever it is about; the rest are noticed
/// when they happen.</summary>
public enum Gesture { Courtesy, Question, Request, Offer, Warning, Demand, ShieldsRaised, WeaponsLocked, Attack }

/// <summary>Something particular a mission lets the player say to one ship: its
/// words, and the tone it is taken in. With an empty Ship it is an order to the
/// player's own crew.</summary>
public sealed record Topic(string Id, string Ship, string Words, Gesture Tone);

/// <summary>How a gesture changes a captain's stance.</summary>
public readonly record struct Shift(int Fear = 0, int Trust = 0, int Standing = 0);

/// <summary>
/// A people and what they value: how each gesture lands with them, and how much
/// trust they need before they accept an offer or request. A captain whose ship
/// cannot fight, or who is at least FearToYield afraid with half the hull gone,
/// gives in to a demand. Shame is how disgraceful these people find surrender, and
/// Discipline how firmly crews obey, each from 0 to 100.
/// WeaponColor is for ships whose weapons do not have a color of their own. A gesture that is not listed leaves them unmoved.
/// </summary>
public sealed record Faction(
    string Id, string Name, Shift FirstStance, IReadOnlyDictionary<Gesture, Shift> Values, int TrustToAccept = 40, int FearToYield = 80,
    int Shame = 50, int Discipline = 70, string WeaponColor = "#ff5a1f");

/// <summary>One captain's view of another ship, each from 0 to 100. Standing is
/// how secure that captain feels before their own crew.</summary>
public sealed class Stance
{
    internal readonly SortedDictionary<Gesture, int> seen = [];
    internal Stance(Shift first) => (Fear, Trust, Standing) = (first.Fear, first.Trust, first.Standing);

    public int Fear { get; private set; }
    public int Trust { get; private set; }
    public int Standing { get; private set; }

    /// <summary>How often each gesture has been made. Repeating one halves its
    /// effect each time.</summary>
    public IReadOnlyDictionary<Gesture, int> Seen => seen;

    internal void Move(StanceChange by) =>
        (Fear, Trust, Standing) = (Math.Clamp(Fear + by.Fear, 0, 100), Math.Clamp(Trust + by.Trust, 0, 100), Math.Clamp(Standing + by.Standing, 0, 100));

    internal void Take(Gesture gesture, Shift shift)
    {
        seen.TryGetValue(gesture, out var times);
        seen[gesture] = times + 1;
        var divisor = 1 << Math.Min(times, 10);
        Fear = Math.Clamp(Fear + shift.Fear / divisor, 0, 100);
        Trust = Math.Clamp(Trust + shift.Trust / divisor, 0, 100);
        Standing = Math.Clamp(Standing + shift.Standing / divisor, 0, 100);
    }
}
