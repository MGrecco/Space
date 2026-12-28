// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>Crossing long distances by riding a current.</summary>
public class CurrentsTests
{
    private static readonly Vec3 There = new(300000, 20000, -100000);

    private static bool Happened(Session game, EventKind kind, string ship = "us") => game.World.Events.Any(e => e.Kind == kind && e.Ship == ship);
    private static string? Refusal(Session game) => game.World.Events.LastOrDefault(e => e.Kind == EventKind.Refused)?.Detail;
    private static ShipSpec Crewed(ShipSpec spec, double experience) => spec with { Crew = spec.Crew! with { Experience = experience } };

    [Fact]
    public void The_ship_turns_charges_and_is_carried_there_in_seconds()
    {
        var game = Setup.TwoShips(new(0, 0, 100000)).Do(new RideCurrent("us", There));
        var took = game.Until(() => Happened(game, EventKind.Departed), 60);
        Assert.InRange(took, 9, 40);
        Assert.True(game.Us().Battery < Setup.Meridian.Power.Battery * 0.75);
        Assert.False(game.Us().Here);
        var crossed = game.Until(() => Happened(game, EventKind.Arrived), 20);
        Assert.InRange(crossed, 3, 5);
        Assert.True(game.Us().Position.DistanceTo(There) < Currents.Estimate(game.Us(), 316000).Miss * 1.05 + 1);
        Assert.Equal(ManeuverKind.FullStop, game.Us().Maneuver.Kind);
    }

    [Fact]
    public void A_better_crew_arrives_nearer()
    {
        double Miss(double experience)
        {
            var game = Setup.TwoShips(new(0, 0, 100000), us: Crewed(Setup.Meridian, experience)).Do(new RideCurrent("us", There));
            game.Until(() => Happened(game, EventKind.Arrived), 80);
            return game.World.Events.Last(e => e.Kind == EventKind.Arrived).Amount;
        }
        Assert.InRange(Miss(5), 1500, 7000);
        Assert.InRange(Miss(98), 0, 250);
    }

    [Fact]
    public void A_hit_on_the_engines_ends_it_and_the_ship_flies_on()
    {
        // The Oath sits on our stern and aims at the drive.
        var game = Setup.TwoShips(new(0, 0, 5000)).Run(12);
        game.Do(new RideCurrent("us", new(0, 0, -400000)), new Scan("them", "us")).Run(1);
        Assert.True(game.Us().Charge > 0);
        game.Us().Subsystems.First(p => p.Spec.Kind == SubsystemKind.Engines).Condition -= 5;
        game.Run(0.2);
        Assert.Contains(game.World.Events, e => e.Kind == EventKind.RideBroken && e.Detail == "the engines were hit");
        Assert.Equal((0, ManeuverKind.Course), (game.Us().Charge, game.Us().Maneuver.Kind));
        game.Run(20);
        Assert.False(Happened(game, EventKind.Departed));
    }

    [Fact]
    public void Another_order_to_the_helm_calls_it_off()
    {
        var game = Setup.TwoShips(new(0, 0, 100000)).Do(new RideCurrent("us", new(0, 0, -400000))).Run(4);
        Assert.True(game.Us().Charge > 0.2);
        game.Do(new SetCourse("us", Vec3.Starboard, 1)).Run(20);
        Assert.Equal(0, game.Us().Charge);
        Assert.False(Happened(game, EventKind.Departed));
    }

    [Fact]
    public void There_are_places_and_times_it_cannot_be_done()
    {
        var game = Setup.TwoShips(new(0, 0, 100000)).Do(new AddBody("moon", "Moon", new(0, 0, -200000), 40000), new Tick());
        void Refused(Vec3 to, string why) => Assert.Equal(why, Refusal(game.Do(new RideCurrent("us", to))));
        Refused(new(0, 0, -9000), "that is too near to ride a current");
        Refused(new(0, 0, -9e6), "that is too far for one crossing");
        Refused(new(0, 0, -400000), "Moon is in the way");
        Refused(new(50000, 0, -200000), "that is too close to Moon to come out of a current");
        game.Us().Battery = 500;
        Refused(There, "there is not enough in the battery");

        var near = Setup.TwoShips(new(0, 0, 100000)).Do(new AddBody("moon", "Moon", new(0, 0, -44000), 40000), new Tick());
        Assert.Equal("we are too close to Moon to ride a current", Refusal(near.Do(new RideCurrent("us", There))));
    }

