// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>Things adrift: towed, shouldered aside, struck with each other, broken up.</summary>
public class RockTests
{
    private const double Big = 400, Small = 120;

    /// <summary>Us, and a rock somewhere near. The other ship is far away.</summary>
    private static Session With(Vec3 at, Vec3 velocity = default, double radius = Big, Vec3? flaw = null, double strength = 0) =>
        Setup.TwoShips(new(0, 0, 140000), new Order(OrderKind.Hold)).Do(new AddRock("rock", "Rock", at, velocity, radius, Flaw: flaw, Strength: strength), new Tick());

    private static Rock TheRock(Session game, string id = "rock") => game.World.Rocks.Single(r => r.Id == id);
    private static bool Happened(Session game, EventKind kind, string ship) => game.World.Events.Any(e => e.Kind == kind && e.Ship == ship);

    [Fact]
    public void It_keeps_its_course_until_it_strikes_something()
    {
        var game = With(new(50000, 0, 0), new(0, 0, -200)).Do(new AddBody("moon", "Moon", new(50000, 3000, -40000), 10000));
        var fate = Rocks.FateOf(game.World, TheRock(game))!;
        Assert.True(fate.Strikes);
        Assert.Equal("moon", fate.Meets.Id);
        var took = game.Until(() => Happened(game, EventKind.Struck, "rock"), 300);
        Assert.Equal(fate.Seconds, took, 0.2);
        Assert.Empty(game.World.Rocks);
        Assert.False(game.Us().Sees("rock"));
    }

    [Fact]
    public void One_that_will_miss_says_by_how_much()
    {
        var game = With(new(50000, 0, 0), new(0, 0, -200)).Do(new AddBody("moon", "Moon", new(50000, 13000, -40000), 10000));
        var fate = Rocks.FateOf(game.World, TheRock(game))!;
        Assert.False(fate.Strikes);
        Assert.Equal(13000 - 10000 - Big, fate.Miss, 1);
        TheRock(game).Velocity = new(0, 0, 200);
        Assert.Null(Rocks.FateOf(game.World, TheRock(game)));
    }

    [Fact]
    public void A_tractor_beam_moves_a_big_one_slowly_and_a_small_one_fast()
    {
        double SpeedAfterTowing(double radius)
        {
            var game = With(new(0, 0, 2500), radius: radius).Do(new SetTarget("us", "rock"), new OpenFire("us", WeaponType.Tractor), new SetCourse("us", Vec3.Ahead, 1)).Run(60);
            Assert.True(TheRock(game).Held);
            Assert.InRange(game.Us().Position.DistanceTo(TheRock(game).Position), radius, 6000 + radius);
            return -TheRock(game).Velocity.Z;
        }
        Assert.InRange(SpeedAfterTowing(Big), 8, 25);
        Assert.InRange(SpeedAfterTowing(Small), 250, 700);
    }

    [Fact]
    public void One_that_is_let_go_flies_on()
    {
        var game = With(new(0, 0, 2000), radius: Small).Do(new SetTarget("us", "rock"), new OpenFire("us", WeaponType.Tractor), new SetCourse("us", Vec3.Ahead, 1)).Run(60);
        game.Do(new CeaseFire("us", WeaponType.Tractor)).Run(1);
        var speed = TheRock(game).Velocity;
        game.Do(new SetCourse("us", Vec3.Up, 1)).Run(20);
        Assert.Equal(speed, TheRock(game).Velocity);
    }

    [Fact]
    public void A_shield_throws_it_aside_for_a_price()
    {
        var game = With(new(0, 0, -6000)).Do(new SetShields("us", true)).Run(2);
        var shield = game.Us().Shields[(int)Facing.Front];
        game.Do(new SetManeuver("us", ManeuverKind.Ram, "rock"));
        game.Until(() => Happened(game, EventKind.Deflected, "rock"), 60);
        Assert.InRange(-TheRock(game).Velocity.Z, 35, 65);
        Assert.InRange(game.Us().Shields[(int)Facing.Front], 1, shield * 0.4);
        Assert.Equal(Setup.Meridian.Hull, game.Us().Hull);
        Assert.Equal(ManeuverKind.Intercept, game.Us().Maneuver.Kind);
    }

