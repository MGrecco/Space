// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Runs a mission: sets it up, watches for its triggers and does what
/// they say. It knows nothing about any particular mission.</summary>
public static class Missions
{
    /// <summary>Triggers are looked at four times a second.</summary>
    private const int Interval = World.TicksPerSecond / 4;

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

    /// <summary>Seconds a line stays, for an unhurried reader who also has a ship to
    /// look after.</summary>
    public static double ReadingTime(string text) => 2.5 + text.Length * 0.065;

    // ---- Setting up ----

    internal static string? Start(World w, StartMission c)
    {
        if (w.Mission is not null || w.ships.Count > 0) return "a mission can only start in an empty world";
        var problems = MissionFile.Check(c.Mission, c.Packages);
        if (problems.Count > 0) return problems[0];
        var m = c.Mission;
        var state = w.Mission = new MissionState(m) { packages = c.Packages };
        foreach (var (name, value) in m.Variables ?? new Dictionary<string, double>()) state.variables[name] = value;
        foreach (var o in m.StandingOrders ?? [])
            state.standingOrders[o.Id] = c.StandingOrders is not null && c.StandingOrders.TryGetValue(o.Id, out var chosen) && o.Options.Any(x => x.Id == chosen) ? chosen : o.Options[0].Id;
        foreach (var o in m.Objectives ?? []) state.objectives[o.Id] = o.Hidden ? ObjectiveState.Hidden : ObjectiveState.Open;
        foreach (var f in m.Factions) w.factions[f.Id] = f;
        foreach (var b in m.Bodies ?? []) if (!b.Later) Bring(w, b);
        foreach (var s in m.Ships) if (!s.Later) Bring(w, s);
        w.Player = m.Player;
        return null;
    }

    private static Vec3 Place(World w, string? near, Vec3 position) => near is null ? position : position + (w.Find(near)?.Position ?? Vec3.Zero);

    private static void Bring(World w, BodyPlace b)
    {
        if (w.Find(b.Id) is not null) return;
        if (b.Adrift) w.rocks.Add(new(b.Id, b.Name, Place(w, b.Near, b.Position), b.Velocity ?? Vec3.Zero, b.Radius, b.Mass ?? 0, b.Strength ?? 0, b.Flaw, b.Findings, b.ScanWithin));
        else w.bodies.Add(new Body(b.Id, b.Name, Place(w, b.Near, b.Position), b.Radius, b.Findings, b.ScanWithin, b.Charted));
        w.Report(EventKind.BodyFound, b.Id);
    }

    private static void Bring(World w, ShipPlace p)
    {
        if (w.FindShip(p.Id) is not null) return;
        var spec = w.Mission!.packages[p.Package];
        if (p.Name is { } name) spec = spec with { Name = name };
        var ship = new Ship(p.Id, spec, p.Faction, Place(w, p.Near, p.Position), p.Heading ?? Vec3.Ahead)
        {
            Captain = p.Captain, Order = p.Order is { } order ? order with { Target = Id(w, order.Target) } : null
        };
        ship.Hull *= p.Hull;
        foreach (var part in ship.Parts) if (p.Out?.Contains(part.Id) == true) (part.Condition, part.Wrecked) = (0, true);
        w.ships.Add(ship);
        w.Report(EventKind.ShipArrived, p.Id);
    }

    // ---- Every moment ----

    internal static void Run(World w)
    {
        if (w.Mission is not { Ending: null } m) return;
        for (var i = 0; i < m.waiting.Count && m.Ending is null; i++)
        {
            var (at, action) = m.waiting[i];
            if (at > w.Time) continue;
            m.waiting.RemoveAt(i--);
            Do(w, m, action);
        }
        Speak(w, m);
        if (m.Ending is not null || w.Time % Interval != 0) return;
        foreach (var trigger in m.Mission.Triggers)
        {
            if (m.Ending is not null) return;
            var before = m.fired.TryGetValue(trigger.Id, out var last);
            if (before && (trigger.Every is not { } every || w.Time - last < every * World.TicksPerSecond)) continue;
            if (!Holds(w, m, trigger.When, before ? last : -1)) continue;
            m.fired[trigger.Id] = w.Time;
            Begin(w, m, trigger.Do);
        }
        if (m.Hold is { } id && m.Mission.Holds!.First(h => h.Id == id).When is { } still && !Holds(w, m, still)) (m.Hold, m.HeldBack) = (null, null);
        Converse(w, m);
        OfferTopics(w, m);
    }

