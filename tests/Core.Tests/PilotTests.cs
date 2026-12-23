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
        game.Until(() => game.Us().Destroyed, 400);
        Assert.Equal(4200, game.Them().Hull);
    }

    [Fact]
    public void A_pilot_waits_until_it_can_see_its_target()
    {
        var game = With(new(OrderKind.Attack, "us"), 200000).Run(20);
        Assert.Equal(0, game.Them().Velocity.Length);
    }
}