    [Fact]
    public void Without_shields_a_ship_can_lean_on_it_unharmed()
    {
        var game = With(new(0, 0, -3000)).Do(new SetManeuver("us", ManeuverKind.Ram, "rock")).Run(180);
        Assert.Equal(ManeuverKind.Ram, game.Us().Maneuver.Kind);
        Assert.InRange(-TheRock(game).Velocity.Z, 2, 40);
        Assert.Equal(Setup.Meridian.Hull, game.Us().Hull);
    }

    [Theory]
    [InlineData(-9000, 0, 0)]
    [InlineData(0, 0, 9000)]
    [InlineData(5000, 5000, 5000)]
    [InlineData(500, 0, -9000)]
    public void After_shouldering_a_moving_one_the_ship_stays_clear_of_it(double x, double y, double z)
    {
        var game = With(new(x, y, z), new(0, 0, -200)).Do(new SetShields("us", true)).Run(2).Do(new SetTarget("us", "rock"), new SetManeuver("us", ManeuverKind.Ram, "rock"));
        game.Until(() => Happened(game, EventKind.Deflected, "rock"), 120);
        game.Run(90);
        Assert.Equal(Setup.Meridian.Hull, game.Us().Hull);
        Assert.Single(game.World.Events, e => e.Kind == EventKind.Deflected);
        Assert.InRange(game.Us().Position.DistanceTo(TheRock(game).Position), 1500, 4000);
    }

    [Fact]
    public void Meeting_one_at_speed_without_shields_is_ruinous()
    {
        var game = With(new(0, 0, -9000)).Do(new TakeHelm("us", 0, 0, 0, 1)).Run(25);
        Assert.True(game.Us().Hull < Setup.Meridian.Hull * 0.4);
    }

    [Fact]
    public void The_helm_goes_around_one_by_itself()
    {
        var game = With(new(0, 0, -12000)).Do(new SetRoute("us", [new Vec3(0, 0, -24000)]), new SetManeuver("us", ManeuverKind.Route));
        game.Until(() => Happened(game, EventKind.CourseDone, "us"), 120);
        Assert.False(Happened(game, EventKind.Collided, "us"));
        Assert.Equal(Vec3.Zero, TheRock(game).Velocity);
    }

    [Theory]
    [InlineData(0, 0, -30000)]
    [InlineData(8000, 0, -20000)]
    [InlineData(-3000, 5000, 25000)]
    [InlineData(20000, -9000, 0)]
    [InlineData(-900, 100, -12000)]
    [InlineData(400, 300, 9000)]
    [InlineData(-15000, 2000, -40000)]
    public void Meeting_one_means_coming_up_beside_it(double x, double y, double z)
    {
        // Whichever way it comes, even straight at us.
        var game = With(new(x, y, z), new(0, 0, 200)).Do(new SetTarget("us", "rock"), new SetManeuver("us", ManeuverKind.Intercept, "rock")).Run(120);
        Assert.False(Happened(game, EventKind.Collided, "us"));
        Assert.InRange(game.Us().Position.DistanceTo(TheRock(game).Position), 1500, 4000);
        Assert.True(game.Us().Velocity.DistanceTo(TheRock(game).Velocity) < 15);
    }

    [Fact]
    public void One_rock_thrown_at_another_turns_it_aside()
    {
        var game = With(new(30000, 0, 0), new(0, 0, -200), strength: 1e9).Do(new AddRock("thrown", "Thrown", new(18000, 0, -4000), new(600, 0, 0), Small, Strength: 1e9));
        var before = TheRock(game).Velocity * TheRock(game).Mass + TheRock(game, "thrown").Velocity * TheRock(game, "thrown").Mass;
        game.Until(() => game.World.Events.Any(e => e.Kind == EventKind.Collided), 60);
        Assert.InRange(TheRock(game).Velocity.X, 5, 40);
        var after = TheRock(game).Velocity * TheRock(game).Mass + TheRock(game, "thrown").Velocity * TheRock(game, "thrown").Mass;
        Assert.True(before.DistanceTo(after) < before.Length * 1e-9);
    }

