// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public class CollisionTests
{
    private static readonly Order Still = new(OrderKind.Hold);

    /// <summary>Two ships like ours, bow to bow, ours under power by hand.</summary>
    private static Session Course(double speed = 1, ShipSpec? theirs = null, double away = 9000, double aside = 0) =>
        Setup.TwoShips(new(aside, 0, -away), Still, theirs: theirs ?? Setup.Meridian).Do(new TakeHelm("us", 0, 0, 0, speed));

    private static double Lost(Ship ship) => 1 - ship.Hull / ship.Spec.Hull;

    [Fact]
    public void Running_into_a_ship_at_speed_is_close_to_the_end_of_both()
    {
        var game = Course(0.6).Run(40);
        Assert.True(game.Happened(EventKind.Collided, "us") && game.Happened(EventKind.Collided, "them"));
        Assert.True(Lost(game.Us()) > 0.6 && Lost(game.Them()) > 0.6, $"{Lost(game.Us())} {Lost(game.Them())}");
    }

    [Fact]
    public void A_gentle_touch_does_no_harm_and_hulls_do_not_overlap()
    {
        var game = Course(0.012, away: 1000).Run(120);
        Assert.Equal(0, Lost(game.Us()) + Lost(game.Them()));
        Assert.True(game.Apart() > 750);
    }

    [Fact]
    public void Passing_beside_a_ship_is_not_a_collision()
    {
        var game = Course(0.6, aside: 700).Run(40); // nearer than the length of either ship
        Assert.False(game.Happened(EventKind.Collided, "us"));
    }

    [Fact]
    public void Flying_into_a_moon_is_the_end()
    {
        var game = Setup.TwoShips(new(30000, 0, 0)).Do(new AddBody("moon", "Moon", new(0, 0, -30000), 15000, ""), new TakeHelm("us", 0, 0, 0, 1)).Run(40);
        Assert.True(game.Us().Destroyed && game.Happened(EventKind.CollisionAhead, "us"));
    }

    [Fact]
    public void Weight_speed_and_density_decide_who_comes_off_worse()
    {
        var game = Setup.TwoShips(new(0, 0, -9000), theirs: Setup.Meridian with { Mass = Setup.Meridian.Mass * 10 });
        var (small, large) = Collisions.Cost(game.Us(), game.Them(), 400);
        Assert.True(small > large * 10);
        Assert.True(Collisions.Cost(game.Us(), game.Them(), 200).Ours < small / 3);

        // The same weight in a smaller hull.
        var compact = Setup.TwoShips(new(0, 0, -9000), theirs: Setup.Meridian with { Size = Setup.Meridian.Size!.Value * 0.6 });
        var (loose, dense) = Collisions.Cost(compact.Us(), compact.Them(), 400);
        Assert.True(dense < loose * 0.6);
    }

    [Fact]
    public void The_crew_warns_once_before_it_happens()
    {
        var game = Course(0.6);
        var warned = game.Until(() => game.Happened(EventKind.CollisionAhead, "us"), 60);
        var struck = game.Until(() => game.Happened(EventKind.Collided, "us"), 60);
        Assert.InRange(struck, 6, 9);
        Assert.Single(game.World.Events, e => e.Kind == EventKind.CollisionAhead && e.Ship == "us");
        Assert.True(warned > 1);
    }

    [Fact]
    public void Ramming_warns_the_target_that_it_is_meant_and_is_an_attack()
    {
        var game = Setup.TwoShips(new(0, 0, -12000), Still).Do(new SetManeuver("us", ManeuverKind.Ram, "them"));
        game.Until(() => game.Happened(EventKind.Collided, "them"), 60);
        Assert.Contains(game.World.Events, e => e is { Kind: EventKind.CollisionAhead, Ship: "them", Detail: "Ramming" });
        Assert.Contains(game.World.Events, e => e is { Kind: EventKind.CollisionAhead, Ship: "us", Detail: "Ram" });
        Assert.Contains(Gesture.Attack, game.Them().Stances["us"].Seen);
        Assert.Equal(ManeuverKind.FullStop, game.Us().Maneuver.Kind);
    }

    [Fact]
    public void Only_enemy_ships_can_be_rammed()
    {
        var game = Setup.TwoShips(new(0, 0, -9000)).Do(new AddShip("friend", Setup.Meridian, "concord", new(5000, 0, 0), Vec3.Ahead), new AddBody("moon", "Moon", new(0, 40000, 0), 5000, "")).Run(1)
            .Do(new SetManeuver("us", ManeuverKind.Ram, "friend"), new SetManeuver("us", ManeuverKind.Ram, "moon"));
        Assert.True(game.Happened(EventKind.Refused, "us", "that ship is on our side") && game.Happened(EventKind.Refused, "us", "only a ship can be rammed, or a rock shouldered aside"));
    }

    [Theory]
    [InlineData(ManeuverKind.Skirmish)]
    [InlineData(ManeuverKind.Intercept)]
    public void Ships_that_fly_themselves_do_not_collide(ManeuverKind ours)
    {
        for (var i = 0; i < 8; i++)
        {
            var angle = i * Exact.Pi / 4;
            var game = Setup.TwoShips(new(Exact.Sin(angle) * 12000, i * 200, -Exact.Cos(angle) * 12000), new Order(OrderKind.Attack, "us"), us: Setup.Meridian with { Weapons = [] })
                .Do(new SetManeuver("us", ours, "them")).Run(90);
            Assert.False(game.Happened(EventKind.Collided, "us"), $"start {i}");
        }
    }

    /// <summary>A beaten ship that is much heavier than ours, close by.</summary>
    private static Session Beaten(int resolve, int care, double width)
    {
        var heavy = Setup.Oath with { Mass = Setup.Oath.Mass * 12, Size = Setup.Oath.Size!.Value * width };
        var game = Setup.TwoShips(new(0, 0, -8000), theirs: heavy).Run(1);
        game.Them().Captain = new Captain("Last", resolve, 95, care);
        game.Them().Order = new Order(OrderKind.Attack, "us");
        game.Them().Hull *= 0.4;
        foreach (var weapon in game.Them().Weapons) weapon.Condition = 0;
        return game.Run(2);
    }

    [Theory]
    [InlineData(60, 50, 1.5, true)] // denser and heavy enough to live through it
    [InlineData(60, 50, 4, false)] // a large hollow hull would come off worse
    [InlineData(20, 90, 1.5, false)] // a captain who would sooner give up
    public void A_beaten_captain_rams_only_if_the_hull_favors_it(int resolve, int care, double width, bool rams) =>
        Assert.Equal(rams, Beaten(resolve, care, width).Happened(EventKind.Ramming, "them"));
}
