// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

public sealed record LogEntry(int Time, string Text);
public sealed record BridgeEvent(int Time, string Who, string Text, EventKind Kind);

/// <summary>What the episode's ending says about each party.</summary>
public sealed record Ending(
    string Title, string Seliri, string Auric, string Charter, bool Wreck, string Crew);

/// <summary>
/// The whole state of a game. Anyone can read it; only the reducer changes it.
/// Exposure and Dravec's pressure move in tenths, so they use decimal, which
/// is exact and gives the same result on every machine.
/// </summary>
public sealed class GameState
{
    internal readonly SortedDictionary<Officer, int> trust =
        new(Enum.GetValues<Officer>().ToDictionary(o => o, _ => 50));
    internal readonly List<Clue> clues = [];
    internal readonly SortedSet<Fact> facts = [];
    internal readonly List<LogEntry> log = [];
    internal readonly SortedSet<Officer> asked = [];
    internal readonly List<Site> observed = [];
    internal readonly SortedDictionary<Glyph, Meaning> guesses = [];
    internal readonly SortedSet<Glyph> locked = [];
    internal readonly List<string> decisions = [];

    internal GameState() { }

    public Scene Scene { get; internal set; } = Scene.Orders;

    /// <summary>Minutes since the episode began.</summary>
    public int Clock { get; internal set; }

    public StandingOrder SignalOrder { get; internal set; } = StandingOrder.Wake;
    public StandingOrder VesselOrder { get; internal set; } = StandingOrder.Hail;
    public StandingOrder SensorOrder { get; internal set; } = StandingOrder.LongRange;

    public IReadOnlyDictionary<Officer, int> Trust => trust;
    public int Morale { get; internal set; } = 60;
    public IReadOnlyList<Clue> Clues => clues;
    public IReadOnlySet<Fact> Facts => facts;
    public IReadOnlyList<LogEntry> Log => log;

    public IReadOnlySet<Officer> Asked => asked;

    /// <summary>Minutes of observation left before the standoff.</summary>
    public int Budget { get; internal set; } = 240;
    public Plan? Plan { get; internal set; }

    /// <summary>How close the Seliri are to noticing the team, 0 to 100.</summary>
    public decimal Exposure { get; internal set; }
    public bool Seen { get; internal set; }
    public bool Extracted { get; internal set; }
    public IReadOnlyList<Site> Observed => observed;
    public IReadOnlyDictionary<Glyph, Meaning> Guesses => guesses;
    public IReadOnlySet<Glyph> Locked => locked;

    /// <summary>Percentage of the light-language understood.</summary>
    public int Language { get; internal set; }

    public Standoff? Standoff { get; internal set; }
    public Approach? Approach { get; internal set; }

    /// <summary>True when the Oath fired first.</summary>
    public bool Defensive { get; internal set; }
    public Execution? Execution { get; internal set; }
    public bool CharterBreach { get; internal set; }
    public Ending? Ending { get; internal set; }
    public IReadOnlyList<string> Decisions => decisions;
}

/// <summary>The state of the confrontation with the Gilded Oath.</summary>
public sealed class Standoff
{
    internal readonly SortedDictionary<ShipSystem, int> power = [];
    internal readonly SortedSet<HailTone> hails = [];
    internal readonly List<BridgeEvent> events = [];

    internal Standoff() { }

    public int Time { get; internal set; }
    public IReadOnlyDictionary<ShipSystem, int> Power => power;
    public int Posture { get; internal set; }

    public int Fear { get; internal set; }
    public int AuricTrust { get; internal set; }

    /// <summary>Hask's standing with his own crew.</summary>
    public int Face { get; internal set; }

    /// <summary>Dravec's push to open fire; at 100 the Oath arms weapons.</summary>
    public decimal Dravec { get; internal set; }

    public IReadOnlySet<HailTone> Hails => hails;
    public bool AccordOpen { get; internal set; }

    /// <summary>True while Ilsk's Charter hold waits for an answer.</summary>
    public bool Hold { get; internal set; }
    public bool HoldUsed { get; internal set; }
    public bool Armed { get; internal set; }
    public int ArmedTime { get; internal set; }
    public bool WarnedSensors { get; internal set; }
    public bool PartialDecode { get; internal set; }
    public bool Decided { get; internal set; }
    public IReadOnlyList<BridgeEvent> Events => events;
}
