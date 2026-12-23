// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public class CombatTests
{
    private static readonly Vec3 Near = new(0, 0, -8000);

    [Fact]
    public void Shields_take_damage_on_the_side_that_is_hit()
    {
        var game = Setup.TwoShips(Near).Do(new SetShields("them", true), new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam)).Run(2);
        var them = game.Them();
        Assert.True(them.Shields[(int)Facing.Front] < 2200);
        Assert.Equal(1200, them.Shields[(int)Facing.Rear]);
        Assert.Equal(4200, them.Hull);
        Assert.InRange(game.World.Events.Count(e => e.Kind == EventKind.ShieldHit), 1, 3);
    }

    [Theory]
    [InlineData(0, 0, -1, Facing.Front)]
    [InlineData(0, 0, 1, Facing.Rear)]
    [InlineData(-1, 0, 0, Facing.Left)]
    [InlineData(1, 0, 0, Facing.Right)]
    [InlineData(0, 1, 0, Facing.Top)]
    [InlineData(0, -1, 0, Facing.Bottom)]
    public void Each_direction_meets_its_own_shield(double x, double y, double z, Facing side) =>
        Assert.Equal(side, Combat.FacingOf(new(x, y, z)));

    [Fact]
    public void A_collapsed_shield_stays_down_until_it_has_recovered_a_tenth()
    {
        var game = Setup.TwoShips(Near).Do(new SetShields("them", true), new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam));
        game.Them().shields[(int)Facing.Front] = 50;
        game.Run(3).Do(new CeaseFire("us", WeaponType.Beam));
        Assert.True(game.Them().ShieldsDown[(int)Facing.Front]);
        Assert.True(game.Them().Hull < 4200);
        Assert.Single(game.World.Events, e => e.Kind == EventKind.ShieldDown);
        game.Run(20);
        Assert.False(game.Them().ShieldsDown[(int)Facing.Front]);
    }

    [Fact]
    public void Without_shields_the_hull_and_the_targeted_part_are_hurt()
    {
        var game = Setup.TwoShips(Near).Do(new SetTarget("us", "them", "sensor-mast"), new OpenFire("us", WeaponType.Beam)).Run(3);
        Assert.True(game.Them().Hull < 4200);
        Assert.True(game.Them().Part("sensor-mast").Condition < 450);
        Assert.True(game.Happened(EventKind.PartDisabled, "them", "sensor-mast"));
        Assert.Equal(0, game.Them().Effect(PowerSystem.Sensors));
        Assert.False(game.Run(1).Them().Sees("us"));
    }

    [Theory]
    [InlineData(0, 0, -5000, true, true)]    // ahead: both
    [InlineData(5000, 0, 0, true, false)]    // starboard: the beam only
    [InlineData(0, 0, 5000, false, false)]   // astern: neither
    [InlineData(0, 4500, -2000, true, false)] // above: the beam only
    public void Weapons_fire_only_inside_their_arcs(double x, double y, double z, bool beam, bool tube)
    {
        var game = Setup.TwoShips(new(x, y, z));
        Assert.Equal(beam, Combat.CanHit(game.World, game.Us(), (Weapon)game.Us().Part("beam-dorsal"), game.Them()));
        Assert.Equal(tube, Combat.CanHit(game.World, game.Us(), (Weapon)game.Us().Part("tube-bow"), game.Them()));
    }

    [Fact]
    public void Arcs_know_port_from_starboard()
    {
        foreach (var (x, side) in new[] { (-3000.0, "battery-port"), (3000.0, "battery-starboard") })
        {
            var game = Setup.TwoShips(new(x, 0, 0), us: Setup.Oath);
            var able = game.Us().Weapons.Where(w => w.Spec.Type == WeaponType.Pulse && Combat.CanHit(game.World, game.Us(), w, game.Them()));
            Assert.Equal([side], able.Select(w => w.Id));
        }
    }

    [Fact]
    public void A_moon_blocks_fire()
    {
        var game = Setup.TwoShips(Near).Do(new AddBody("orr", "Orr", new(0, 0, -4000), 1000));
        Assert.False(Combat.CanHit(game.World, game.Us(), game.Us().Weapons[0], game.Them()));
    }

    [Fact]
    public void Torpedoes_turn_to_follow_run_out_and_are_reloaded()
    {
        var game = Setup.TwoShips(new(6000, 0, -10000)).Do(new SetCourse("them", Vec3.Up, 1), new SetTarget("us", "them"), new Launch("us"), new Launch("us"), new Launch("us"));
        Assert.True(game.Happened(EventKind.Refused, "us", "no tube can fire at the target"));
        Assert.Equal(2, game.World.Projectiles.Count);
        game.Until(() => game.World.Projectiles.Count == 0, 30);
        Assert.Equal(4200 - 700, game.Them().Hull);
        game.Run(30);
        var tube = (Weapon)game.Us().Part("tube-bow");
        Assert.Equal((2, 20), (tube.Ready, tube.Aboard));
    }

    [Fact]
    public void Beams_must_recharge()
    {
        var game = Setup.TwoShips(Near).Do(new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam)).Run(1);
        Assert.Equal("them", game.Us().Weapons[0].FiringAt);
        Assert.Null(game.Run(3).Us().Weapons[0].FiringAt);
        Assert.Equal("them", game.Run(5.5).Us().Weapons[0].FiringAt);
    }

    [Fact]
    public void Losing_a_critical_part_destroys_the_ship()
    {
        var game = Setup.TwoShips(Near);
        game.Them().Part("plant").Condition = 1;
        game.Do(new SetTarget("us", "them", "plant"), new OpenFire("us", WeaponType.Beam)).Run(1);
        Assert.True(game.Them().Destroyed);
        Assert.True(game.Happened(EventKind.ShipDestroyed, "them"));
        Assert.Null(game.Run(1).Us().Target);
    }

    [Fact]
    public void Two_ships_ordered_to_attack_fight_to_the_end()
    {
        var game = Setup.TwoShips(new(5000, 1000, -30000), new Order(OrderKind.Attack, "us")).Do(new SetOrder("us", new Order(OrderKind.Attack, "them")));
        var seconds = game.Until(() => game.Us().Destroyed || game.Them().Destroyed, 900);
        Assert.InRange(seconds, 45, 900);
        Assert.True(game.Us().Hull < 3000 && game.Them().Hull < 4200, "both were hurt");
    }
}
