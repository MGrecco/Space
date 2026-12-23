// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>Captains, crews, boarding, and beams that do not kill.</summary>
public class CrewTests
{
    private static readonly Vec3 Near = new(0, 0, -3500);
    private static readonly Faction Throne = Setup.Throne with { Shame = 65, Discipline = 50 };

    private static Session Facing(Captain? captain, Vec3? at = null, ShipSpec? theirs = null, Order? order = null)
    {
        var place = at ?? Near;
        return new Session().Do(new AddFaction(Setup.Concord), new AddFaction(Throne),
            new AddShip("us", Setup.Meridian, "concord", Vec3.Zero, Vec3.Ahead),
            new AddShip("them", theirs ?? Setup.Oath.Unrepaired(), "throne", place, -place, order ?? new Order(OrderKind.Attack, "us"), captain), new Tick());
    }

    // ---- Captains ----

    private static readonly Officer Hardliner = new("Second", Loyalty: 5, Resolve: 100, Pride: 100, Care: 0);

    /// <summary>A ship in a bad way: its captain has every reason to give up.</summary>
    private static Session Hopeless(Captain? captain, int insults = 0, double hull = 0.12, int gunsLeft = 1)
    {
        var game = Facing(captain);
        for (var i = 0; i < insults; i++) game.Do(new Hail("us", "them", Gesture.Demand), new Hail("us", "them", Gesture.Warning));
        var them = game.Them();
        them.Hull = them.Spec.Hull * hull;
        foreach (var weapon in them.weapons.Skip(gunsLeft)) weapon.Condition = 0;
        for (var i = 0; i < 6; i++) them.shields[i] = 0;
        return game;
    }

    [Fact]
    public void A_captain_without_hope_wavers_and_then_surrenders_though_still_armed()
    {
        var game = Hopeless(new Captain("Usual")).Run(3);
        Assert.True(game.Them().CanFight);
        Assert.True(game.Happened(EventKind.Wavering, "them"));
        Assert.False(game.Them().Surrendered);
        game.Run(12);
        Assert.True(game.Them().Surrendered);
    }

    [Fact]
    public void Ships_without_a_captain_and_ships_hardly_hurt_fight_on()
    {
        Assert.False(Hopeless(null).Run(20).Them().Surrendered);
        var game = Hopeless(new Captain("Usual", 0, 0, 100));
        game.Them().Hull = game.Them().Spec.Hull * 0.9;
        Assert.False(game.Run(20).Them().Surrendered);
    }

    [Fact]
    public void Who_they_are_decides_when_they_yield()
    {
        var game = Hopeless(new Captain("Usual"));
        double Below(int resolve, int pride, int care) => Command.YieldsBelow(game.World, game.Them(), game.Us(), resolve, pride, care);
        Assert.True(Below(10, 50, 50) > Below(90, 50, 50), "the timid yield sooner");
        Assert.True(Below(50, 10, 50) > Below(50, 90, 50), "the proud yield later");
        Assert.True(Below(50, 50, 90) > Below(50, 50, 10), "those who care for their crew yield sooner");
        var proud = Below(50, 50, 50);
        game.Do(new AddFaction(Throne with { Shame = 0 }));
        Assert.True(Below(50, 50, 50) > proud, "a people without shame in it yield sooner");
    }

    [Fact]
    public void An_unscanned_enemy_looks_stronger_than_it_is()
    {
        var game = Facing(new Captain("Usual"));
        game.Us().Hull *= 0.2;
        var guess = Command.ChanceOf(game.World, game.Them(), game.Us());
        game.Them().contacts.Single(c => c.Id == "us").Scanned = true;
        Assert.True(Command.ChanceOf(game.World, game.Them(), game.Us()) > guess);
    }

    [Fact]
    public void A_shamed_captain_who_would_surrender_loses_the_ship_to_a_hardliner()
    {
        var captain = new Captain("Hask", Second: Hardliner);
        var game = Hopeless(captain, insults: 3, hull: 0.25, gunsLeft: 8).Run(14); // bad, but not beyond all hope
        Assert.Contains(game.World.Events, e => e is { Kind: EventKind.Mutiny, Ship: "them", Other: "Second", Detail: "fight" });
        Assert.False(game.Them().Surrendered);
        Assert.Equal("Second", game.Them().Captain!.Name);
        // The same captain, respected, is obeyed.
        Assert.True(Hopeless(captain with { Second = Hardliner with { Loyalty = 70 } }).Run(14).Them().Surrendered);
    }

