// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public class SystemsTests
{
    private static readonly Vec3 Near = new(0, 0, -8000);

    [Fact]
    public void Too_much_demand_drains_the_battery_and_then_everything_suffers()
    {
        var game = Setup.TwoShips(Near).Do(new SetShields("us", true));
        foreach (var system in Enum.GetValues<PowerSystem>()) game.Do(new SetPower("us", system, 2)); // held to 1.25
        Assert.Equal(1.25, game.Us().Power[PowerSystem.Engines]);
        game.Run(60);
        Assert.Equal(3000 - 60 * 25, game.Us().Battery, 1);
        game.Run(70);
        Assert.Equal(0.8, game.Us().Supply, 0.001);
        Assert.Single(game.World.Events, e => e.Kind == EventKind.PowerShort);
    }

    [Fact]
    public void Shields_recharge_faster_with_more_power()
    {
        double Recovered(double level)
        {
            var game = Setup.TwoShips(Near).Do(new SetShields("us", true), new SetPower("us", PowerSystem.Shields, level));
            game.Us().shields[(int)Facing.Left] = 0;
            return game.Run(10).Us().Shields[(int)Facing.Left];
        }
        Assert.Equal(25, Recovered(1), 0.5);
        Assert.Equal(12.5, Recovered(0.5), 0.5);
    }

    [Fact]
    public void Repairs_follow_the_priority_list()
    {
        var game = Setup.TwoShips(Near).Do(new SetRepairs("us", ["bridge", "lantern"]));
        foreach (var id in new[] { "plant", "lantern", "bridge" }) game.Us().Part(id).Condition = 100;
        game.Run(10);
        Assert.Equal(100 + 90 * Crews.Skill(game.Us()), game.Us().Part("bridge").Condition, 0.01);
        Assert.Equal(100 + 90 * Crews.Skill(game.Us()), game.Us().Part("lantern").Condition, 0.01);
        Assert.Equal(100, game.Us().Part("plant").Condition);
        game.Until(() => game.Happened(EventKind.PartRepaired, "us", "bridge"), 60);
    }

    [Fact]
    public void A_wrecked_weapon_can_be_patched_up_slowly_but_stays_weak()
    {
        var game = Setup.TwoShips(Near);
        var beam = game.Us().Part("beam-dorsal");
        (beam.Condition, beam.Wrecked) = (0, true);
        var seconds = game.Until(() => beam.Works, 200);
        Assert.InRange(seconds, 45, 120);
        game.Run(120);
        Assert.Equal(beam.Strength * 0.6, beam.Condition, 0.01);
    }

    [Fact]
    public void A_ship_without_sensors_can_still_see_and_fight_close_by()
    {
        var game = Setup.TwoShips(Near).Do(new SetShields("us", true), new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam));
        (game.Us().Part("lantern").Condition, game.Us().Part("lantern").Wrecked) = (0, true);
        game.Run(12);
        Assert.Equal("them", game.Us().Target);
        Assert.True(game.World.Events.Count(e => e.Kind == EventKind.WeaponFired && e.Ship == "us") >= 3);
        game.Do(new Scan("us", "them"));
        Assert.True(game.Happened(EventKind.Refused, "us", "the sensors are out"));
    }

    [Fact]
    public void A_weapon_says_what_is_stopping_it()
    {
        var game = Setup.TwoShips(Near);
        var (us, beam) = (game.Us(), game.Us().Weapons[0]);
        WeaponState State() => game.World.StateOf(us, beam);
        Assert.Equal(WeaponState.NoTarget, State());
        game.Do(new SetTarget("us", "them"));
        Assert.Equal(WeaponState.Ready, State());
        game.Do(new OpenFire("us", WeaponType.Beam)).Run(1);
        Assert.Equal(WeaponState.Firing, State());
        game.Run(0.5);
        Assert.Equal(WeaponState.Charging, State());
        us.Part("fire-control").Condition = 0;
        Assert.Equal(WeaponState.NoFireControl, State());
        beam.Condition = 1;
        Assert.Equal(WeaponState.Disabled, State());
        beam.Condition = 0;
        Assert.Equal(WeaponState.Destroyed, State());
    }

    [Fact]
    public void Sensors_detect_and_lose_ships_by_range()
    {
        var game = Setup.TwoShips(new(0, 0, -140000));
        Assert.True(game.Us().Sees("them"));
        Assert.False(game.Them().Sees("us")); // its sensors are weaker
        game.Do(new SetPower("us", PowerSystem.Sensors, 0.5)).Run(1);
        Assert.False(game.Us().Sees("them"));
        Assert.True(game.Happened(EventKind.LostContact, "us"));
    }

    [Fact]
    public void A_scan_takes_time_and_reveals_findings()
    {
        var game = Setup.TwoShips(Near).Do(new AddBody("wreck", "Wreck", new(20000, 0, 0), 100, "It left the Aether violently.")).Run(1).Do(new Scan("us", "wreck"));
        game.Run(7);
        Assert.False(game.Us().Contacts.Single(c => c.Id == "wreck").Scanned);
        game.Run(2);
        Assert.Equal("It left the Aether violently.", game.Us().Contacts.Single(c => c.Id == "wreck").Findings);
        Assert.True(game.Happened(EventKind.ScanCompleted, "us"));
    }

    [Fact]
    public void Leaving_scan_range_breaks_the_scan()
    {
        var game = Setup.TwoShips(Near).Do(new Scan("us", "them")).Run(4);
        game.Them().Position = new(0, 0, -45000);
        game.Run(10);
        Assert.False(game.Us().Contacts[0].Scanned);
        Assert.True(game.Happened(EventKind.ScanBroken, "us"));
    }

    [Fact]
    public void Hails_change_a_captains_stance_by_what_their_people_value()
    {
        var game = Setup.TwoShips(Near).Do(new Hail("us", "them", Gesture.Offer)).Run(4);
        Assert.True(game.Happened(EventKind.Answered, "them", "Refused"));
        game.Do(new Hail("us", "them", Gesture.Courtesy), new Hail("us", "them", Gesture.Offer)).Run(4);
        Assert.True(game.Happened(EventKind.Answered, "them", "Accepted"));
        var stance = game.Them().Stances["us"];
        Assert.Equal((20, 43, 65), (stance.Fear, stance.Trust, stance.Standing));
        game.Do(new Hail("us", "them", Gesture.Courtesy)); // said twice, worth half
        Assert.Equal(47, stance.Trust);
    }

    [Fact]
    public void A_mission_can_add_its_own_things_to_say()
    {
        var game = Setup.TwoShips(Near).Do(new Hail("us", "them", Gesture.Courtesy, "wreck"));
        Assert.True(game.Happened(EventKind.Refused, "us", "there is nothing to say about that"));
        game.Do(new AddTopic(new("wreck", "them", "Ask about the wreck", Gesture.Question)), new Hail("us", "them", Gesture.Courtesy, "wreck")).Run(4);
        Assert.True(game.Happened(EventKind.Hailed, "us", "wreck")); // what a mission listens for
        Assert.True(game.Happened(EventKind.Answered, "them", "Heard"));
        Assert.Equal(38, game.Them().Stances["us"].Trust); // taken as a question
        Assert.Empty(game.Do(new RemoveTopic("wreck")).World.Topics);
    }

    [Fact]
    public void A_captain_gives_in_to_a_demand_only_when_there_is_no_way_out()
    {
        var game = Setup.TwoShips(Near, new Order(OrderKind.Hold)).Do(new Hail("us", "them", Gesture.Demand)).Run(4);
        Assert.True(game.Happened(EventKind.Answered, "them", "Refused"));
        foreach (var weapon in game.Them().Weapons) weapon.Condition = 0;
        game.Do(new Hail("us", "them", Gesture.Demand)).Run(4);
        Assert.True(game.Them().Surrendered);
    }

    [Fact]
    public void Raising_shields_and_firing_are_noticed()
    {
        var game = Setup.TwoShips(Near).Do(new SetShields("us", true));
        Assert.Equal((40, 20), (game.Them().Stances["us"].Fear, game.Them().Stances["us"].Trust));
        game.Do(new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam)).Run(12);
        Assert.Equal((70, 0), (game.Them().Stances["us"].Fear, game.Them().Stances["us"].Trust));
    }

    [Fact]
    public void Orders_that_make_no_sense_are_refused_with_a_reason()
    {
        var game = Setup.TwoShips(new(0, 0, -500000)).Do(new SetTarget("us", "them"), new OpenFire("us", WeaponType.Pulse),
            new Scan("us", "nobody"), new SetCourse("ghost", Vec3.Ahead, 1), new Launch("us"));
        Assert.Equal(["the target is not on sensors", "no target", "the target is not on sensors", "no such ship", "no target"],
            game.World.Events.Where(e => e.Kind == EventKind.Refused).Select(e => e.Detail));
    }
}
