// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>Courses plotted through trackpoints.</summary>
public class RouteTests
{
    private static readonly Vec3 Away = new(0, 60000, 90000);

    private static Session Follow(Session game, params Vec3[] points) =>
        game.Do(new SetRoute("us", [.. points.Select(p => new Trackpoint(p))]), new SetManeuver("us", ManeuverKind.Route));

    private static int Count(Session game, EventKind kind) => game.World.Events.Count(e => e.Kind == kind && e.Ship == "us");

    [Fact]
    public void The_ship_flies_through_every_trackpoint_and_stops_at_the_last()
    {
        Vec3[] points = [new(0, 0, -15000), new(12000, 5000, -15000), new(12000, -3000, 0), new(0, 0, 4000)];
        var game = Follow(Setup.TwoShips(Away), points);
        var nearest = points.Select(_ => double.MaxValue).ToArray();
        game.Until(() =>
        {
            for (var i = 0; i < points.Length; i++) nearest[i] = Math.Min(nearest[i], game.Us().Position.DistanceTo(points[i]));
            return Count(game, EventKind.CourseDone) == 1;
        }, 200);
        Assert.All(nearest, d => Assert.True(d < 1000, $"{d:0} m"));
        Assert.Equal(3, Count(game, EventKind.TrackpointReached));
        Assert.Empty(game.Us().Route);
        game.Run(10);
        Assert.Equal(ManeuverKind.FullStop, game.Us().Maneuver.Kind);
        Assert.Equal(0, game.Us().Velocity.Length, 0.1);
        Assert.True(game.Us().Position.DistanceTo(points[^1]) < 1000, $"{game.Us().Position.DistanceTo(points[^1]):0} m from the last");
    }

    [Theory]
    [InlineData(0, 0, 1500)]
    [InlineData(1500, 0, 0)]
    [InlineData(0, 1800, 200)]
    public void A_point_beside_or_behind_a_fast_ship_is_reached_without_circling(double x, double y, double z)
    {
        var game = Setup.TwoShips(Away).Do(new SetCourse("us", Vec3.Ahead, 1)).Run(20);
        Follow(game, game.Us().Position + new Vec3(x, y, z));
        game.Until(() => Count(game, EventKind.CourseDone) == 1, 90);
    }

    [Fact]
    public void Steering_leaves_the_course_to_be_taken_up_again()
    {
        var game = Follow(Setup.TwoShips(Away), new Vec3(0, 0, -20000), new Vec3(20000, 0, -20000)).Run(5);
        game.Do(new SetCourse("us", Vec3.Starboard, 0.5)).Run(5);
        Assert.Equal(2, game.Us().Route.Count);
        game.Do(new SetManeuver("us", ManeuverKind.Route));
        game.Until(() => Count(game, EventKind.CourseDone) == 1, 150);
    }

    [Fact]
    public void A_course_can_be_changed_slowed_and_cleared_under_way()
    {
        var game = Follow(Setup.TwoShips(Away), new Vec3(0, 0, -40000)).Run(20);
        Assert.InRange(game.Us().Velocity.Length, 850, 910);
        game.Do(new SetRoute("us", [new Vec3(0, 0, -40000), new Vec3(5000, 0, -40000)], 0.3)).Run(15);
        Assert.Equal(ManeuverKind.Route, game.Us().Maneuver.Kind);
        Assert.InRange(game.Us().Velocity.Length, 200, 290);
        game.Do(new SetRoute("us", game.Us().Route, 0.5)); // the ship's own course, given back
        Assert.Equal(2, game.Us().Route.Count);
        game.Do(new SetRoute("us", []));
        Assert.Equal(ManeuverKind.FullStop, game.Us().Maneuver.Kind);
    }

    [Fact]
    public void There_must_be_a_course_and_trackpoints_keep_clear_of_moons()
    {
        var game = Setup.TwoShips(Away).Do(new AddBody("moon", "Moon", new(0, 0, -60000), 20000), new Tick());
        game.Do(new SetManeuver("us", ManeuverKind.Route));
        Assert.Contains(game.World.Events, e => e.Kind == EventKind.Refused && e.Detail == "no course has been plotted");
        game.Do(new SetRoute("us", [new Vec3(0, 0, -45000)]));
        Assert.Contains(game.World.Events, e => e.Kind == EventKind.Refused && e.Detail == "that trackpoint is too close to Moon");
        Assert.Empty(game.Us().Route);
    }

    /// <summary>Courses that run through a moon are flown around it, wherever the
    /// points are, even low over the surface.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Moons_in_the_way_are_flown_around(int seed)
    {
        var random = new Random(seed);
        for (var run = 0; run < 12; run++)
        {
            Vec3 moon = new(0, 0, -30000);
            var radius = 4000 + random.NextDouble() * 18000;
            var points = Enumerable.Range(0, 4).Select(_ =>
            {
                var way = new Vec3(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5).Direction(Vec3.Up);
                return moon + way * (radius + 950 + random.NextDouble() * random.NextDouble() * 15000);
            }).ToArray();
            var game = Follow(Setup.TwoShips(Away).Do(new AddBody("moon", "Moon", moon, radius), new Tick()), points);
            var where = $"seed {seed}, run {run}, moon {radius:0}, points {string.Join(" ", points.Select(p => $"({p.X:0} {p.Y:0} {p.Z:0})"))}";
            Assert.True(game.Us().Maneuver.Kind == ManeuverKind.Route, where);
            var lowest = double.MaxValue;
            for (var i = 0; i < 900 * World.TicksPerSecond && Count(game, EventKind.CourseDone) == 0; i++)
            {
                game.Send(new Tick());
                lowest = Math.Min(lowest, game.Us().Position.DistanceTo(moon) - radius);
            }
            Assert.True(Count(game, EventKind.CourseDone) == 1, $"never finished, {game.Us().Route.Count} left, lowest {lowest:0}: {where}");
            Assert.True(Count(game, EventKind.Collided) == 0, $"hit the moon: {where}");
        }
    }

    [Fact]
    public void A_flown_course_replays_exactly()
    {
        var game = Follow(Setup.TwoShips(Away), new Vec3(3000, 1000, -9000), new Vec3(-4000, 0, -12000)).Run(40);
        Assert.Equal(game.DescribeWorld(), Session.Replay(game.Commands).DescribeWorld());
    }
}
