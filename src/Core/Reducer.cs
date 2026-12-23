// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>
/// The only place that changes game state. Commands the rules do not allow at
/// the current moment change nothing.
/// </summary>
internal static class Reducer
{
    public static void Apply(GameState s, ICommand command)
    {
        switch (command)
        {
            case SetOrder c: SetOrder(s, c.Value); break;
            case BeginWatch _: BeginWatch(s); break;
            case ToBriefing _: s.Scene = Scene.Briefing; break;
            case Ask c: Ask(s, c.Who); break;
            case ChooseProposal c: ChooseProposal(s, c.Plan); break;
            case Observe c: Observe(s, c.Site); break;
            case Guess c: Guess(s, c.Glyph, c.Meaning); break;
            case Check _: Check(s); break;
            case LeaveAway _: LeaveAway(s); break;
            case Power c: SetPower(s, c.System, c.Change); break;
            case Tick _: Tick(s); break;
            case Hail c: Hail(s, c.Tone); break;
            case SetPosture c: SetPosture(s, c.Level); break;
            case RespectHold _: RespectHold(s); break;
            case OverrideHold _: OverrideHold(s); break;
            case Decide c: if (CanAct(s) && Rules.CanDecide(s, c.Approach).Ok) Decide(s, c.Approach); break;
            case Execute c: Execute(s, c.Choice); break;
            case ToTag _: ToTag(s); break;
            default: throw new ArgumentException($"Unknown command {command.GetType().Name}");
        }
    }

    // ---- Before the standoff ----

    private static void SetOrder(GameState s, StandingOrder order)
    {
        if (s.Scene != Scene.Orders) return;
        switch (order)
        {
            case StandingOrder.Wake or StandingOrder.Log: s.SignalOrder = order; break;
            case StandingOrder.Hail or StandingOrder.Shields: s.VesselOrder = order; break;
            case StandingOrder.LongRange or StandingOrder.Survey: s.SensorOrder = order; break;
        }
    }

    private static void BeginWatch(GameState s)
    {
        s.Scene = Scene.Watch;
        AddClue(s, Clue.Turbulence);
        if (s.SignalOrder == StandingOrder.Log) { s.Clock += 95; s.Budget = 180; }
        else s.Clock += 5;
        s.decisions.Add("Standing orders: "
            + (s.SignalOrder == StandingOrder.Wake ? "wake the captain for unknown signals" : "log unknown signals until morning")
            + "; " + (s.VesselOrder == StandingOrder.Shields ? "raise shields for unknown vessels" : "hail unknown vessels first")
            + "; sensors on " + (s.SensorOrder == StandingOrder.LongRange ? "long-range watch" : "survey sweep") + ".");
        Note(s, "Watch detects structured light and radio from Selir.");
    }

    private static void Ask(GameState s, Officer who)
    {
        if (s.Scene != Scene.Briefing || s.asked.Contains(who) || s.Budget < Rules.AskCost) return;
        if (!Data.Answers.TryGetValue(who, out var answer)) return;
        s.asked.Add(who);
        Spend(s, Rules.AskCost);
        s.facts.Add(answer.Fact);
    }

    private static void ChooseProposal(GameState s, Plan plan)
    {
        if (s.Scene != Scene.Briefing) return;
        var p = Data.Proposals[plan];
        s.Plan = plan;
        AddTrust(s, p.By, 8);
        AddTrust(s, p.Objector, -5);
        s.Clock += 10;
        s.decisions.Add($"Chose {Data.Officers[p.By].LastName}'s plan: {p.Title.ToLowerInvariant()}, over {Data.Officers[p.Objector].LastName}'s objection.");
        Note(s, $"Plan adopted: {p.Title}.");
        s.Scene = Scene.Away;
    }

    private static void Observe(GameState s, Site id)
    {
        if (s.Scene != Scene.Away || s.observed.Contains(id) || Rules.OutOfReach(s, id)) return;
        var site = Data.Sites[id];
        var cost = Rules.ObserveCost(s, id);
        if (s.Budget < cost) return;
        Spend(s, cost);
        s.observed.Add(id);
        s.Exposure = Clamp(s.Exposure + Rules.ObserveRisk(s, id));
        if (site.Fact is { } fact) s.facts.Add(fact);
        Note(s, $"Observed: {site.Name}.");
        if (s.Plan == Plan.Strict && s.Exposure >= 70 && !s.Extracted)
        {
            s.Extracted = true;
            Note(s, "Exposure limit reached. Vance's rule pulls the team back from the inner city.");
        }
        if (s.Exposure >= 100 && !s.Seen)
        {
            s.Seen = true;
            AddMorale(s, -5);
            Note(s, "A Seliri child saw the team's outline in the dusk. Word will reach Sael.");
        }
    }