    private static void Speak(World w, MissionState m)
    {
        if (m.Speaking is not null && w.Time < m.SpeakingUntil) return;
        m.Speaking = null;
        if (m.toSay.Count == 0) return;
        var line = m.Speaking = m.toSay[0];
        m.toSay.RemoveAt(0);
        m.SpeakingUntil = w.Time + (int)(ReadingTime(line.Text) * World.TicksPerSecond);
        w.Report(EventKind.Said, "", line.Who, line.Text, line.Alarm ? 1 : 0);
    }

    /// <summary>The player has read the line and wants the next.</summary>
    internal static string? Continue(World w)
    {
        if (w.Mission is { Speaking: not null } m) m.SpeakingUntil = w.Time;
        return null;
    }

    // ---- Conversations ----

    private static Conversation Open(MissionState m) => m.Mission.Conversations!.First(c => c.Id == m.Conversation);

    /// <summary>Moves to a part of a conversation, or with none, ends it.</summary>
    private static void GoTo(World w, MissionState m, string? conversation, string? part)
    {
        m.replies.Clear();
        (m.Conversation, m.Part, m.PatienceUntil) = part is null ? (null, null, null) : (conversation, part, (int?)null);
        if (part is null) return;
        foreach (var line in Open(m).Parts.First(p => p.Id == part).Lines)
            if (line.When is null || Holds(w, m, line.When)) m.toSay.Add(new(line.Who, line.Text, line.Alarm));
    }

    /// <summary>Once the others have spoken, finds what the player can say.</summary>
    private static void Converse(World w, MissionState m)
    {
        if (m.Conversation is null) return;
        var open = Open(m);
        if (open.With is { } with && w.FindShip(Id(w, with)) is not { Destroyed: false } || w.FindShip(w.Player) is not { Destroyed: false }) { GoTo(w, m, null, null); return; }
        m.replies.Clear();
        if (m.SomeoneSpeaks) { m.PatienceUntil = null; return; } // no one is waiting for the captain yet
        var part = open.Parts.First(p => p.Id == m.Part);
        foreach (var c in part.Replies ?? [])
            if ((c.Again || !WasSaid(w, c.Id, -1)) && (c.When is null || Holds(w, m, c.When))) m.replies.Add(c);
        if (m.replies.Count == 0) { GoTo(w, m, m.Conversation, part.To); return; }
        if (part.Patience is not { } patience) return;
        m.PatienceUntil ??= w.Time + (int)(patience * World.TicksPerSecond);
        if (w.Time >= m.PatienceUntil) Take(w, m, part.Replies!.First(c => c.Id == part.Silence));
    }

    internal static string? Say(World w, Ship ship, string reply)
    {
        if (w.Mission is not { Ending: null } m || ship.Id != w.Player || m.replies.Find(c => c.Id == reply) is not { } choice) return "that cannot be said now";
        Take(w, m, choice);
        return null;
    }

    private static void Take(World w, MissionState m, Choice choice)
    {
        var (id, with) = (m.Conversation, Open(m).With);
        w.Report(EventKind.Replied, w.Player!, with, choice.Id);
        if (choice.Tone is { } tone && w.FindShip(Id(w, with)) is { } other) Comms.React(w, other, w.FindShip(w.Player)!, tone);
        GoTo(w, m, null, null);
        Begin(w, m, choice.Do);
        // What was just said may have ended the mission.
        if (m.Ending is null) GoTo(w, m, id, choice.To);
    }

    /// <summary>Asks an officer what they think.</summary>
    internal static string? Ask(World w, Ship ship, string who)
    {
        if (w.Mission is not { Ending: null } m || ship.Id != w.Player || !m.advisers.Contains(who)) return $"{who} has nothing to add";
        if (m.SomeoneSpeaks) return "someone is still speaking";
        m.toSay.Add(new(who, m.Mission.Counsel!.First(c => c.Who == who && (c.When is null || Holds(w, m, c.When))).Text));
        m.replies.Clear();
        return null;
    }