    [Fact]
    public void Weapons_break_it_up_and_the_pieces_keep_coming()
    {
        var game = With(new(0, 0, -5000), new(0, 30, 0), strength: 900).Do(new SetTarget("us", "rock"), new SetManeuver("us", ManeuverKind.Orbit, "rock"), new OpenFire("us", WeaponType.Beam), new OpenFire("us", WeaponType.Torpedo));
        game.Until(() => Happened(game, EventKind.Broken, "rock"), 60);
        Assert.Equal(["rock-1", "rock-2", "rock-3"], game.World.Rocks.Select(r => r.Id));
        game.Do(new Tick());
        Assert.Equal("rock-1", game.Us().Target);
        Assert.Equal(new Maneuver(ManeuverKind.Intercept, Target: "rock-1"), game.Us().Maneuver);
        Assert.Empty(game.Us().Firing);
        var all = game.World.Rocks.Aggregate(Vec3.Zero, (sum, r) => sum + r.Velocity * r.Mass) * (1 / game.World.Rocks.Sum(r => r.Mass));
        Assert.True(all.DistanceTo(new(0, 30, 0)) < 0.01);
        game.Run(20);
        Assert.Equal(3, game.World.Rocks.Count);
    }

    [Fact]
    public void Small_ones_turn_to_dust()
    {
        var game = With(new(0, 0, -4000), radius: 100, strength: 200).Do(new SetTarget("us", "rock"), new OpenFire("us", WeaponType.Beam));
        game.Until(() => Happened(game, EventKind.Broken, "rock"), 60);
        Assert.Empty(game.World.Rocks);
    }

    [Fact]
    public void The_cracked_side_is_the_place_to_hit()
    {
        double Damage(Vec3 flaw)
        {
            var game = With(new(0, 0, -5000), flaw: flaw).Do(new SetTarget("us", "rock"), new OpenFire("us", WeaponType.Beam)).Run(20);
            return TheRock(game).Strength - TheRock(game).Condition;
        }
        Assert.Equal(Damage(Vec3.Ahead) * 3, Damage(Vec3.Ahead * -1), 0.01);
    }

    [Fact]
    public void A_mission_can_set_one_adrift()
    {
        const string text = """
            { "id": "rocks", "title": "x", "summary": "x", "player": "us",
              "factions": [ { "id": "concord", "name": "x", "firstStance": {}, "values": {} } ],
              "bodies": [ { "id": "moon", "name": "Moon", "position": [0, 0, -60000], "radius": 9000 },
                          { "id": "rock", "name": "Rock", "position": [0, 0, -40000], "radius": 300, "velocity": [0, 0, -500], "mass": 2e8, "flaw": [0, 1, 0] } ],
              "ships": [ { "id": "us", "package": "meridian", "faction": "concord", "position": [0, 0, 0] } ],
              "triggers": [ { "id": "hit", "when": { "event": { "kind": "struck", "ship": "rock", "other": "moon" } }, "do": [ { "end": "x" } ] },
                            { "id": "piece", "when": { "event": { "kind": "struck", "ship": "rock-2-1" } }, "do": [ { "end": "x" } ] } ],
              "endings": [ { "id": "x", "title": "x", "lines": [] } ] }
            """;
        var game = new Session().Do(new StartMission(MissionFile.Read(text, "rocks"), new Dictionary<string, ShipSpec> { ["meridian"] = Setup.Meridian }), new Tick());
        Assert.DoesNotContain(game.World.Events, e => e.Kind == EventKind.Refused);
        Assert.Equal(2e8, TheRock(game).Mass);
        Assert.Contains("moon-1", Assert.Single(MissionFile.Check(MissionFile.Read(text.Replace("rock-2-1", "moon-1"), "rocks"), new Dictionary<string, ShipSpec> { ["meridian"] = Setup.Meridian })));
        game.Until(() => game.World.Mission!.Ending == "x", 60);
    }

    [Fact]
    public void It_all_replays_exactly()
    {
        var game = With(new(0, 0, -5000), new(0, 30, 0), strength: 900).Do(new SetTarget("us", "rock"), new OpenFire("us", WeaponType.Beam), new OpenFire("us", WeaponType.Torpedo)).Run(40);
        game.Do(new SetTarget("us", game.World.Rocks[0].Id), new OpenFire("us", WeaponType.Tractor)).Run(20);
        Assert.Equal(game.DescribeWorld(), Session.Replay(game.Commands).DescribeWorld());
    }
}
