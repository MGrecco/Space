// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace FirstLight.Core.Tests;

public class ReplayTests
{
    /// <summary>A short battle that uses every kind of command.</summary>
    private static Session Battle() => Setup.TwoShips(new(12000, 2000, -30000), new Order(OrderKind.Approach, "us", 6000))
        .Do(new AddBody("orr", "Orr", new(0, -9000, -15000), 5000, "Grey dust.")).Run(1)
        .Do(new Hail("us", "them", Gesture.Courtesy), new Scan("us", "orr"), new SetManeuver("us", ManeuverKind.Intercept, "them", 7000)).Run(25)
        .Do(new SetPower("us", PowerSystem.Shields, 1.25), new SetPower("us", PowerSystem.Sensors, 0.5), new SetRepairs("us", ["lantern"])).Run(10)
        .Do(new SetShields("us", true), new SetTarget("us", "them", "fire-control"), new OpenFire("us", WeaponType.Beam), new Launch("us"),
            new SetManeuver("us", ManeuverKind.Orbit, "them", 5000), new SetOrder("them", new Order(OrderKind.Attack, "us"))).Run(20)
        .Do(new CeaseFire("us", WeaponType.Beam), new TakeHelm("us", 0.3, -1, 0.2, 1)).Run(10)
        .Do(new SetCourse("us", new(1, 0.2, 0.4), 1)).Run(10);

    [Fact]
    public void Replaying_the_log_rebuilds_the_same_world()
    {
        var game = Battle();
        Assert.True(game.Us().Hull < Setup.Meridian.Hull || game.Them().Hull < Setup.Oath.Hull, "the battle should do some damage");
        Assert.DoesNotContain(game.World.Events, e => e.Kind == EventKind.Refused);
        Assert.Equal(game.DescribeWorld(), Session.Replay(game.Commands).DescribeWorld());
    }

    [Fact]
    public void A_saved_log_loads_into_the_same_world()
    {
        var game = Battle();
        Assert.Equal(game.DescribeWorld(), Session.Load(game.SaveCommands()).DescribeWorld());
    }

    [Fact]
    public void Every_command_can_be_saved()
    {
        var used = Battle().Do(new Surrender("us"), new SetRoute("us", [new Vec3(0, 0, -9000)]), new RideCurrent("us", new(0, 0, -90000)), new AddRock("rock", "Rock", Vec3.Up, Vec3.Ahead, 100, Flaw: Vec3.Up), new AddTopic(new("wreck", "them", "Ask about the wreck", Gesture.Question)), new RemoveTopic("wreck"), new SetBeams("us", BeamSetting.Crew), new AcceptTow("them", "us"), new Board("us"), new DoDrill("us", Drill.HardTurn), new TakeCommand("us"), new OrderCrew("us", "x"), new AnswerHold("us", true), new Continue("us"), new Say("us", "x"), new Ask("us", "x"), new StartMission(new("x", "", "", "us", [], [], [], []), new Dictionary<string, ShipSpec>())).Commands.Select(c => c.GetType()).ToHashSet();
        Assert.DoesNotContain(typeof(ICommand).Assembly.GetTypes(), t => !t.IsInterface && t.IsAssignableTo(typeof(ICommand)) && !used.Contains(t));
    }

    /// <summary>The same battle must come out the same on every machine. This
    /// value was recorded on an Apple Silicon Mac; CI checks it on an Intel-type
    /// Linux machine. It changes whenever the rules, or the ships' numbers, do.</summary>
    [Fact]
    public void The_battle_is_identical_on_every_machine()
    {
        var mark = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Battle().DescribeWorld())))[..16];
        Assert.Equal("F4CB543E4FD6FE65", mark);
    }
}