    [Fact]
    public void A_crew_can_refuse_to_die_for_a_fanatic()
    {
        var game = Hopeless(new Captain("Fanatic", 100, 100, 0, new Officer("Second", Loyalty: 5, Resolve: 0, Pride: 0, Care: 100)), insults: 3, hull: 0.25, gunsLeft: 8).Run(40);
        Assert.Contains(game.World.Events, e => e is { Kind: EventKind.Mutiny, Detail: "yield" });
        Assert.True(game.Them().Surrendered);
    }

    // ---- Disabling beams ----

    [Fact]
    public void Disabling_beams_knock_a_part_out_and_spare_the_hull_and_crew()
    {
        (double Hull, double Part, double Crew) After(bool disable)
        {
            var game = Facing(null, order: new Order(OrderKind.Hold)).Do(new SetBeams("us", disable ? BeamSetting.Disable : BeamSetting.Full), new SetTarget("us", "them", "beam-prow"), new OpenFire("us", WeaponType.Beam));
            game.Them().Order = null; // it does not fight back
            game.Run(60);
            var part = game.Them().Part("beam-prow");
            Assert.False(part.Works);
            return (game.Them().Hull / game.Them().Spec.Hull, part.Condition, game.Them().Crew / 290);
        }
        var (gentle, full) = (After(true), After(false));
        Assert.True(gentle.Part > 0 && full.Part == 0);
        Assert.True(gentle.Hull > 0.85 && full.Hull < 0.6, $"{gentle} {full}");
        Assert.True(gentle.Crew > 0.95 && full.Crew < 0.8, $"{gentle} {full}");
    }

    [Fact]
    public void Disabling_beams_never_destroy_a_ship()
    {
        var game = Facing(null).Do(new SetBeams("us", BeamSetting.Disable), new SetTarget("us", "them", "plant"), new OpenFire("us", WeaponType.Beam));
        game.Them().Order = null;
        game.Them().Hull = 300;
        game.Run(300);
        Assert.False(game.Them().Destroyed);
    }

    // ---- Tractor beam ----

    [Fact]
    public void A_tractor_beam_holds_a_ship_that_is_running_but_not_through_a_shield()
    {
        double Apart(bool shields)
        {
            var game = Facing(null, order: new Order(OrderKind.Hold));
            game.Them().Order = null;
            game.Do(new SetShields("them", shields), new SetTarget("us", "them"), new OpenFire("us", WeaponType.Tractor), new SetManeuver("them", ManeuverKind.Evade, "us")).Run(40);
            Assert.Equal(!shields, game.Them().Held);
            if (shields) Assert.Equal(WeaponState.Shielded, game.World.StateOf(game.Us(), (Weapon)game.Us().Part("tractor")) is var s && s == WeaponState.OutOfRange ? WeaponState.Shielded : s);
            return game.Apart();
        }
        Assert.True(Apart(shields: false) < 4500);
        Assert.True(Apart(shields: true) > 9000);
    }

    [Fact]
    public void Seizing_a_stranger_is_an_attack_but_a_welcome_tow_is_not()
    {
        Session Tow(bool welcome)
        {
            var game = Facing(new Captain("Usual"), order: new Order(OrderKind.Hold)).Do(new SetShields("them", welcome), new SetTarget("us", "them"));
            if (welcome) game.Do(new AcceptTow("them", "us"));
            return game.Do(new OpenFire("us", WeaponType.Tractor)).Run(2);
        }
        Assert.Equal(OrderKind.Attack, Tow(welcome: false).Them().Order!.Kind);
        var towed = Tow(welcome: true);
        Assert.Equal(OrderKind.Hold, towed.Them().Order!.Kind);
        Assert.True(towed.Them().Held && towed.Them().ShieldsRaised);
        Assert.True(Setup.TwoShips(Near).Do(new AcceptTow("them", "nobody")).Happened(EventKind.Refused, "them", "no such ship to be towed by"));
    }

    [Fact]
    public void A_ship_that_has_surrendered_can_be_towed()
    {
        var game = Hopeless(new Captain("Usual")).Run(15).Do(new SetTarget("us", "them"), new OpenFire("us", WeaponType.Tractor)).Run(2);
        Assert.True(game.Them().Surrendered && game.Them().Held);
        Assert.Null(game.Them().Order);
    }

