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
        // A weakened Oath makes a victory certain, to see its ending.
        mission = mission with { Ships = [.. mission.Ships.Select(s => s.Id == "oath" ? s with { Hull = theirHull } : s)] };
        var session = new Session();
        session.Send(new StartMission(mission, packages.ToDictionary(p => p.Key, p => p.Value.Ship), new Dictionary<string, string> { ["vessel"] = vessel, ["sensors"] = sensors }));
        Assert.DoesNotContain(session.World.Events, e => e.Kind == EventKind.Refused);
        return session;
    }

    private static bool Fired(Session s, string trigger) => s.World.Mission!.Fired.ContainsKey(trigger);
    private static Session Meet(Session s) { s.Until(() => Fired(s, "greeting"), 60); return s.Run(1); }
    private static bool Offers(Session s, string topic) => s.World.Topics.Any(t => t.Id == topic);

    /// <summary>Runs to the end of the mission and checks that a replay agrees.</summary>
    private static void EndsAs(Session s, string ending, double limit = 1200)
    {
        s.Until(() => s.World.Mission!.Ending is not null, limit);
        Assert.Equal(ending, s.World.Mission!.Ending);
        Assert.True(s.World.Mission.Outcome.Count >= 3);
        Assert.Equal(s.World.Mission.Outcome.Count, s.World.Mission.Outcome.Select(l => l.Who).Distinct().Count());
        Assert.DoesNotContain(s.World.Events, e => e.Kind == EventKind.Refused && e.Ship == "meridian");
        Assert.Equal(s.DescribeWorld(), Session.Load(s.SaveCommands()).DescribeWorld());
        Assert.InRange(s.World.Seconds, 90, 1300);
    }

    private static Session MakeAccord()
    {
        var s = Meet(Begin());
        s.Do(new Hail("meridian", "oath", Gesture.Courtesy)).Run(5);
        s.Do(new Hail("meridian", "oath", Gesture.Offer)).Run(5);
        Assert.True(Fired(s, "accord"));
        s.Until(() => Fired(s, "terms"), 120);
        return s;
    }

    [Fact]
    public void WatchingAndDoingNothingIsTheLongWatch() => EndsAs(Begin(), "long-watch");

    [Theory]
    [InlineData("seal", "quiet-ally")]
    [InlineData("share", "pragmatic-trade")]
    public void AnAccordWithHaskSettlesIt(string term, string ending)
    {
        var s = MakeAccord();
        Assert.True(Offers(s, term));
        s.Do(new Hail("meridian", "oath", Gesture.Offer, term));
        EndsAs(s, ending);
        Assert.Equal(ObjectiveState.Done, s.World.Mission!.Objectives["peace"]);
    }

    [Fact]
    public void HaskLeavesOnlyForSomeoneWithScansToOffer()
    {
        var s = MakeAccord();
        Assert.False(Offers(s, "withdraw"));
        s.Do(new Scan("meridian", "wreck")).Run(12);
        Assert.True(Offers(s, "withdraw"));
        s.Do(new Hail("meridian", "oath", Gesture.Request, "withdraw"));
        EndsAs(s, "margraves-debt");
    }

    [Fact]
    public void AnOfferBeforeTrustIsRefusedAndCostsHimStanding()
    {
        var s = Meet(Begin(vessel: "shields"));
        Assert.True(s.World.FindShip("meridian")!.ShieldsRaised);
        s.Do(new Hail("meridian", "oath", Gesture.Offer)).Run(5);
        Assert.False(Fired(s, "accord"));
        Assert.Equal(55, s.World.FindShip("oath")!.Stances["meridian"].Standing);
        // Courtesy, twice, and a question win him over after all.
        foreach (var tone in new[] { Gesture.Courtesy, Gesture.Question, Gesture.Courtesy }) s.Do(new Hail("meridian", "oath", tone)).Run(4);
        Assert.InRange(s.World.FindShip("oath")!.Stances["meridian"].Trust, 31, 39);
    }

    [Theory]
    [InlineData("chorus", "first-light")]
    [InlineData("ithren", "second-patron")]
    public void TheSeliriCanBeSpokenToOnceTheCouncilIsSilent(string order, string ending)
    {
        var s = Meet(Begin());
        s.Do(new OrderCrew("meridian", order));
        Assert.Equal(EventKind.Refused, s.World.Events[^1].Kind);
        var again = Begin();
        again.Until(() => Offers(again, order), 200);
        again.Do(new OrderCrew("meridian", order));
        EndsAs(again, ending);
    }

    [Theory]
    [InlineData("tell", "truth-in-the-light")]
    [InlineData("evidence", "quiet-truth")]
    public void DesmetCanFindOutIthrensSecret(string order, string ending)
    {
        var s = Begin();
        s.Until(() => Offers(s, "listen"), 100);
        s.Do(new OrderCrew("meridian", "listen"));
        s.Until(() => Offers(s, order), 60);
        s.Do(new OrderCrew("meridian", order));
        EndsAs(s, ending);
        Assert.Contains(s.World.Mission!.Reports, r => r.Title == "Ithren's secret");
    }

    [Fact]
    public void MoreSensorPowerDecodesFaster()
    {
        double Time(double power)
        {
            var s = Begin();
            s.Do(new SetPower("meridian", PowerSystem.Sensors, power));
            s.Until(() => Offers(s, "listen"), 100);
            s.Do(new OrderCrew("meridian", "listen"));
            return s.Until(() => Fired(s, "decoded"), 200);
        }
        Assert.InRange(Time(1.25), 20, Time(1) * 0.6);
    }

    [Fact]
    public void IlskHoldsFireUntilSheIsAnswered()
    {
        var s = Meet(Begin());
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
        var s = Meet(Begin(theirHull: 0.3));
        s.Do(new SetTarget("meridian", "oath"), new SetShields("meridian", true), new SetManeuver("meridian", ManeuverKind.Skirmish, "oath"),
            new OpenFire("meridian", WeaponType.Beam), new AnswerHold("meridian", true), new OpenFire("meridian", WeaponType.Torpedo),
            // From here a practiced crew fights her, as the Oath's does.
            new SetOrder("meridian", new Order(OrderKind.Attack, "oath")));
        EndsAs(s, "show-of-force");
        Assert.Equal(1, s.World.Mission!.Variables["breach"]);
    }

    [Fact]
    public void ProvokingDravecBringsFireOverOrr()
    {
        var s = Meet(Begin(theirHull: 0.05));
        s.Do(new SetTarget("meridian", "oath"), new SetManeuver("meridian", ManeuverKind.Intercept, "wreck", 1500));
        foreach (var tone in new[] { Gesture.Demand, Gesture.Warning, Gesture.Demand, Gesture.Warning }) s.Do(new Hail("meridian", "oath", tone)).Run(4);
        s.Until(() => Fired(s, "arming"), 300);
        s.Do(new SetShields("meridian", true));
        s.Until(() => Fired(s, "they-fire"), 20);
        // Now no one stops the captain from firing back.
        s.Do(new OpenFire("meridian", WeaponType.Beam), new OpenFire("meridian", WeaponType.Torpedo), new SetOrder("meridian", new Order(OrderKind.Attack, "oath")));
        Assert.Null(s.World.Mission!.Hold);
        EndsAs(s, "fire-over-orr");
        Assert.Equal(ObjectiveState.Failed, s.World.Mission.Objectives["peace"]);
    }

    [Fact]
    public void RunningFromTheFightIsWithdrawal()
    {
        var s = Meet(Begin());
        s.Do(new SetTarget("meridian", "oath"));
        foreach (var tone in new[] { Gesture.Demand, Gesture.Warning, Gesture.Demand, Gesture.Warning }) s.Do(new Hail("meridian", "oath", tone)).Run(4);
        s.Until(() => Fired(s, "they-fire"), 300);
        s.Do(new SetShields("meridian", true), new SetManeuver("meridian", ManeuverKind.Evade, "oath"));
        EndsAs(s, "withdrawal");
    }

    [Fact]
    public void LosingTheMeridianEndsIt()
    {
        var s = Meet(Begin());
        s.Do(new SetTarget("meridian", "oath"));
        foreach (var tone in new[] { Gesture.Demand, Gesture.Warning, Gesture.Demand, Gesture.Warning }) s.Do(new Hail("meridian", "oath", tone)).Run(4);
        EndsAs(s, "meridian-lost");
    }
}