    /// <summary>Does actions in order; those that wait are put aside.</summary>
    private static void Begin(World w, MissionState m, IReadOnlyList<MissionAction>? actions)
    {
        foreach (var action in actions ?? [])
            if (action.After > 0) m.waiting.Add((w.Time + (int)(action.After * World.TicksPerSecond), action));
            else if (m.Ending is null) Do(w, m, action);
    }

    private static void OfferTopics(World w, MissionState m)
    {
        w.topics.Clear();
        m.advisers.Clear();
        if (m.Ending is not null) return;
        foreach (var c in m.Mission.Counsel ?? [])
            if (!m.advisers.Contains(c.Who) && (c.When is null || Holds(w, m, c.When))) m.advisers.Add(c.Who);
        foreach (var t in m.Mission.Topics ?? [])
            if ((t.Again || !WasSaid(w, t.Id, -1)) && (t.When is null || Holds(w, m, t.When))) w.topics.Add(new(t.Id, t.To ?? "", t.Words, t.Tone));
    }

    private static void Do(World w, MissionState m, MissionAction a)
    {
        // Urgent news goes before the rest, but no one is cut off.
        if (a.Say is { } line)
        {
            m.toSay.Insert(line.Alarm ? m.toSay.TakeWhile(x => x.Alarm).Count() : m.toSay.Count, line);
            m.replies.Clear(); // until they have finished
        }
        if (a.Report is { } report)
        {
            m.reports.Add(report);
            w.Report(EventKind.Reported, "", report.Who, report.Title);
        }
        foreach (var (id, state) in a.Objectives ?? new Dictionary<string, ObjectiveState>())
        {
            if (m.objectives[id] == state) continue;
            m.objectives[id] = state;
            w.Report(EventKind.ObjectiveChanged, "", state.ToString(), m.Mission.Objectives!.First(o => o.Id == id).Text);
        }
        foreach (var (name, value) in a.Set ?? new Dictionary<string, double>()) m.variables[name] = value;
        foreach (var (name, value) in a.Add ?? new Dictionary<string, double>()) m.variables[name] += value;
        if (a.Spawn is { } later)
        {
            if (m.Mission.Bodies?.FirstOrDefault(b => b.Id == later) is { } body) Bring(w, body);
            else Bring(w, m.Mission.Ships.First(s => s.Id == later));
        }
        if (a.Stance is { } change && Ready(change.Of) is { } captain && w.Player is { } player) Comms.StanceOf(w, captain, player).Move(change);
        // The rest is an order like any other, so a ship that cannot obey does not.
        if (a.Order is { } o && Ready(o.Ship) is { } ordered) Reducer.Apply(w, new SetOrder(ordered.Id, new Order(o.Kind, Id(w, o.Target), o.Distance, o.Tone)));
        if (a.Shields is { } s && Ready(s.Ship) is { } shielded) Reducer.Apply(w, new SetShields(shielded.Id, s.Raised));
        if (a.Tow is { } t && Ready(t.Ship) is { } towed) Reducer.Apply(w, new AcceptTow(towed.Id, Id(w, t.By)));
        if (a.Currents is { } flowing) m.Currents = flowing;
        if (a.Talk is { } talk)
        {
            // One conversation at a time.
            if (m.Conversation is not null) m.waiting.Add((w.Time + World.TicksPerSecond, a));
            else GoTo(w, m, talk, m.Mission.Conversations!.First(c => c.Id == talk).Parts[0].Id);
        }
        if (a.End is { } end)
        {
            // Whoever is speaking finishes first.
            if (m.SomeoneSpeaks) m.waiting.Add((w.Time + 1, a));
            else Finish(w, m, end);
        }

        Ship? Ready(string id) => w.FindShip(Id(w, id)) is { Destroyed: false, Surrendered: false } ship ? ship : null;
    }