    private static void Guess(GameState s, Glyph glyph, Meaning? meaning)
    {
        if (s.Scene != Scene.Away || s.locked.Contains(glyph)) return;
        if (meaning is { } m) s.guesses[glyph] = m;
        else s.guesses.Remove(glyph);
    }

    private static void Check(GameState s)
    {
        if (s.Scene != Scene.Away || s.Budget < Rules.CheckCost) return;
        Spend(s, Rules.CheckCost);
        foreach (var glyph in Rules.SeenGlyphs(s).Except(s.locked).ToList())
        {
            if (s.guesses.TryGetValue(glyph, out var guess) && guess == Data.Glyphs[glyph].Truth) s.locked.Add(glyph);
            else s.guesses.Remove(glyph);
        }
        s.Language = s.locked.Count * 25;
        Note(s, $"Hypothesis board checked: {s.Language}% of observed glyphs understood.");
    }

    private static void LeaveAway(GameState s)
    {
        if (s.Scene != Scene.Away) return;
        s.Scene = Scene.Standoff;
        s.decisions.Add($"Away work ended with exposure at {Rules.Round(s.Exposure)}%{(s.Seen ? ", and the team was seen" : "")}; light-language {s.Language}% decoded.");
        var shieldsFirst = s.VesselOrder == StandingOrder.Shields;
        var survey = s.SensorOrder == StandingOrder.Survey;
        var st = new Standoff
        {
            Fear = shieldsFirst ? 40 : 20,
            AuricTrust = shieldsFirst ? 20 : 35,
            Face = 60,
            Dravec = survey ? 20 : 10,
        };
        st.power[ShipSystem.Shields] = 3;
        st.power[ShipSystem.Sensors] = survey ? 4 : 3;
        st.power[ShipSystem.Comms] = survey ? 2 : 3;
        st.power[ShipSystem.Tactical] = 3;
        s.Standoff = st;
        Say(st, "Calder", "Contact. An Auric vessel is dropping out of the current near Orr. Transponder reads the Gilded Oath."
            + (survey ? "" : " Long-range watch caught her early; we have a few minutes in hand."), EventKind.Alert);
        if (shieldsFirst) Say(st, "Vance", "Shields raised automatically under standing orders. They will have seen that.");
    }

    // ---- The standoff ----

    /// <summary>True while the standoff is open and no Charter hold is waiting.</summary>
    private static bool CanAct(GameState s) => s.Standoff is { Decided: false, Hold: false };

    private static void SetPower(GameState s, ShipSystem system, int change)
    {
        if (s.Standoff is not { Decided: false } st) return;
        var value = st.power[system] + change;
        if (value is < 0 or > Rules.MaxSystemPower) return;
        if (change > 0 && Rules.TotalPower(st) >= Rules.MaxPower) return;
        st.power[system] = value;
    }

    private static void Tick(GameState s)
    {
        if (!CanAct(s) || s.Scene != Scene.Standoff) return;
        var st = s.Standoff!;
        st.Time++;
        s.Clock++;

        if (st.Time == 1) Say(st, "Vance", "Message to the Council is on its way. Round trip should be under twenty minutes.");
        if (st.Time == 4) Say(st, "Hask", "Concord vessel. I am Severin Hask, Margrave of the Outer Marches, aboard the Gilded Oath. We have business at this moon. I trust we may conduct ours without inconvenience.", EventKind.Auric);
        if (st.Time >= 12) ReadWreck(s, st);
        if (st.Time >= 24) DecodeIntercept(s, st);
        if (st.Time == 30)
        {
            AddClue(s, Clue.SlowMessage);
            Say(st, "Vance", "No reply from the Council. The relay shows our message still in transit. Aether latency is six times normal.");
            Say(st, "Oduya", "Six times? The currents out here were clean on the last survey.");
        }
        BuildPressure(s, st);
    }

    private static void ReadWreck(GameState s, Standoff st)
    {
        if (s.clues.Contains(Clue.Drive)) return;
        if (st.power[ShipSystem.Sensors] >= 3)
        {
            AddClue(s, Clue.Drive);
            Say(st, "Ilsk", "Survey lab report. The object on Orr is a ship, and it left the Aether violently. I don't recognize the failure pattern. Nobody here does.");
        }
        else if (!st.WarnedSensors)
        {
            st.WarnedSensors = true;
            Say(st, "Ilsk", "The lab needs more sensor power to read the wreck.");
        }
    }

