// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>Plays the First Light mission to each of its endings, giving only the
/// orders a player could.</summary>
public class FirstLightTests
{
    private static Session Begin(string vessel = "hail", string sensors = "survey", double theirHull = 1)
    {
        var (mission, packages) = MissionFile.Load(Path.Combine(AppContext.BaseDirectory, "missions", "first-light.json"), [Path.Combine(AppContext.BaseDirectory, "packages")]);
        // An Oath without shields makes a victory certain, to see its ending.
        mission = mission with { Ships = [.. mission.Ships.Select(s => s.Id == "oath" ? s with { Hull = theirHull, Out = theirHull < 1 ? ["shield-emitter"] : null } : s)] };
        var session = new Session();
        session.Send(new StartMission(mission, packages.ToDictionary(p => p.Key, p => p.Value.Ship), new Dictionary<string, string> { ["vessel"] = vessel, ["sensors"] = sensors }));
        Assert.DoesNotContain(session.World.Events, e => e.Kind == EventKind.Refused);
        return session;
    }

    private static bool Fired(Session s, string trigger) => s.World.Mission!.Fired.ContainsKey(trigger);
    private static Stance Hask(Session s) => s.World.FindShip("oath")!.Stances["meridian"];

    /// <summary>Runs to the end of the mission and checks that a replay agrees.</summary>
    private static Session EndsAs(Session s, string ending, double atLeast = 240)
    {
        s.Until(() => s.World.Mission!.Ending is not null, 1500);
        Assert.Equal(ending, s.World.Mission!.Ending);
        Assert.True(s.World.Mission.Outcome.Count >= 3);
        Assert.Equal(s.World.Mission.Outcome.Count, s.World.Mission.Outcome.Select(l => l.Who).Distinct().Count());
        Assert.DoesNotContain(s.World.Events, e => e.Kind == EventKind.Refused && e.Ship == "meridian");
        Assert.Equal(s.DescribeWorld(), Session.Load(s.SaveCommands()).DescribeWorld());
        TestContext.Current.TestOutputHelper?.WriteLine($"{ending}: {s.World.Seconds:0} s, trust {Hask(s).Trust}, dravec {s.World.Mission.Variables["dravec"]:0}");
        Assert.InRange(s.World.Seconds, atLeast, 1800);
        return s;
    }

    private static string About(Session s, string who) => s.World.Mission!.Outcome.First(l => l.Who == who).Text;

    /// <summary>Goes to the wreck, finds the recorder and has it read.</summary>
    private static Session Discover(Session s, string approach = "a-fast") =>
        Wait(s.Reply(approach).Visit("wreck").Order("sweep").Visit("recorder").Order("entries"), "read-recorder");
    private static Session Wait(Session s, string trigger) { s.Until(() => Fired(s, trigger), 600); return s; }
    private static Session Meet(Session s, params string[] replies)
    {
        foreach (var reply in replies) s.Reply(reply);
        return Wait(s, "met");
    }
    private static Session Channel(Session s, params string[] replies)
    {
        s.Until(() => !s.World.Mission!.Talking && s.World.Topics.Any(t => t.Id == "open-channel"), 200);
        s.Do(new Hail("meridian", "oath", Gesture.Question, "open-channel"));
        foreach (var reply in replies) s.Reply(reply);
        return s;
    }

    /// <summary>Finds the lamp on Orr and reads it.</summary>
    private static Session Uncover(Session s) => Wait(Wait(s.Order("listen"), "decoded").Visit("lamp"), "proof");

    private static Session MakeFriends() => Channel(Wait(Meet(Discover(Begin()), "f-welcome", "f-people", "f-same"), "at-the-wreck"), "h-show");

    [Fact]
    public void WatchingAndDoingNothingIsTheLongWatch()
    {
        var s = Begin();
        s.Reply("a-dark");
        EndsAs(s, "long-watch", 600);
        Assert.True(s.World.Mission!.Variables["seen"] == 0);
    }

