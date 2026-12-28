// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>A mission as written in its file. docs/MISSION-FORMAT.md explains
/// every part of it.</summary>
public sealed record Mission(
    string Id, string Title, string Summary, string Player,
    IReadOnlyList<Faction> Factions, IReadOnlyList<ShipPlace> Ships, IReadOnlyList<Trigger> Triggers, IReadOnlyList<Ending> Endings,
    string Author = "", IReadOnlyList<Line>? Briefing = null, IReadOnlyList<StandingOrder>? StandingOrders = null,
    IReadOnlyList<BodyPlace>? Bodies = null, IReadOnlyDictionary<string, double>? Variables = null,
    IReadOnlyList<Objective>? Objectives = null, IReadOnlyList<MissionTopic>? Topics = null, IReadOnlyList<Hold>? Holds = null,
    IReadOnlyList<Conversation>? Conversations = null, IReadOnlyList<Counsel>? Counsel = null, bool Currents = true);

/// <summary>Someone speaking. Alarm lines are shown as urgent.</summary>
public sealed record Line(string Who, string Text, bool Alarm = false);

/// <summary>A decision the captain makes before the mission begins. The first
/// option is the usual one.</summary>
public sealed record StandingOrder(string Id, string Question, IReadOnlyList<StandingOption> Options);
public sealed record StandingOption(string Id, string Words, string Note = "");

/// <summary>A ship and where it starts. The position is from the middle of space,
/// or from the object named in Near. Later ships wait for a spawn action.</summary>
public sealed record ShipPlace(
    string Id, string Package, string Faction, Vec3 Position, Vec3? Heading = null, string? Near = null, string? Name = null,
    Captain? Captain = null, Order? Order = null, bool Later = false, double Hull = 1, IReadOnlyList<string>? Out = null);

public sealed record BodyPlace(string Id, string Name, Vec3 Position, double Radius, string Findings = "", string? Near = null, bool Later = false, double? ScanWithin = null, bool Charted = false,
    Vec3? Velocity = null, double? Mass = null, double? Strength = null, Vec3? Flaw = null)
{
    /// <summary>True if it moves and can be moved, rather than staying where it is.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Adrift => Velocity is not null || Mass is not null || Strength is not null || Flaw is not null;
}

public enum ObjectiveState { Hidden, Open, Done, Failed }
public sealed record Objective(string Id, string Text, bool Hidden = false);

/// <summary>Something particular the player can say to a ship, or with no To, an
/// order to their own crew.</summary>
public sealed record MissionTopic(string Id, string Words, string? To = null, Gesture Tone = Gesture.Courtesy, Condition? When = null, bool Again = false);

/// <summary>A conversation the player takes part in, with the captain of a ship or
/// with their own crew. It begins with its first part.</summary>
public sealed record Conversation(string Id, IReadOnlyList<Exchange> Parts, string? With = null);

/// <summary>What the others say, and what the player can say to that. With Patience,
/// saying nothing for that many seconds is the same as giving the reply named in
/// Silence. Without replies it goes on to the part named in To. The conversation is
/// over when there is nothing left to say.</summary>
public sealed record Exchange(string Id, IReadOnlyList<SpokenLine> Lines, IReadOnlyList<Choice>? Replies = null, double? Patience = null, string? Silence = null, string? To = null);

/// <summary>A line that is only said when something is true.</summary>
public sealed record SpokenLine(string Who, string Text, bool Alarm = false, Condition? When = null);

/// <summary>Something the player can say in a conversation, and the part it leads to.</summary>
public sealed record Choice(string Id, string Words, string? To = null, Gesture? Tone = null, Condition? When = null, IReadOnlyList<MissionAction>? Do = null, bool Again = false);

/// <summary>What an officer says when asked for advice. The first that fits is said.</summary>
public sealed record Counsel(string Who, string Text, Condition? When = null);

/// <summary>An officer who will not carry out an attack on a ship until the captain
/// has decided to stand down or to override them.</summary>
public sealed record Hold(
    string Id, string Who, string Text, string Against, string Respect, string Override, Condition? When = null,
    IReadOnlyList<MissionAction>? OnRespect = null, IReadOnlyList<MissionAction>? OnOverride = null);

/// <summary>When something is true, do something. It happens once, or with Every,
/// again after that many seconds for as long as it is true.</summary>
public sealed record Trigger(string Id, Condition When, IReadOnlyList<MissionAction> Do, double? Every = null);

/// <summary>How a mission can end. Lines say what became of whom.</summary>
public sealed record Ending(string Id, string Title, IReadOnlyList<EndingLine> Lines);
public sealed record EndingLine(string About, string Text, Condition? When = null);

/// <summary>Things that must all be true. An empty condition always is. "player"
/// stands for whichever ship the player commands.</summary>
public sealed record Condition(
    IReadOnlyList<Condition>? All = null, IReadOnlyList<Condition>? Any = null, Condition? Not = null,
    bool? Quiet = null, string? Talking = null, double? After = null, SinceCheck? Since = null, string? Fired = null,
    DistanceCheck? Distance = null, string? Scanned = null, string? Sees = null,
    string? Said = null, HailCheck? Hailed = null, AnswerCheck? Answered = null, AttackCheck? Attacked = null, EventCheck? Event = null,
    ShipCheck? Ship = null, PartCheck? Part = null, PowerCheck? Power = null, SpeedCheck? Speed = null, StanceCheck? Stance = null, EscalationCheck? Escalation = null,
    IReadOnlyDictionary<string, Limits>? Variables = null, IReadOnlyDictionary<string, string>? StandingOrders = null,
    IReadOnlyDictionary<string, ObjectiveState>? Objectives = null);