    private static void DecodeIntercept(GameState s, Standoff st)
    {
        if (s.facts.Contains(Fact.SecretDeal)) return;
        var needed = st.power[ShipSystem.Comms] >= 4 ? 25 : 50;
        if (s.Language >= needed)
        {
            s.facts.Add(Fact.SecretDeal);
            Say(st, "Desmet", "I've decoded an Ithren channel. The Lantern Council has an agreement with the Throne, and the Chorus doesn't know. For the Seliri, that's about the worst thing a city can do.", EventKind.Alert);
        }
        else if (!st.PartialDecode)
        {
            st.PartialDecode = true;
            Say(st, "Desmet", "There's light-traffic between Ithren and the Oath I can't read. Either my model of the language is too thin, or I need more power on comms.");
        }
    }

    /// <summary>Dravec pushes Hask to fire. At 100 the Oath arms; ten ticks later it fires.</summary>
    private static void BuildPressure(GameState s, Standoff st)
    {
        var rise = 0.5m;
        if (st.Fear > 60) rise += 0.8m;
        if (st.Face < 40) rise += 1m;
        if (st.AuricTrust > 50) rise -= 0.4m;
        if (st.Posture >= 2) rise += 0.5m;
        st.Dravec = Clamp(st.Dravec + rise);

        if (st.Dravec >= 100 && !st.Armed)
        {
            st.Armed = true;
            st.ArmedTime = st.Time;
            Say(st, "Calder", "Their weapons are charging. Dravec has the deck, or near enough. Ten seconds, Captain.", EventKind.Alert);
        }
        if (st.Armed && st.Time - st.ArmedTime >= 10)
        {
            var shields = st.power[ShipSystem.Shields];
            Say(st, "Calder", "They've fired on us.", EventKind.Alert);
            AddMorale(s, shields >= 4 ? -3 : -10);
            s.Defensive = true;
            s.decisions.Add($"Let the standoff drift until the Gilded Oath opened fire (shields at {shields}).");
            Decide(s, Approach.Force);
        }
    }

    private static void Hail(GameState s, HailTone tone)
    {
        if (!CanAct(s) || !s.Standoff!.hails.Add(tone)) return;
        var st = s.Standoff;
        switch (tone)
        {
            case HailTone.Courteous:
                Shift(st, trust: 8, face: 5);
                Say(st, "You", "Margrave, this is the captain of the Meridian. We would be glad to conduct our business without inconvenience to anyone.");
                Say(st, "Hask", "Courtesy noted, Captain. It is rarer out here than it should be.", EventKind.Auric);
                break;
            case HailTone.Purpose:
                Shift(st, trust: 3);
                Say(st, "You", "May I ask what brings the Throne to so quiet a moon?");
                Say(st, "Hask", "A derelict of uncertain origin. The Throne's interests are its own affair. I will say this much: it is not greed that brings me.", EventKind.Auric);
                break;
            case HailTone.Claim:
                Shift(st, fear: 8, face: -8, trust: -6, dravec: 6);
                Say(st, "You", "This system is under Concord survey. I must ask you to stand off from Orr.");
                Say(st, "Hask", "The Concord claims a great many things it cannot hold.", EventKind.Auric);
                break;
            case HailTone.Accord:
                Say(st, "You", "Margrave, I propose we put our terms in writing before either of us touches that wreck.");
                if (st.AuricTrust >= 40)
                {
                    st.AccordOpen = true;
                    Shift(st, trust: 5);
                    Say(st, "Hask", "A written accord. Yes. Words bind, Captain, where ships merely threaten. Name your terms when you are ready.", EventKind.Auric);
                }
                else
                {
                    Shift(st, face: -5);
                    Say(st, "Hask", "We have barely exchanged names. Accords come after trust, not before.", EventKind.Auric);
                    st.hails.Remove(HailTone.Accord); // The captain may ask again.
                }
                break;
        }
    }

    private static void SetPosture(GameState s, int level)
    {
        if (!CanAct(s)) return;
        var st = s.Standoff!;
        if (level == 1 && st.Posture < 1)
        {
            st.Posture = 1;
            Shift(st, fear: 10, trust: 2, dravec: 5);
            Say(st, "Calder", "Helm has us between the Oath and the moon. Shields steady.");
        }
        else if (level == 2 && st.Posture < 2)
        {
            st.Posture = 2;
            Shift(st, fear: 20, trust: -10, face: -10, dravec: 10);
            Say(st, "You", "Gilded Oath, any approach to the wreck will be treated as hostile.");
            Say(st, "Hask", "A warning. How very Concordian, to threaten while speaking of law.", EventKind.Auric);
        }
        else if (level == 3 && st.power[ShipSystem.Tactical] >= Rules.TacticalToFire)
        {
            if (st.HoldUsed) { Decide(s, Approach.Force); return; }
            st.Hold = st.HoldUsed = true;
            Say(st, "Ilsk", "Captain, I am invoking a Charter hold. Firing on a ship over a pre-contact world waits for the Council.", EventKind.Alert);
            Say(st, "Vance", "The Council can't hear us right now, Director.");
        }
    }