    [Theory]
    [InlineData("seal", "quiet-ally")]
    [InlineData("share", "pragmatic-trade")]
    [InlineData("withdraw", "margraves-debt")]
    public void HonestyWithHaskLeadsToAnAccord(string term, string ending)
    {
        var s = MakeFriends().Reply("h-wreck").Reply("h-terms");
        EndsAs(s.Reply(term), ending);
        Assert.Equal(ObjectiveState.Done, s.World.Mission!.Objectives["peace"]);
        Assert.StartsWith("Both crews", About(s, "The recorder"));
    }

    [Fact]
    public void HaskSignsNothingWithSomeoneWhoToldHimNothing()
    {
        var s = Channel(Wait(Meet(Begin().Reply("a-fast"), "f-welcome", "f-later"), "at-the-wreck"), "h-wreck", "h-early");
        s.Until(() => s.World.Mission!.Replies.Count > 0, 60);
        Assert.DoesNotContain(s.World.Mission!.Replies, r => r.Id is "h-terms" or "h-show" or "h-honest");
        Assert.False(Fired(s, "settled"));
    }

    [Fact]
    public void KnowingAllOfItOpensTheSearchForTheOverdueShips()
    {
        var s = Uncover(MakeFriends().Reply("h-bye"));
        Channel(s, "h-honest", "h-terms", "search");
        EndsAs(s, "overdue", 400);
    }

    [Fact]
    public void ARecorderCanBeSoldInstead()
    {
        var s = Channel(Wait(Meet(Discover(Begin()), "f-why", "f-later"), "at-the-wreck"), "h-price", "h-name");
        s.Until(() => s.World.Mission!.Replies.Count > 0, 60);
        // The name opens the matter of Ithren without ever finding the lamp.
        Assert.Contains(s.World.Mission!.Replies, r => r.Id == "h-honest");
        Assert.DoesNotContain(s.World.Mission.Replies, r => r.Id == "h-show");
        Assert.Equal(0, s.World.Mission.Variables["candor"]);
    }

    [Theory]
    [InlineData("chorus", "c-names", "first-light", "no reasons")]
    [InlineData("chorus", "c-all", "first-light", "open light")]
    [InlineData("chorus", "c-fear", "first-light", "afraid of you")]
    [InlineData("ithren", "i-medicine", "second-patron", "two hands")]
    [InlineData("ithren", "i-silence", "second-patron", "bought a wreck")]
    public void WhatTheSeliriAreToldDecidesWhatTheyThink(string order, string reply, string ending, string result)
    {
        var s = Meet(Begin().Reply("a-fast"), "f-silent");
        Wait(s.Order("listen"), "decoded");
        // One can think again.
        s.Order(order).Reply(order == "ithren" ? "i-wait" : "c-wait").Order(order).Reply(reply);
        EndsAs(s, ending);
        Assert.Contains(result, About(s, "The Seliri"));
    }

    [Theory]
    [InlineData("tell", "truth-in-the-light")]
    [InlineData("evidence", "quiet-truth")]
    public void TheLampOnOrrHoldsIthrensSecret(string order, string ending)
    {
        var s = Uncover(Meet(Begin().Reply("a-fast"), "f-welcome", "f-knew", "f-discreet"));
        EndsAs(s.Order(order), ending);
        Assert.Contains(s.World.Mission!.Reports, r => r.Title == "Ithren's secret");
    }

    [Fact]
    public void GoingInDarkIsAPromiseToKeep()
    {
        var s = Begin().Reply("a-dark");
        s.Do(new SetTarget("meridian", "wreck"), new SetCourse("meridian", s.World.Find("wreck")!.Position - s.World.FindShip("meridian")!.Position, 0.4)).Run(60);
        Assert.Equal(0, s.World.Mission!.Variables["seen"]);
        s.Do(new SetManeuver("meridian", ManeuverKind.Intercept, "wreck")).Run(15);
        Assert.Equal(1, s.World.Mission.Variables["seen"]);
    }

