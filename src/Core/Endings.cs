// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>One way to end the episode: what it says and what it costs.</summary>
internal sealed record Outcome(
    string Title, string Seliri, string Auric, int Morale,
    string Charter = "Kept to the letter.", bool Wreck = false,
    (Officer Who, int Change)[]? Trust = null);

internal static class Endings
{
    private const string LightsOverMoon =
        "The Seliri watched lights fight over their moon. Their sky has changed, and their stories will say so.";

    private static readonly Outcome LongWatch = new("The Long Watch",
        "The Seliri never learn you were there. Ithren's deal with the Throne goes ahead, and the Chorus begins to fracture quietly.",
        "Hask works the wreck at his leisure. He noticed you, and noticed that you did nothing.",
        Morale: -2, Trust: [(Officer.Desmet, -4)]);

    private static readonly Outcome FirstLight = new("First Light",
        "The Chorus meets the Concord in open light. Sael honors the gesture. Ithren is forced to disclose its dealings with the Throne.",
        "With all four cities watching, Hask withdraws with formal courtesy. He will remember who changed the board.",
        Morale: 6, Charter: "Bent, on the captain's authority, without the Council's answer.", Wreck: true);

    private static readonly Outcome QuietTruth = new("The Quiet Truth",
        "Sael brings Ithren's deal before the Chorus on its own. The Seliri never learn the Concord's part.",
        "Hask departs. He suspects you, and cannot prove it.",
        Morale: 0, Charter: "Bent, in secret.", Trust: [(Officer.Desmet, -2)]);

    private static readonly Dictionary<Execution, Outcome> Table = new()
    {
        [Execution.Scan] = LongWatch with { Wreck = true },
        [Execution.Watch] = LongWatch,
        [Execution.Chorus] = FirstLight,
        [Execution.Ithren] = new("A Second Patron",
            "You dealt with Ithren in the dark, as the Throne did. When the Chorus learns of it, and it will, both outsiders stand condemned.",
            "Hask finds in you a rival he understands, which is not a compliment.",
            Morale: -4, Charter: "Bent, and in secret.", Wreck: true,
            Trust: [(Officer.Desmet, -8), (Officer.Ilsk, -6)]),
        [Execution.Open] = new("The Truth in the Light",
            "Ithren's secret falls before the Chorus. The Seliri come out united, and wary of every outsider, the Concord included.",
            "The Chorus expels Hask. The Throne records a grievance against the Concord by name.",
            Morale: 3, Charter: "Bent: you intervened in their politics."),
        [Execution.Evidence] = QuietTruth,
        [Execution.Neither] = new("The Quiet Ally",
            "The wreck is sealed until the Chorus decides what it is. The Seliri keep their autonomy without ever knowing why.",
            "Hask leaves under a written accord. He owes you a debt of honor, and Auric debts are paid.",
            Morale: 5, Trust: [(Officer.Ilsk, 4)]),
        [Execution.Shared] = new("The Pragmatic Trade",
            "Ithren's dominance stands, and the Throne's medicine keeps flowing. Sael will hear that the Concord sat at the same table.",
            "The Throne becomes a cautious partner. Hask shares his survey openly, and watches yours closely.",
            Morale: 2, Wreck: true, Trust: [(Officer.Desmet, -6)]),
        [Execution.Withdraw] = new("The Margrave's Debt",
            "With the Oath gone, the Chorus deals with Ithren's secret on its own terms.",
            "Hask withdraws on your word alone. The Concord now owes him the wreck's data, and he owes you a debt of honor.",
            Morale: 4, Wreck: true),
        [Execution.Disable] = new("A Show of Force", LightsOverMoon,
            "The Oath limps home with Hask shamed before his crew. Dravec's star rises. The Throne becomes an enemy at the worst possible moment.",
            Morale: -6, Wreck: true),
        [Execution.Return] = new("Fire Over Orr", LightsOverMoon,
            "Driven off after firing first, Hask loses his command to Dravec. The Throne calls it a Concord ambush.",
            Morale: -2, Wreck: true),
        [Execution.Retreat] = new("Withdrawal Under Fire",
            "The Seliri saw a light flee their moon. Ithren's patrons now stand unopposed.",
            "The Oath holds Orr. Hask has lost his grip on Dravec, and the Throne learns the Concord can be pushed.",
            Morale: -8),
    };

    /// <summary>The outcome of an execution choice. Being seen, or nearly
    /// seen, during the away work changes two of them.</summary>
    public static Outcome For(GameState s, Execution choice) => choice switch
    {
        Execution.Chorus when s.Seen => FirstLight with
        {
            Seliri = "The Chorus meets the Concord in open light, but Sael already knows strangers watched in secret. Trust starts in the red, and you will have to earn it."
        },
        Execution.Evidence when s.Exposure >= 60 || s.Seen => QuietTruth with
        {
            Title = "Shadows on Shadows",
            Seliri = "Sael finds the evidence, and traces of whoever left it. Two hidden outsiders instead of one. The Chorus closes the sky to everyone.",
            Auric = "Hask leaves, and makes sure the Throne's account of events reaches the Concord Council before yours does."
        },
        _ => Table[choice]
    };

    public static string CrewMood(int morale) =>
        morale >= 65 ? "The crew's proud of this one, Captain. Quietly, but proud."
        : morale >= 45 ? "Mixed feelings below decks. They'll follow you, but they're talking."
        : "Honest answer? They're rattled. Some think we got lucky.";
}