    private static void Finish(World w, MissionState m, string id)
    {
        var ending = m.Mission.Endings.First(e => e.Id == id);
        m.Outcome = [.. ending.Lines.Where(l => l.When is null || Holds(w, m, l.When)).Select(l => new Line(l.About, l.Text))];
        (m.Ending, m.Hold, m.HeldBack) = (id, null, null);
        GoTo(w, m, null, null);
        m.advisers.Clear();
        m.waiting.Clear();
        w.topics.Clear();
        w.Report(EventKind.MissionEnded, "", id, ending.Title);
    }

    // ---- Holds ----

    /// <summary>True if an officer stops this order of the player's until they are
    /// answered.</summary>
    internal static bool Stops(World w, Ship ship, IShipCommand command)
    {
        if (w.Mission is not { Ending: null, Mission.Holds: { } holds } m || ship.Id != w.Player || Attacked(w, ship, command) is not { } victim) return false;
        foreach (var hold in holds)
        {
            if (hold.Against != victim || m.overridden.Contains(hold.Id) || hold.When is not null && !Holds(w, m, hold.When)) continue;
            m.HeldBack = command;
            if (m.Hold == hold.Id) return true;
            m.Hold = hold.Id;
            w.Report(EventKind.HoldRaised, "", hold.Who, hold.Text);
            return true;
        }
        return false;
    }

    /// <summary>The ship an order would attack, if it is an attack.</summary>
    private static string? Attacked(World w, Ship ship, IShipCommand command) => command switch
    {
        OpenFire { Weapons: WeaponType.Tractor } when w.FindShip(ship.Target)?.TowedBy == ship.Id => null,
        OpenFire or Launch or Board => ship.Target,
        SetTarget c when ship.firing.Count > 0 => c.Target,
        SetManeuver { Kind: ManeuverKind.Ram } c => c.Target,
        _ => null
    };

    internal static string? Answer(World w, Ship ship, bool goAhead)
    {
        if (w.Mission is not { Hold: { } id } m || ship.Id != w.Player) return "no one is waiting for an answer";
        var (hold, order) = (m.Mission.Holds!.First(h => h.Id == id), m.HeldBack!);
        (m.Hold, m.HeldBack) = (null, null);
        w.Report(EventKind.HoldAnswered, "", hold.Who, goAhead ? hold.Override : hold.Respect);
        if (goAhead) m.overridden.Add(id);
        Begin(w, m, goAhead ? hold.OnOverride : hold.OnRespect);
        if (goAhead) Reducer.Apply(w, order);
        return null;
    }

    // ---- Conditions ----

    private static string? Id(World w, string? id) => id == MissionFile.PlayerShip ? w.Player : id;