    [Fact]
    public void ADiscoveryNeedsUsToGoThere()
    {
        var s = Begin().Run(1);
        s.Do(new Scan("meridian", "wreck"));
        Assert.Contains("within 6 km", s.World.Events[^1].Detail);
        Assert.Null(s.World.Find("recorder"));
    }

    [Fact]
    public void PeopleSpeakOneAtATimeAndLongEnoughToRead()
    {
        var s = EndsAs(Begin(), "long-watch", 600);
        var lines = s.World.Events.Where(e => e.Kind == EventKind.Said).ToList();
        Assert.True(lines.Count > 15);
        foreach (var (line, next) in lines.Zip(lines.Skip(1)))
            Assert.True((next.Tick - line.Tick) * World.Step >= Missions.ReadingTime(line.Detail!) - 0.1, line.Detail);
    }

    [Fact]
    public void OfficersAdviseAndDisagree()
    {
        var s = Begin();
        s.Until(() => s.World.Mission!.Replies.Count > 0, 60);
        var said = new[] { "Vance", "Ilsk" }.Select(who =>
        {
            s.Do(new Ask("meridian", who)).Run(0.1);
            var text = s.World.Mission!.Speaking!.Text;
            s.Until(() => s.World.Mission.Replies.Count > 0, 60);
            return text;
        }).ToList();
        Assert.Contains("fast", said[0]);
        Assert.Contains("dark", said[1]);
    }

    /// <summary>Hours of dawdling, so that Dravec has time to lose his temper.</summary>
    private static Session Anger(Session s)
    {
        Wait(s, "at-the-wreck");
        s.Do(new SetManeuver("meridian", ManeuverKind.Intercept, "wreck", 1500));
        return Wait(s, "dravec-speaks");
    }