    private static void RespectHold(GameState s)
    {
        if (s.Standoff is not { Hold: true } st) return;
        st.Hold = false;
        AddTrust(s, Officer.Ilsk, 8);
        AddTrust(s, Officer.Calder, 4);
        AddTrust(s, Officer.Vance, -3);
        s.decisions.Add("Respected Ilsk's Charter hold.");
        Say(st, "Ilsk", "Thank you, Captain. I know what it cost.");
    }

    private static void OverrideHold(GameState s)
    {
        if (s.Standoff is not { Hold: true } st) return;
        st.Hold = false;
        s.CharterBreach = true;
        AddTrust(s, Officer.Ilsk, -20);
        AddTrust(s, Officer.Vance, 5);
        AddMorale(s, -3);
        s.decisions.Add("Overrode Ilsk's Charter hold. A formal breach goes into the log.");
        Say(st, "Ilsk", "So noted. It will be in my report, Captain. All of it.", EventKind.Alert);
        Decide(s, Approach.Force);
    }

    // ---- Decision and ending ----

    private static void Decide(GameState s, Approach approach)
    {
        s.Standoff!.Decided = true;
        s.Approach = approach;
        var (label, trust) = approach switch
        {
            Approach.Hidden => ("stay hidden and act quietly",
                new[] { (Officer.Ilsk, 6), (Officer.Desmet, -6) }),
            Approach.Sanctioned => ("make sanctioned contact on the captain's authority",
                [(Officer.Desmet, 8), (Officer.Ilsk, -6), (Officer.Vance, -2)]),
            Approach.Expose => ("expose Ithren's secret",
                [(Officer.Desmet, 6), (Officer.Vance, -4)]),
            Approach.Accord => ("negotiate a written accord with Hask",
                [(Officer.Vance, 4), (Officer.Calder, 4), (Officer.Ilsk, 2)]),
            _ when s.Defensive => ("answer the Gilded Oath's attack",
                [(Officer.Calder, 4)]),
            _ => ("use force against the Gilded Oath",
                [(Officer.Calder, -4), (Officer.Vance, 4), (Officer.Arvo, -4)]),
        };
        foreach (var (who, change) in trust) AddTrust(s, who, change);
        s.decisions.Add($"Approach: {label}.");
        Note(s, $"Approach decided: {label}.");
        s.Scene = Scene.Execute;
    }

    private static void Execute(GameState s, Execution choice)
    {
        if (s.Scene != Scene.Execute) return;
        var option = Rules.ExecutionOptions(s).FirstOrDefault(o => o.Id == choice);
        if (option is null || option.Blocked is not null) return;
        s.Execution = choice;
        s.decisions.Add($"Execution: {option.Title.ToLowerInvariant()}.");

        var outcome = Endings.For(s, choice);
        AddMorale(s, outcome.Morale);
        foreach (var (who, change) in outcome.Trust ?? []) AddTrust(s, who, change);
        if (outcome.Wreck) AddClue(s, Clue.Logs);
        s.Ending = new Ending(outcome.Title, outcome.Seliri, outcome.Auric,
            s.CharterBreach ? "Formally breached: you overrode the Director's Charter hold." : outcome.Charter,
            outcome.Wreck, Endings.CrewMood(s.Morale));
        Note(s, $"Episode resolved: {outcome.Title}.");
        s.Scene = Scene.Resolution;
    }

    private static void ToTag(GameState s)
    {
        if (s.Scene != Scene.Resolution) return;
        s.Scene = Scene.Tag;
        AddClue(s, Clue.Dropout);
    }

    // ---- Small helpers ----

    private static int Clamp(int value) => Math.Clamp(value, 0, 100);
    private static decimal Clamp(decimal value) => Math.Clamp(value, 0m, 100m);

    private static void Spend(GameState s, int minutes) { s.Budget -= minutes; s.Clock += minutes; }
    private static void Note(GameState s, string text) => s.log.Add(new(s.Clock, text));
    private static void AddClue(GameState s, Clue clue) { if (!s.clues.Contains(clue)) s.clues.Add(clue); }
    private static void AddTrust(GameState s, Officer who, int change) => s.trust[who] = Clamp(s.trust[who] + change);
    private static void AddMorale(GameState s, int change) => s.Morale = Clamp(s.Morale + change);

    private static void Say(Standoff st, string who, string text, EventKind kind = EventKind.Normal) =>
        st.events.Add(new(st.Time, who, text, kind));

    private static void Shift(Standoff st, int fear = 0, int trust = 0, int face = 0, int dravec = 0)
    {
        st.Fear = Clamp(st.Fear + fear);
        st.AuricTrust = Clamp(st.AuricTrust + trust);
        st.Face = Clamp(st.Face + face);
        st.Dravec = Clamp(st.Dravec + dravec);
    }
}