public sealed record Limits(double? Is = null, double? AtLeast = null, double? AtMost = null)
{
    public bool Allow(double value) => (Is is not { } i || value == i) && (AtLeast is not { } least || value >= least) && (AtMost is not { } most || value <= most);
}

public sealed record SinceCheck(string Trigger, double Seconds);
public sealed record DistanceCheck(string From, string To, double? Under = null, double? Over = null);
public sealed record HailCheck(string To, Gesture? Tone = null);
public enum Reply { Accepted, Refused, Heard }
public sealed record AnswerCheck(string From, Reply Reply);
public sealed record AttackCheck(string Ship, string? By = null);
public sealed record EventCheck(EventKind Kind, string? Ship = null, string? Other = null, string? Detail = null);
public sealed record ShipCheck(string Id, bool? Destroyed = null, bool? Surrendered = null, bool? Taken = null, bool? CanFight = null,
    bool? ShieldsRaised = null, bool? EnginesWork = null, double? HullAtMost = null);
public sealed record PartCheck(string Ship, string Id, bool Works);
public sealed record PowerCheck(string Ship, PowerSystem System, double? AtLeast = null, double? AtMost = null);
public sealed record SpeedCheck(string Ship, double? AtLeast = null, double? AtMost = null);
public sealed record StanceCheck(string Of, Limits? Fear = null, Limits? Trust = null, Limits? Standing = null);
public sealed record EscalationCheck(string With, Escalation AtLeast);

/// <summary>One thing that happens: exactly one of these, besides After, which waits
/// that many seconds first.</summary>
public sealed record MissionAction(
    double After = 0, Line? Say = null, Report? Report = null, IReadOnlyDictionary<string, ObjectiveState>? Objectives = null,
    IReadOnlyDictionary<string, double>? Set = null, IReadOnlyDictionary<string, double>? Add = null,
    string? Spawn = null, OrderChange? Order = null, StanceChange? Stance = null, ShieldChange? Shields = null, TowChange? Tow = null, string? Talk = null, string? End = null, bool? Currents = null);

/// <summary>What an officer has found out, kept where the captain can read it again.</summary>
public sealed record Report(string Who, string Title, string Text);
public sealed record OrderChange(string Ship, OrderKind Kind, string? Target = null, double Distance = 0, Gesture Tone = Gesture.Courtesy);
public sealed record StanceChange(string Of, int Fear = 0, int Trust = 0, int Standing = 0);
public sealed record ShieldChange(string Ship, bool Raised);
public sealed record TowChange(string Ship, string? By);

/// <summary>How far the player has gone against another ship: the escalation ladder.</summary>
public enum Escalation { Talk, ShieldsUp, Threat, Force }

/// <summary>How a mission is going.</summary>
public sealed class MissionState
{
    internal readonly SortedDictionary<string, double> variables = new(StringComparer.Ordinal);
    internal readonly SortedDictionary<string, string> standingOrders = new(StringComparer.Ordinal);
    internal readonly SortedDictionary<string, ObjectiveState> objectives = new(StringComparer.Ordinal);
    internal readonly SortedDictionary<string, int> fired = new(StringComparer.Ordinal);
    internal readonly List<(int At, MissionAction Action)> waiting = [];
    internal readonly List<Line> toSay = [];
    internal readonly List<Report> reports = [];
    internal readonly SortedSet<string> overridden = new(StringComparer.Ordinal);
    internal IReadOnlyDictionary<string, ShipSpec> packages = new Dictionary<string, ShipSpec>();

    internal MissionState(Mission mission) => (Mission, Currents) = (mission, mission.Currents);

    [System.Text.Json.Serialization.JsonIgnore] public Mission Mission { get; }
    public IReadOnlyDictionary<string, double> Variables => variables;
    public IReadOnlyDictionary<string, string> StandingOrders => standingOrders;
    public IReadOnlyDictionary<string, ObjectiveState> Objectives => objectives;

    /// <summary>True while ships can ride the currents.</summary>
    public bool Currents { get; internal set; }

    /// <summary>The step at which each trigger last fired.</summary>
    public IReadOnlyDictionary<string, int> Fired => fired;
    public int Waiting => waiting.Count;

    /// <summary>What someone is saying now, and the step at which they are done.
    /// One person speaks at a time; the rest wait their turn.</summary>
    public Line? Speaking { get; internal set; }
    public int SpeakingUntil { get; internal set; }
    public IReadOnlyList<Line> ToSay => toSay;
    [System.Text.Json.Serialization.JsonIgnore] public bool SomeoneSpeaks => Speaking is not null || toSay.Count > 0;

    /// <summary>The conversation that is open and the part it has reached.</summary>
    public string? Conversation { get; internal set; }
    public string? Part { get; internal set; }

    /// <summary>What the player can say now, once the others have spoken.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public IReadOnlyList<Choice> Replies => replies;
    internal readonly List<Choice> replies = [];

    /// <summary>The step at which the others take silence for an answer.</summary>
    public int? PatienceUntil { get; internal set; }

    /// <summary>The officers who have something to say if asked.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public IReadOnlyList<string> Advisers => advisers;
    internal readonly List<string> advisers = [];
    [System.Text.Json.Serialization.JsonIgnore] public bool Talking => SomeoneSpeaks || Conversation is not null;
    public IReadOnlyList<Report> Reports => reports;

    /// <summary>The hold that is waiting for the captain's answer, and the order it
    /// stopped.</summary>
    public string? Hold { get; internal set; }
    public ICommand? HeldBack { get; internal set; }

    /// <summary>The holds the captain has overridden.</summary>
    public IReadOnlyCollection<string> Overridden => overridden;
    public string? Ending { get; internal set; }

    /// <summary>What became of whom, once the mission has ended.</summary>
    public IReadOnlyList<Line> Outcome { get; internal set; } = [];
}
