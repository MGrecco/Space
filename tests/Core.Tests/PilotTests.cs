// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public class PilotTests
{
    private static Session With(Order order, double distance = 20000) => Setup.TwoShips(new(0, 0, -distance), order);

    [Fact]
    public void Hold_stays() => Assert.Equal(20000, With(new(OrderKind.Hold)).Run(30).Apart(), 0.001);

    [Fact]
    public void Approach_comes_to_the_distance_asked_for() =>
        Assert.InRange(With(new(OrderKind.Approach, "us", 5000)).Run(90).Apart(), 4500, 5500);

    [Fact]
    public void Orbit_keeps_moving_at_a_distance()
    {
        var game = With(new(OrderKind.Orbit, "us", 6000)).Run(120);
        Assert.InRange(game.Apart(), 4500, 7500);
        Assert.True(game.Them().Velocity.Length > 200);
    }

    [Fact]
    public void Flee_raises_shields_and_runs()
    {
        var game = With(new(OrderKind.Flee, "us"), 6000).Run(90);
        Assert.True(game.Them().ShieldsRaised);
        Assert.True(game.Apart() > 25000);
    }

    [Fact]
    public void Hail_speaks_once()
    {
        var game = With(new(OrderKind.Hail, "us", Tone: Gesture.Question)).Run(20);
        Assert.Single(game.World.Events, e => e is { Kind: EventKind.Hailed, Ship: "them", Detail: "Question" });
    }

    [Fact]
    public void Attack_closes_in_and_hurts_a_passive_ship()
    {
        var game = With(new(OrderKind.Attack, "us"), 40000);
        game.Until(() => game.Us().Destroyed || game.Us().Captor is not null, 400); // it may be taken instead
        Assert.Equal(Setup.Oath.Hull, game.Them().Hull);
    }

    [Theory]
    [InlineData(OrderKind.Hold, OrderKind.Attack)]
    [InlineData(OrderKind.Flee, OrderKind.Flee)]
    public void A_ship_that_is_attacked_fights_back_unless_told_to_flee(OrderKind before, OrderKind after)
    {
        var game = With(new(before, "us"), 8000).Do(new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam)).Run(1);
        Assert.Equal(after, game.Them().Order!.Kind);
    }

    private static void Break(Ship ship, bool weapons, bool shields)
    {
        if (weapons) foreach (var weapon in ship.Weapons) weapon.Condition = 0;
        if (shields) ship.Part("shield-emitter").Condition = 0;
    }

    [Fact]
    public void A_ship_with_no_defense_left_surrenders_and_is_spared()
    {
        var game = With(new(OrderKind.Attack, "us"), 8000).Do(new SetOrder("us", new Order(OrderKind.Attack, "them"))).Run(3);
        Break(game.Them(), weapons: true, shields: true);
        game.Run(1);
        Assert.True(game.Them().Surrendered);
        Assert.True(game.Happened(EventKind.Surrendered, "them"));
        game.Run(2); // shots already in flight still land
        var hull = game.Them().Hull;
        game.Run(60);
        Assert.Equal(hull, game.Them().Hull);
        Assert.Empty(game.Us().Firing);
        Assert.Equal(0, game.Them().Velocity.Length, 0.01);
    }

    [Fact]
    public void A_disarmed_ship_with_shields_retreats()
    {
        var game = With(new(OrderKind.Attack, "us"), 8000).Run(3);
        Break(game.Them(), weapons: true, shields: false);
        game.Run(2);
        Assert.True(game.Them().Retreating);
        Assert.False(game.Them().Surrendered);
        Assert.Single(game.World.Events, e => e.Kind == EventKind.BrokeOff);
    }

    [Fact]
    public void When_both_ships_are_disarmed_both_get_away()
    {
        var game = Setup.TwoShips(new(0, 0, -8000), new Order(OrderKind.Attack, "us"), Setup.Meridian.Unrepaired(), Setup.Oath.Unrepaired()).Do(new SetOrder("us", new Order(OrderKind.Attack, "them"))).Run(3);
        Break(game.Us(), weapons: true, shields: true);
        Break(game.Them(), weapons: true, shields: true);
        game.Until(() => game.Happened(EventKind.Escaped, "us") && game.Happened(EventKind.Escaped, "them"), 400);
        Assert.False(game.Us().Surrendered || game.Them().Surrendered || game.Us().Destroyed || game.Them().Destroyed);
    }

    [Fact]
    public void A_captain_can_surrender_only_when_defenseless_and_then_takes_no_orders()
    {
        var game = With(new(OrderKind.Hold), 8000).Do(new Surrender("us"));
        Assert.True(game.Happened(EventKind.Refused, "us", "the ship can still fight"));
        Break(game.Us(), weapons: true, shields: false);
        game.Do(new Surrender("us"));
        Assert.True(game.Happened(EventKind.Refused, "us", "the ship still has its shields"));
        Break(game.Us(), weapons: false, shields: true);
        game.Do(new Surrender("us"), new SetCourse("us", Vec3.Ahead, 1));
        Assert.True(game.Us().Surrendered);
        Assert.True(game.Happened(EventKind.Refused, "us", "the ship has surrendered"));
    }

    [Fact]
    public void A_hunter_looks_where_it_last_saw_its_target()
    {
        var game = With(new(OrderKind.Attack, "us"), 60000).Run(2);
        (game.Them().Part("sensor-mast").Condition, game.Them().Part("sensor-mast").Gone) = (0, true);
        game.Run(2);
        Assert.False(game.Them().Sees("us"));
        game.Until(() => game.Them().Sees("us"), 120);
    }

    [Fact]
    public void A_pilot_waits_until_it_can_see_its_target()
    {
        var game = With(new(OrderKind.Attack, "us"), 200000).Run(20);
        Assert.Equal(0, game.Them().Velocity.Length);
    }
}
