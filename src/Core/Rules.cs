// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Whether something can be chosen now and, if not, why.</summary>
public sealed record Availability(bool Ok, string Why = "");

public sealed record ExecutionOption(Execution Id, string Title, string Text, string? Blocked = null);

/// <summary>Questions the screens ask to know what the captain may do.</summary>
public static class Rules
{
    public const int AskCost = 15;
    public const int CheckCost = 10;
    public const int MaxPower = 12;
    public const int MaxSystemPower = 6;
    public const int TacticalToFire = 4;

    public static int TotalPower(Standoff st) => st.Power.Values.Sum();

    public static int ObserveCost(GameState s, Site site) =>
        s.Plan == Plan.Away ? Round(Data.Sites[site].Cost * 0.8m) : Data.Sites[site].Cost;

    public static decimal ObserveRisk(GameState s, Site site) =>
        s.Plan is { } plan ? Data.Sites[site].Risk * Data.Proposals[plan].ExposureFactor : 0;

    /// <summary>True when a site is out of the team's reach.</summary>
    public static bool OutOfReach(GameState s, Site site) =>
        Data.Sites[site].Close && (s.Plan == Plan.Orbit || s.Extracted);

    public static IReadOnlySet<Glyph> SeenGlyphs(GameState s) =>
        new SortedSet<Glyph>(s.Observed.SelectMany(site => Data.Sites[site].Phrase));

    public static Availability CanDecide(GameState s, Approach approach)
    {
        if (s.Standoff is not { Time: >= 15 } st) return new(false, "Hold until the situation develops");
        return approach switch
        {
            Approach.Hidden or Approach.Sanctioned => new(true),
            Approach.Expose => s.Facts.Contains(Fact.SecretDeal)
                ? new(true) : new(false, "Needs proof of a hidden deal"),
            Approach.Accord when !st.AccordOpen => new(false, "Hask must first agree to talk terms"),
            Approach.Accord when st.AuricTrust < 40 || st.Face < 40 =>
                new(false, "Needs Auric trust and Hask's standing at 40 or more"),
            Approach.Accord => new(true),
            _ => new(false)
        };
    }

    public static IReadOnlyList<ExecutionOption> ExecutionOptions(GameState s)
    {
        if (s.Standoff is not { } st) return [];
        return s.Approach switch
        {
            Approach.Hidden =>
            [
                new(Execution.Scan, "Scan the wreck covertly",
                    $"Slip a probe onto Orr while the Oath's crew is busy. Sensors at {st.Power[ShipSystem.Sensors]}.",
                    st.Power[ShipSystem.Sensors] < 3 ? "Needs sensors at 3 or more" : null),
                new(Execution.Watch, "Watch and do nothing",
                    "Let the Seliri and the Throne play this out. Record everything."),
            ],
            Approach.Sanctioned =>
            [
                new(Execution.Chorus, "Desmet addresses the Chorus in light",
                    "Open contact before all four cities at once. Nothing hidden."),
                new(Execution.Ithren, "Approach Ithren's Lantern Council privately",
                    "Quieter, faster, and done in the dark."),
            ],
            Approach.Expose =>
            [
                new(Execution.Open, "Desmet tells the Chorus openly",
                    "Reveal the deal in light, in Sael's plaza, as a guest who will not hide."),
                new(Execution.Evidence, "Leave the evidence where Sael will find it",
                    $"No contact. Exposure so far: {Round(s.Exposure)}%."),
            ],
            Approach.Accord =>
            [
                new(Execution.Neither, "Neither side touches the wreck",
                    "Seal it until the Chorus decides what it is."),
                new(Execution.Shared, "A joint survey, data shared",
                    "Both ships study the wreck together under written terms."),
                new(Execution.Withdraw, "The Oath withdraws; the Concord shares data later",
                    "Asks a great deal of Hask's trust.",
                    st.AuricTrust < 55 && st.Face < 55 ? "Needs Auric trust or Hask's standing at 55 or more" : null),
            ],
            Approach.Force when s.Defensive =>
            [
                new(Execution.Return, "Return fire and secure the wreck",
                    $"Calder's targeting solution is ready. Shields at {st.Power[ShipSystem.Shields]}."),
                new(Execution.Retreat, "Withdraw under fire", "Concede the moon and save the ship."),
            ],
            Approach.Force =>
            [
                new(Execution.Disable, "Disable the Oath's drive",
                    $"Precise fire at the drive housing. Tactical at {st.Power[ShipSystem.Tactical]}."),
            ],
            _ => []
        };
    }

    /// <summary>Rounds halves up, as the browser demo does.</summary>
    public static int Round(decimal value) => (int)Math.Floor(value + 0.5m);
}