    [Fact]
    public void ACrewThatKnowsWhatKilledTheWreckTurnsFromDravec()
    {
        var s = Anger(Meet(Discover(Begin()), "f-law", "f-stand"));
        var before = s.World.Mission!.Variables["dravec"];
        s.Reply("d-crew").Run(1);
        Assert.True(s.World.Mission.Variables["dravec"] < before - 30);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APromiseToBackOffIsMeasured(bool keep)
    {
        var s = Anger(Meet(Begin().Reply("a-fast"), "f-law", "f-stand"));
        s.Reply("d-yield");
        if (keep) s.Do(new SetTarget("meridian", "oath"), new SetManeuver("meridian", ManeuverKind.Evade, "oath"));
        Wait(s, keep ? "promise-kept" : "promise-broken");
        Assert.False(Fired(s, keep ? "promise-broken" : "promise-kept"));
    }

    [Fact]
    public void MoreSensorPowerDecodesFaster()
    {
        double Time(double power)
        {
            var s = Meet(Begin(), "a-fast", "f-silent").Do(new SetPower("meridian", PowerSystem.Sensors, power)).Order("listen");
            return s.Until(() => Fired(s, "decoded"), 200);
        }
        Assert.InRange(Time(1.25), 20, Time(1) * 0.7);
    }

    [Fact]
    public void IlskHoldsFireUntilSheIsAnswered()
    {
        var s = Meet(Begin().Reply("a-fast"), "f-silent");
        var us = s.World.FindShip("meridian")!;
        s.Do(new SetTarget("meridian", "oath"), new OpenFire("meridian", WeaponType.Beam));
        Assert.Equal("charter", s.World.Mission!.Hold);
        Assert.Empty(us.Firing);
        s.Do(new AnswerHold("meridian", GoAhead: false));
        Assert.Null(s.World.Mission.Hold);
        Assert.Empty(us.Firing);
        Assert.Equal(0, s.World.Mission.Variables["breach"]);
        // She has not changed her mind. This time the captain overrides her.
        s.Do(new OpenFire("meridian", WeaponType.Beam));
        Assert.Equal("charter", s.World.Mission.Hold);
        s.Do(new AnswerHold("meridian", GoAhead: true));
        Assert.Contains(WeaponType.Beam, us.Firing);
        Assert.Equal(1, s.World.Mission.Variables["breach"]);
    }

    [Fact]
    public void FiringFirstIsAShowOfForce()
    {
        var s = Meet(Begin(theirHull: 0.05).Reply("a-fast"), "f-silent");
        s.Do(new SetTarget("meridian", "oath"), new SetShields("meridian", true), new SetManeuver("meridian", ManeuverKind.Skirmish, "oath"),
            new OpenFire("meridian", WeaponType.Beam), new AnswerHold("meridian", true), new OpenFire("meridian", WeaponType.Torpedo),
            // From here a practiced crew fights her, as the Oath's does.
            new SetOrder("meridian", new Order(OrderKind.Attack, "oath")));
        EndsAs(s, "show-of-force");
        Assert.Equal(1, s.World.Mission!.Variables["breach"]);
    }

    private static Session Provoke(double theirHull = 1)
    {
        var s = Anger(Meet(Begin(theirHull: theirHull).Reply("a-fast"), "f-law", "f-stand"));
        return Wait(s.Reply("d-dravec"), "arming");
    }

    [Fact]
    public void ProvokingDravecBringsFireOverOrr()
    {
        var s = Wait(Provoke(0.05).Reply("l-shields"), "they-fire");
        Assert.True(s.World.FindShip("meridian")!.ShieldsRaised);
        // Now no one stops the captain from firing back.
        s.Do(new SetTarget("meridian", "oath"), new OpenFire("meridian", WeaponType.Beam), new OpenFire("meridian", WeaponType.Torpedo), new SetOrder("meridian", new Order(OrderKind.Attack, "oath")));
        Assert.Null(s.World.Mission!.Hold);
        EndsAs(s, "fire-over-orr");
        Assert.Equal(ObjectiveState.Failed, s.World.Mission.Objectives["peace"]);
    }

    [Fact]
    public void LeavingWhenToldToIsWithdrawalWithoutAShot()
    {
        var s = Provoke().Reply("l-leave");
        s.Do(new SetTarget("meridian", "oath"), new SetManeuver("meridian", ManeuverKind.Evade, "oath"));
        EndsAs(s, "withdrawal");
        Assert.False(Fired(s, "fight"));
    }

    [Fact]
    public void LosingTheMeridianEndsIt() => EndsAs(Provoke(), "meridian-lost");

    /// <summary>Whatever a player says and wherever they go, the mission comes to an
    /// end, and nothing it offers is refused.</summary>
    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)]
    public void AnyPathComesToAnEnd(int seed)
    {
        var (s, chance) = (Begin(), new Random(seed));
        var m = s.World.Mission!;
        while (m.Ending is null)
        {
            Assert.True(s.World.Seconds < 2400, $"seed {seed} never ended");
            s.Run(1);
            if (s.World.FindShip("meridian")!.Destroyed) continue;
            if (m.Replies.Count > 0) s.Do(new Say("meridian", m.Replies[chance.Next(m.Replies.Count)].Id));
            else if (!m.Talking && s.World.Time / 20 % 40 == 0)
            {
                var places = s.World.Bodies.Where(b => b.Id != "orr").ToList();
                s.Do(new SetManeuver("meridian", ManeuverKind.Intercept, places[chance.Next(places.Count)].Id));
                if (s.World.Topics.Count > 0 && s.World.Topics[chance.Next(s.World.Topics.Count)] is var t) s.Do(t.Ship == "" ? new OrderCrew("meridian", t.Id) : new Hail("meridian", t.Ship, t.Tone, t.Id));
            }
            var us = s.World.FindShip("meridian")!;
            if (us.Scanning is null)
                foreach (var b in s.World.Bodies) if (us.Contacts.Any(c => c.Id == b.Id && c.InRange && !c.Scanned) && Sensors.Gap(us, b) < Sensors.ScanReach(us, b)) { s.Do(new Scan("meridian", b.Id)); break; }
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"seed {seed}: {m.Ending}, {s.World.Seconds:0} s");
        Assert.DoesNotContain(s.World.Events, e => e.Kind == EventKind.Refused && e.Ship == "meridian");
    }
}