    /// <summary>True if everything in a condition is. Things that happened count
    /// from when the trigger last fired.</summary>
    private static bool Holds(World w, MissionState m, Condition c, int from = -1)
    {
        if (c.All is { } all && !all.All(x => Holds(w, m, x, from))) return false;
        if (c.Any is { } any && !any.Any(x => Holds(w, m, x, from))) return false;
        if (c.Not is { } not && Holds(w, m, not, from)) return false;
        if (c.Quiet is { } quiet && quiet == m.Talking) return false;
        if (c.Talking is { } talking && talking != m.Conversation && talking != $"{m.Conversation}.{m.Part}") return false;
        if (c.After is { } seconds && w.Seconds < seconds) return false;
        if (c.Fired is { } earlier && !m.fired.ContainsKey(earlier)) return false;
        if (c.Since is { } since && (!m.fired.TryGetValue(since.Trigger, out var at) || w.Time - at < since.Seconds * World.TicksPerSecond)) return false;
        if (c.Distance is { } d)
        {
            if (w.Find(Id(w, d.From)) is not { } one || w.Find(Id(w, d.To)) is not { } two) return false;
            var gap = Math.Max(0, one.Position.DistanceTo(two.Position) - (one is Ship ? 0 : one.Radius) - (two is Ship ? 0 : two.Radius));
            if (d.Under is { } under && gap >= under || d.Over is { } over && gap <= over) return false;
        }
        var us = w.FindShip(w.Player);
        if (c.Scanned is { } scanned && us?.contacts.Exists(x => x.Id == scanned && x.Scanned) != true) return false;
        if (c.Sees is { } seen && us?.Sees(seen) != true) return false;
        if (c.Said is { } topic && !WasSaid(w, topic, from)) return false;
        if (c.Hailed is { } h && !Happened(w, from, e => e.Kind == EventKind.Hailed && e.Ship == w.Player && e.Other == h.To && (h.Tone is null || e.Detail == h.Tone.ToString()))) return false;
        if (c.Answered is { } a && !Happened(w, from, e => e.Kind == EventKind.Answered && e.Ship == a.From && e.Other == w.Player && e.Detail == a.Reply.ToString())) return false;
        if (c.Attacked is { } k && !Happened(w, from, e => e.Kind is EventKind.ShieldHit or EventKind.HullHit or EventKind.Boarded && e.Ship == Id(w, k.Ship) && (k.By is null || e.Other == Id(w, k.By)))) return false;
        if (c.Event is { } v && !Happened(w, from, e => e.Kind == v.Kind && (v.Ship is null || e.Ship == Id(w, v.Ship)) && (v.Other is null || e.Other == Id(w, v.Other)) && (v.Detail is null || string.Equals(e.Detail, v.Detail, StringComparison.OrdinalIgnoreCase)))) return false;
        if (c.Ship is { } s && !Fits(w, s)) return false;
        if (c.Part is { } p && w.FindShip(Id(w, p.Ship))?.Parts.FirstOrDefault(x => x.Id == p.Id)?.Works != p.Works) return false;
        if (c.Power is { } q && (w.FindShip(Id(w, q.Ship)) is not { } powered || !new Limits(null, q.AtLeast, q.AtMost).Allow(powered.power[q.System]))) return false;
        if (c.Speed is { } pace && (w.FindShip(Id(w, pace.Ship)) is not { } moving || !new Limits(null, pace.AtLeast, pace.AtMost).Allow(moving.Velocity.Length))) return false;
        if (c.Stance is { } view)
        {
            if (w.FindShip(view.Of) is not { } captain) return false;
            var first = w.factions[captain.Faction].FirstStance;
            var (fear, trust, standing) = captain.stances.TryGetValue(w.Player ?? "", out var stance) ? (stance.Fear, stance.Trust, stance.Standing) : (first.Fear, first.Trust, first.Standing);
            if (view.Fear?.Allow(fear) == false || view.Trust?.Allow(trust) == false || view.Standing?.Allow(standing) == false) return false;
        }
        if (c.Escalation is { } ladder && EscalationWith(w, ladder.With) < ladder.AtLeast) return false;
        if (c.Variables is { } variables && !variables.All(x => x.Value.Allow(m.variables[x.Key]))) return false;
        if (c.StandingOrders is { } orders && !orders.All(x => m.standingOrders[x.Key] == x.Value)) return false;
        return c.Objectives is not { } goals || goals.All(x => m.objectives[x.Key] == x.Value);
    }

    private static bool Fits(World w, ShipCheck s)
    {
        if (w.FindShip(Id(w, s.Id)) is not { } ship) return false;
        return (s.Destroyed is null || s.Destroyed == ship.Destroyed) && (s.Surrendered is null || s.Surrendered == ship.Surrendered)
            && (s.Taken is null || s.Taken == ship.Captor is not null) && (s.CanFight is null || s.CanFight == (ship.CanFight && !ship.Destroyed))
            && (s.ShieldsRaised is null || s.ShieldsRaised == ship.ShieldsRaised) && (s.EnginesWork is null || s.EnginesWork == ship.Working(SubsystemKind.Engines) > 0)
            && (s.HullAtMost is not { } most || ship.Hull <= ship.Spec.Hull * most);
    }

    private static bool WasSaid(World w, string topic, int from) =>
        Happened(w, from, e => e.Kind is EventKind.Hailed or EventKind.CrewOrdered or EventKind.Replied && e.Detail == topic);

    private static bool Happened(World w, int from, Predicate<SimEvent> what)
    {
        for (var i = w.events.Count - 1; i >= 0 && w.events[i].Tick > from; i--) if (what(w.events[i])) return true;
        return false;
    }
}