    [Fact]
    public void On_the_way_a_ship_is_nowhere()
    {
        // It crosses straight through another ship.
        var game = Setup.TwoShips(new(0, 0, -30000)).Do(new SetTarget("them", "us"), new RideCurrent("us", new(0, 0, -400000)));
        game.Until(() => Happened(game, EventKind.Departed), 40);
        game.Run(0.1);
        Assert.False(game.Them().Sees("us"));
        Assert.Null(game.Them().Target);
        game.Until(() => Happened(game, EventKind.Arrived), 20);
        Assert.False(Happened(game, EventKind.Collided));
        Assert.Equal(Setup.Meridian.Hull, game.Us().Hull);
    }

    [Fact]
    public void Its_own_weapons_stop_when_it_leaves()
    {
        var game = Setup.TwoShips(new(0, 0, -9000)).Do(new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam), new RideCurrent("us", new(0, 0, -400000)));
        game.Until(() => Happened(game, EventKind.Departed), 40);
        Assert.Contains(game.World.Events, e => e.Kind == EventKind.WeaponFired && e.Ship == "us");
        Assert.All(game.Us().Weapons, weapon => Assert.Null(weapon.FiringAt));
    }

    [Fact]
    public void A_course_can_mix_flying_and_riding()
    {
        var game = Setup.TwoShips(new(0, 0, 100000)).Do(new SetRoute("us", [new Vec3(0, 0, -8000), new Trackpoint(There, true), There + new Vec3(12000, 0, 0)]), new SetManeuver("us", ManeuverKind.Route));
        game.Until(() => Happened(game, EventKind.CourseDone), 200);
        Assert.Equal(1, game.World.Events.Count(e => e.Kind == EventKind.Departed));
        Assert.Equal(2, game.World.Events.Count(e => e.Kind == EventKind.TrackpointReached));
        Assert.True(game.Us().Position.DistanceTo(There + new Vec3(12000, 0, 0)) < 1000);
    }

    [Fact]
    public void Captains_ride_to_a_distant_target_and_away_when_they_flee()
    {
        var far = Setup.TwoShips(new(0, 0, -100000), new Order(OrderKind.Approach, "us", 5000));
        far.Until(() => Happened(far, EventKind.Arrived, "them"), 60);
        Assert.InRange(far.Apart(), 5000, 25000);

        var fleeing = Setup.TwoShips(new(0, 0, -12000), new Order(OrderKind.Flee, "us"));
        fleeing.Until(() => Happened(fleeing, EventKind.Arrived, "them"), 60);
        Assert.False(fleeing.Us().Sees("them"));
        fleeing.Run(20);
        Assert.Equal(1, fleeing.World.Events.Count(e => e.Kind == EventKind.Departed));
    }

    [Fact]
    public void A_mission_can_still_the_currents()
    {
        const string text = """
            { "id": "still", "title": "x", "summary": "x", "player": "us", "currents": false,
              "factions": [ { "id": "concord", "name": "x", "firstStance": {}, "values": {} } ],
              "ships": [ { "id": "us", "package": "meridian", "faction": "concord", "position": [0, 0, 0] } ],
              "triggers": [ { "id": "open", "when": { "after": 5 }, "do": [ { "currents": true } ] }, { "id": "over", "when": { "after": 900 }, "do": [ { "end": "x" } ] } ],
              "endings": [ { "id": "x", "title": "x", "lines": [] } ] }
            """;
        var game = new Session().Do(new StartMission(MissionFile.Read(text, "still"), new Dictionary<string, ShipSpec> { ["meridian"] = Setup.Meridian }), new Tick());
        Assert.Equal("the currents are still here", Refusal(game.Do(new RideCurrent("us", There))));
        game.Run(6).Do(new RideCurrent("us", There));
        game.Until(() => Happened(game, EventKind.Arrived), 80);
    }

    [Fact]
    public void A_crossing_replays_exactly()
    {
        var game = Setup.TwoShips(new(0, 0, -30000), new Order(OrderKind.Flee, "us")).Do(new RideCurrent("us", There)).Run(60);
        Assert.Equal(game.DescribeWorld(), Session.Replay(game.Commands).DescribeWorld());
    }
}