    // ---- Beams against the crew, and morale ----

    [Fact]
    public void Beams_set_against_the_crew_spare_the_ship()
    {
        Ship After(BeamSetting setting)
        {
            var game = Facing(null, order: new Order(OrderKind.Hold)).Do(new SetBeams("us", setting), new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam));
            game.Them().Order = null;
            return game.Run(30).Them();
        }
        var (crew, full) = (After(BeamSetting.Crew), After(BeamSetting.Full));
        Assert.True(crew.Crew < full.Crew * 0.85, $"{crew.Crew} {full.Crew}");
        Assert.True(crew.Hull > crew.Spec.Hull * 0.9 && full.Hull < full.Spec.Hull * 0.7);
        Assert.All(crew.Parts, p => Assert.True(p.Works));
    }

    [Fact]
    public void Morale_falls_with_losses_lifts_the_other_side_and_settles()
    {
        var game = Facing(null, order: new Order(OrderKind.Hold)).Do(new SetTarget("us", "them"), new OpenFire("us", WeaponType.Beam));
        game.Them().Order = null;
        game.Run(35);
        Assert.True(game.Them().Morale < 45, $"{game.Them().Morale}");
        Assert.True(game.Us().Morale > 65, $"{game.Us().Morale}");
        var low = game.Do(new CeaseFire("us", WeaponType.Beam)).Run(1).Them().Morale;
        Assert.Equal(low + 3, game.Run(60).Them().Morale, 0.1);
        game.Run(1500);
        Assert.Equal(Morale.Steady, game.Them().Morale, 0.01);
        Assert.Equal(Morale.Steady, game.Us().Morale, 0.01);
    }

    [Fact]
    public void A_shaken_crew_brings_surrender_and_mutiny_nearer_and_works_slower()
    {
        var game = Hopeless(new Captain("Hask", Second: Hardliner));
        double Yields() => Command.YieldsBelow(game.World, game.Them(), game.Us(), 50, 50, 50);
        double Grip() => Command.GripOf(game.World, game.Them(), game.Us());
        var (yields, grip, skill) = (Yields(), Grip(), Crews.Skill(game.Them()));
        game.Them().Morale = 20;
        Assert.True(Yields() > yields && Grip() < grip && Crews.Skill(game.Them()) < skill);
    }

    // ---- Boarding ----

    private static Session Boarded(int ours, int theirs, double experience = 50, int teams = 9)
    {
        var small = Setup.Oath.Unrepaired() with { Crew = new(theirs, 0, 50) };
        var game = new Session().Do(new AddFaction(Setup.Concord), new AddFaction(Throne),
            new AddShip("us", Setup.Meridian with { Crew = new(ours, ours / 4, experience) }, "concord", Vec3.Zero, Vec3.Ahead),
            new AddShip("them", small, "throne", Near, -Near), new Tick(), new SetTarget("us", "them"));
        for (var i = 0; i < teams; i++) game.Do(new Board("us")).Run(5.1);
        return game.Run(150);
    }

    [Fact]
    public void A_large_crew_takes_a_small_one_but_not_the_other_way_around()
    {
        var game = Boarded(ours: 400, theirs: 120);
        var prize = game.Them();
        Assert.Equal(("us", "concord"), (prize.Captor, prize.Faction));
        Assert.True(prize.Crew > 10);
        Assert.True(game.Happened(EventKind.Captured, "them"));
        // It takes our orders now.
        game.Do(new SetOrder("them", new Order(OrderKind.Approach, "us", 2500))).Run(20);
        Assert.Equal(OrderKind.Approach, prize.Order!.Kind);

        game = Boarded(ours: 120, theirs: 400);
        Assert.Null(game.Them().Captor);
        Assert.True(game.Happened(EventKind.BoardersLost, "them"));
    }

    [Fact]
    public void Too_few_hands_work_a_ship_badly()
    {
        var game = Setup.TwoShips(Near);
        var full = Crews.Skill(game.Us());
        game.Us().Crew *= 0.5;
        Assert.Equal(full, Crews.Skill(game.Us())); // half a crew still manages
        game.Us().Crew *= 0.4;
        Assert.Equal(full / 2, Crews.Skill(game.Us()), 0.01);
    }

    [Fact]
    public void Experience_can_tip_an_even_fight_aboard()
    {
        Assert.Null(Boarded(200, 150, experience: 0).Them().Captor);
        Assert.NotNull(Boarded(200, 150, experience: 100).Them().Captor);
    }

    [Fact]
    public void Boarding_needs_an_open_shield_and_a_short_crossing()
    {
        var game = Facing(null, order: new Order(OrderKind.Hold)).Do(new SetShields("them", true), new SetTarget("us", "them"), new Board("us"));
        Assert.True(game.Happened(EventKind.Refused, "us", "their shield is in the way"));
        game.Them().shieldsDown[(int)Core.Facing.Front] = true;
        game.Do(new Board("us"), new Board("us"));
        Assert.Equal(12, game.Them().Boarders.Single().People, 0.1);
        Assert.True(game.Happened(EventKind.Refused, "us", "the next team is getting ready"));
        Assert.True(Facing(null, new(0, 0, -12000)).Do(new SetTarget("us", "them"), new Board("us")).Happened(EventKind.Refused, "us", "too far for a strike team"));
    }

    [Fact]
    public void A_team_sent_after_a_part_wrecks_it()
    {
        var game = Facing(null, order: new Order(OrderKind.Hold)).Do(new SetTarget("us", "them", "fire-control"));
        var before = game.Them().Part("fire-control").Condition;
        game.Do(new Board("us")).Run(20);
        Assert.True(game.Them().Part("fire-control").Condition < before - 150);
    }

    [Fact]
    public void A_ship_that_has_surrendered_can_be_taken_without_a_fight()
    {
        var game = Hopeless(new Captain("Usual")).Run(15).Do(new SetTarget("us", "them"), new Board("us")).Run(1);
        Assert.Equal("us", game.Them().Captor);
        Assert.Equal(12, game.Them().Crew, 0.1);
    }

    // ---- Experience ----

    [Fact]
    public void Drills_take_an_experienced_crew_and_time_to_do_again()
    {
        var game = Setup.TwoShips(Near, us: Setup.Meridian with { Crew = new(180, 36, 40) }).Do(new DoDrill("us", Drill.Overload), new DoDrill("us", Drill.HardTurn), new DoDrill("us", Drill.HardTurn));
        Assert.True(game.Happened(EventKind.Refused, "us", "that takes a veteran crew"));
        Assert.True(game.Happened(EventKind.DrillDone, "us", "HardTurn"));
        Assert.True(game.Happened(EventKind.Refused, "us", "the crew needs a moment before doing that again"));
    }

    [Fact]
    public void A_hard_turn_comes_about_much_faster()
    {
        double Turned(bool hard)
        {
            var game = Setup.TwoShips(Near).Do(new SetCourse("us", new(0, 0, 1), 0.3));
            if (hard) game.Do(new DoDrill("us", Drill.HardTurn));
            return game.Run(5).Us().Bow.Dot(Vec3.Ahead);
        }
        Assert.True(Turned(hard: true) < Turned(hard: false) - 0.3);
    }

    [Fact]
    public void Reinforcing_moves_shield_strength_to_the_side_that_faces_the_target()
    {
        var game = Setup.TwoShips(Near).Do(new SetShields("us", true), new SetTarget("us", "them"));
        game.Us().shields[(int)Core.Facing.Front] = 100;
        var all = game.Us().Shields.Sum();
        game.Do(new DoDrill("us", Drill.ReinforceShield));
        Assert.True(game.Us().Shields[(int)Core.Facing.Front] > 1000);
        Assert.Equal(all, game.Us().Shields.Sum(), 0.01);
    }

    [Fact]
    public void A_crew_learns_by_coming_through_and_works_faster_for_it()
    {
        var game = Setup.TwoShips(Near);
        game.Us().Part("bridge").Condition = game.Us().Part("bridge").Strength * 0.45;
        game.Run(20);
        Assert.Equal(Setup.Meridian.Crew!.Experience + 0.2, game.Us().Experience);
        Assert.True(Crews.Skill(game.Us()) > 1);
        Assert.Equal(["green", "trained", "seasoned", "veteran"], new[] { 0.0, 25, 50, 75 }.Select(Crews.Rank));
    }
}
