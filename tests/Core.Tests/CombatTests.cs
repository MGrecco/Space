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
        Assert.True(them.Shields[(int)Facing.Front] < Setup.Oath.Shields.Strength.Front);
        Assert.Equal(Setup.Oath.Shields.Strength.Rear, them.Shields[(int)Facing.Rear]);
        Assert.Equal(Setup.Oath.Hull, them.Hull);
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
        Assert.True(game.Them().Hull < Setup.Oath.Hull);
        Assert.Single(game.World.Events, e => e.Kind == EventKind.ShieldDown);
        game.Run(90);
        Assert.False(game.Them().ShieldsDown[(int)Facing.Front]);
    }

    [Fact]
    public void Without_shields_the_hull_and_the_targeted_part_are_hurt()
    {
        var game = Setup.TwoShips(Near).Do(new SetTarget("us", "them", "sensor-mast"), new OpenFire("us", WeaponType.Beam)).Run(11);
        Assert.True(game.Them().Hull < Setup.Oath.Hull);
        Assert.True(game.Them().Part("sensor-mast").Condition < Setup.Oath.Subsystems.First(p => p.Id == "sensor-mast").Strength);
        Assert.True(game.Happened(EventKind.PartDisabled, "them", "sensor-mast"));
        Assert.Equal(0, game.Them().Effect(PowerSystem.Sensors));
        Assert.True(game.Run(1).Them().Sees("us")); // by eye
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
        Assert.Equal(Setup.Oath.Hull - 2 * Setup.Meridian.Weapons[2].Damage, game.Them().Hull);
        game.Run(30);
        var tube = (Weapon)game.Us().Part("tube-bow");
        Assert.Equal((2, 20), (tube.Ready, tube.Aboard));
    }

    [Fact]
    public void A_section_breaks_off_with_its_parts_and_they_cannot_be_repaired()
    {
        var game = Setup.TwoShips(Near);
        var prow = game.Them().Sections.Single(s => s.Id == "section-prow");
        prow.Condition = 10;
        game.Do(new SetTarget("us", "them", "beam-prow"), new OpenFire("us", WeaponType.Beam)).Run(1);
        Assert.True(prow.Lost);
        Assert.Single(game.World.Events, e => e is { Kind: EventKind.SectionLost, Ship: "them", Detail: "section-prow" });
        Assert.Equal(WeaponState.Gone, game.World.StateOf(game.Them(), (Weapon)game.Them().Part("beam-prow")));
        game.Do(new CeaseFire("us", WeaponType.Beam)).Run(200);
        Assert.Equal(0, game.Them().Part("beam-prow").Condition);
    }

    [Fact]
    public void Each_beam_must_recharge()
    {
        var game = Setup.TwoShips(Near).Do(new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam)).Run(0.5);
        var beam = game.Us().Weapons[0];
        Assert.Equal("them", beam.FiringAt);
        Assert.Null(game.Run(1.5).Us().Weapons[0].FiringAt);
        game.Until(() => beam.FiringAt == "them", 5);
    }

    [Theory]
    [InlineData(0, 0, -8000)]
    [InlineData(-8000, 0, 0)]
    [InlineData(8000, 0, 0)]
    [InlineData(0, 0, 8000)]
    [InlineData(3000, 8000, 0)]
    [InlineData(-3000, -8000, 0)]
    public void Beams_fire_from_several_places_on_any_side_and_far_more_often_than_torpedoes(double x, double y, double z)
    {
        var game = Setup.TwoShips(new(x, y, z), theirs: Setup.Oath with { Hull = 1e6 })
            .Do(new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam), new OpenFire("us", WeaponType.Torpedo)).Run(30);
        var shots = game.World.Events.Where(e => e.Kind == EventKind.WeaponFired && e.Ship == "us").Select(e => e.Detail!).ToList();
        Assert.True(shots.Where(id => id.StartsWith("beam")).Distinct().Count() >= 2, "at least two emitters bear");
        Assert.True(shots.Count(id => id.StartsWith("beam")) >= 5 * Math.Max(1, shots.Count(id => id.StartsWith("tube"))), string.Join(" ", shots));
        // They take turns rather than firing all at once.
        var starts = game.World.Events.Where(e => e.Kind == EventKind.WeaponFired && e.Detail!.StartsWith("beam")).Select(e => e.Tick).ToList();
        Assert.Equal(starts.Count, starts.Distinct().Count());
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

    /// <summary>Simply closing in and firing everything should still take a while.</summary>
    [Fact]
    public void A_simple_brawl_is_not_over_at_once()
    {
        var times = new List<double>();
        var wins = 0;
        for (var i = 0; i < 24; i++)
        {
            var (angle, distance) = (i * Exact.Pi / 12, 12000 + i % 4 * 8000);
            var game = Setup.TwoShips(new(Exact.Sin(angle) * distance, (i % 5 - 2) * 2000, -Exact.Cos(angle) * distance), new Order(OrderKind.Attack, "us"))
                .Do(new SetShields("us", true), new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam),
                    new OpenFire("us", WeaponType.Torpedo), new SetManeuver("us", ManeuverKind.Intercept, "them"));
            times.Add(game.Until(() => game.Us().Destroyed || !game.Us().CanFight || game.Them().Destroyed || game.Them().Surrendered, 1200));
            if (!game.Us().Destroyed && game.Us().CanFight) wins++;
        }
        times.Sort();
        var report = $"Meridian won {wins} of 24 brawls; seconds: {string.Join(" ", times.Select(t => Math.Round(t)))}";
        Assert.True(times[12] > 170, report);
        TestContext.Current.TestOutputHelper?.WriteLine(report);
    }

    /// <summary>Miguel's target: a duel between the two ships, both flying
    /// themselves, normally takes 5 to 6 minutes, and either can win.
    /// It ends when one is destroyed, surrenders or gets away. Measured
    /// from 24 places around the Meridian at four distances.</summary>
    [Fact]
    public void A_typical_duel_takes_five_to_six_minutes_and_either_ship_can_win()
    {
        var times = new List<double>();
        var wins = 0;
        for (var i = 0; i < 24; i++)
        {
            var (angle, distance) = (i * Exact.Pi / 12, 12000 + i % 4 * 8000);
            var game = Setup.TwoShips(new(Exact.Sin(angle) * distance, (i % 5 - 2) * 2000, -Exact.Cos(angle) * distance), new Order(OrderKind.Attack, "us"))
                .Do(new SetOrder("us", new Order(OrderKind.Attack, "them")));
            times.Add(game.Until(() => Out(game.Us()) || Out(game.Them()), 1200));
            if (Out(game.Them())) wins++;
        }
        times.Sort();
        var report = $"Meridian won {wins} of 24; seconds: {string.Join(" ", times.Select(t => Math.Round(t)))}";
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.True((times[11] + times[12]) / 2 is >= 300 and <= 360, report);
        Assert.True(wins is > 2 and < 22, report);

        static bool Out(Ship ship) => ship.Destroyed || ship.Surrendered || ship.Order!.Kind == OrderKind.Hold;
    }
}
