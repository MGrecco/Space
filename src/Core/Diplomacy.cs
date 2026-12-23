// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Things one ship does that another captain takes a view of. The first
/// five are hails; the rest are noticed when they happen.</summary>
public enum Gesture { Courtesy, Question, Claim, Offer, Warning, ShieldsRaised, WeaponsLocked, Attack }

/// <summary>How a gesture changes a captain's stance.</summary>
public readonly record struct Shift(int Fear, int Trust, int Standing);

/// <summary>
/// A people and what they value: how each gesture lands with them, and how much
/// trust they need before they accept an offer to talk terms. A gesture that is
/// not listed leaves them unmoved.
/// </summary>
public sealed record Faction(
    string Id, string Name, Shift FirstStance, IReadOnlyDictionary<Gesture, Shift> Values, int TrustToAccept = 40);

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
