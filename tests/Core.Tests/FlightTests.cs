// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public class FlightTests
{
    private static readonly Vec3 Far = new(0, 0, -30000);

    [Fact]
    public void A_course_turns_and_accelerates_at_the_ships_own_rates()
    {
        var game = Setup.TwoShips(Far).Do(new SetCourse("us", Vec3.Starboard, 1));
        game.Run(1);
        Assert.InRange(game.Us().Velocity.Length, 1, 121); // 120 m/s every second at most
        Assert.True(game.Us().Bow.Dot(Vec3.Starboard) < 0.5);

        game.Run(29);
        Assert.Equal(1, game.Us().Bow.Dot(Vec3.Starboard), 0.001);
        Assert.Equal(900, game.Us().Velocity.Length, 1);
        Assert.True(game.Us().Turning.Length < 0.001, "settled on its heading");
    }

    [Fact]
    public void Full_stop_stops()
    {
        var game = Setup.TwoShips(Far).Do(new SetCourse("us", Vec3.Starboard, 1)).Run(20).Do(new SetManeuver("us", ManeuverKind.FullStop)).Run(10);
        Assert.Equal(0, game.Us().Velocity.Length, 0.01);
    }

    [Fact]
    public void The_helm_turns_the_ship_directly()
    {
        var game = Setup.TwoShips(Far).Do(new TakeHelm("us", 0, 1, 0, 0.5)).Run(7);
        Assert.True(game.Us().Bow.X < -0.5, "positive yaw is to port");
        Assert.Equal(Exact.Radians(Setup.Meridian.Engines!.TurnRate), game.Us().Turning.Y, 0.001);
        game.Do(new TakeHelm("us", 1, 0, 0, 0)).Run(5);
        Assert.True(game.Us().Bow.Y > 0.3, "positive pitch is up");
    }

    [Fact]
    public void Intercept_catches_a_moving_ship_and_matches_it()
    {
        var game = Setup.TwoShips(new(20000, 3000, -20000))
            .Do(new SetCourse("them", Vec3.Starboard, 0.6), new SetManeuver("us", ManeuverKind.Intercept, "them", 3000));
        game.Until(() => game.Apart() < 3300, 180);
        game.Run(60);
        Assert.InRange(game.Apart(), 1500, 4500);
    }

    [Fact]
    public void Follow_takes_station_behind()
    {
        var game = Setup.TwoShips(new(0, 0, -8000))
            .Do(new SetCourse("them", Vec3.Starboard, 0.5), new SetManeuver("us", ManeuverKind.Follow, "them", 2000)).Run(120);
        Assert.InRange(game.Apart(), 1500, 2500);
        Assert.True((game.Them().Position - game.Us().Position).Direction().Dot(game.Them().Bow) > 0.9, "behind, not beside");
    }

    [Theory]
    [InlineData(3000)]
    [InlineData(15000)]
    public void Keep_distance_settles_from_either_side(double start)
    {
        var game = Setup.TwoShips(new(0, 0, -start)).Do(new SetManeuver("us", ManeuverKind.KeepDistance, "them", 8000)).Run(90);
        Assert.InRange(game.Apart(), 7000, 9000);
    }

    [Fact]
    public void Orbit_circles_a_moon_without_touching_it()
    {
        var game = Setup.TwoShips(new(0, 0, 60000)).Do(new AddBody("orr", "Orr", new(0, 0, -20000), 5000)).Run(1)
            .Do(new SetManeuver("us", ManeuverKind.Orbit, "orr", 9000)).Run(120);
        var moon = game.World.Find("orr")!;
        double least = 1e9, most = 0, west = 0, east = 0;
        for (var i = 0; i < 200; i++)
        {
            game.Run(1);
            var from = game.Us().Position - moon.Position;
            (least, most) = (Math.Min(least, from.Length), Math.Max(most, from.Length));
            (west, east) = (Math.Min(west, from.X), Math.Max(east, from.X));
        }
        Assert.InRange(least, 7500, 10500);
        Assert.InRange(most, 7500, 10500);
        Assert.True(west < -5000 && east > 5000, "went all the way around");
    }

    [Fact]
    public void Skirmish_keeps_moving_near_the_target_with_guns_bearing()
    {
        var game = Setup.TwoShips(new(0, 0, -20000)).Do(new SetManeuver("us", ManeuverKind.Skirmish, "them", 7000)).Run(40);
        int bearing = 0, seconds = 120;
        for (var i = 0; i < seconds; i++)
        {
            game.Run(1);
            Assert.True(game.Apart() < 14000, $"{game.Apart():0} m apart after {i} s");
            Assert.True(game.Us().Velocity.Length > 100, $"{game.Us().Velocity.Length:0} m/s after {i} s, {game.Apart():0} m apart");
            if (game.Us().Weapons.Any(w => w.Spec.Type == WeaponType.Beam && Combat.CanHit(game.World, game.Us(), w, game.Them()))) bearing++;
        }
        Assert.True(bearing > seconds * 0.9, $"guns bore for {bearing} of {seconds} seconds");
    }

    [Fact]
    public void Evade_opens_the_distance_while_weaving()
    {
        var game = Setup.TwoShips(new(0, 0, -4000)).Do(new SetManeuver("us", ManeuverKind.Evade, "them")).Run(60);
        Assert.True(game.Apart() > 15000);
    }

    [Fact]
    public void Ships_do_not_fly_through_moons()
    {
        var game = Setup.TwoShips(new(0, 0, 60000)).Do(new AddBody("orr", "Orr", new(0, 0, -20000), 5000), new SetCourse("us", Vec3.Ahead, 1));
        for (var i = 0; i < 60; i++)
            Assert.True(game.Run(1).Us().Position.DistanceTo(new(0, 0, -20000)) >= 5000);
    }

    [Fact]
    public void Lost_engines_and_low_power_slow_the_ship()
    {
        var game = Setup.TwoShips(Far, us: Setup.Meridian.Unrepaired());
        game.Us().Part("drive-keel").Condition = 0;
        Assert.Equal(450, game.Do(new SetCourse("us", Vec3.Ahead, 1)).Run(30).Us().Velocity.Length, 1);
        Assert.Equal(225, game.Do(new SetPower("us", PowerSystem.Engines, 0.5)).Run(30).Us().Velocity.Length, 1);
    }

    [Fact]
    public void A_ship_whose_engines_are_lost_drifts_to_a_stop()
    {
        var game = Setup.TwoShips(new(0, 0, -30000), us: Setup.Meridian.Unrepaired()).Do(new SetCourse("us", Vec3.Ahead, 1)).Run(60);
        var before = game.Us().Velocity.Length;
        foreach (var part in game.Us().Subsystems.Where(p => p.Spec.Kind == SubsystemKind.Engines)) part.Condition = 0;
        Assert.InRange(game.Run(30).Us().Velocity.Length, before * 0.4, before * 0.7);
        Assert.True(game.Run(300).Us().Velocity.Length < 5);
    }

    [Fact]
    public void A_station_without_engines_stays_put()
    {
        var station = Setup.Oath with { Engines = null };
        var game = Setup.TwoShips(new(0, 0, -5000), theirs: station).Do(new SetCourse("them", Vec3.Starboard, 1)).Run(20);
        Assert.Equal(new Vec3(0, 0, -5000), game.Them().Position);
    }
}
