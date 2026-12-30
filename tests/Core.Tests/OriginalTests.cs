// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Original;
using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>The original game's rules, on ships made up here.</summary>
public sealed class OriginalTests : IDisposable
{
    private readonly TestMod mod = new();
    public void Dispose() => mod.Dispose();

    private static readonly TorpedoType Plain = new("Plain", 6, 500, 3000, 20, 5), Heavy = new("Heavy", 3, 900, 2000, 10, 5);

    private static WeaponSpec Beam(string id) => new(id, id, WeaponType.Beam, Vec3.Zero, 1000, Vec3.Ahead, Vec3.Up, new(30, 30, 30, 30),
        20000, 400, 2, Duration: 1, FullRange: 0.001, Faintest: 0);

    private static WeaponSpec Tube(string id) => new(id, id, WeaponType.Torpedo, Vec3.Zero, 1000, Vec3.Ahead, Vec3.Up, new(45, 45, 45, 45),
        90000, 500, 10, Speed: 3000, Ready: 2, Cooldown: 0.25);

    private static ShipSpec Skiff(IReadOnlyList<WeaponSpec>? weapons = null, IReadOnlyList<WeaponType>? inTurn = null) => new(
        "Skiff", "", "", 175, 1, 1e6, 10000, new(100, 1000, new(40, 30, 10, 20)), new(1000, 300, 30, 30),
        new(new(1000, 1000, 1000, 1000, 1000, 1000), new(0, 0, 0, 0, 0, 0), "#7fb8ff"), new(200000, 200000, 8), new(3, 10),
        [new("plant", "Plant", SubsystemKind.Power, Vec3.Zero, 1000, 0.5, true), new("eyes", "Eyes", SubsystemKind.Sensors, Vec3.Zero, 1000), new("emitter", "Emitter", SubsystemKind.Shields, Vec3.Zero, 1000, Complexity: 2),
            new("jet", "Jet", SubsystemKind.Engines, Vec3.Zero, 1000)],
        weapons ?? [], Original: new(500, 110, 15, 5, inTurn ?? [], [Plain, Heavy]));

    private static Session Against(ShipSpec us, double away = 10000) => Setup.TwoShips(new(0, 0, -away), us: us, theirs: Skiff().Unrepaired()).Do(new SetTarget("us", "them"));

    [Fact]
    public void Power_comes_from_the_plant_then_the_main_battery_then_the_reserve()
    {
        var game = Against(Skiff()).Do(new SetShields("us", true)).Run(1);
        Assert.Equal((1000, 500, 1), (game.Us().Battery, game.Us().Reserve, game.Us().Supply)); // 100 asked, 100 made
        foreach (var system in Enum.GetValues<PowerSystem>()) game.Do(new SetPower("us", system, 1.25));
        game.Run(10); // 125 asked: 10 a second through the main conduit, 15 through the reserve's
        Assert.Equal(900, game.Us().Battery, 1.5);
        Assert.Equal(350, game.Us().Reserve, 1.5);
        Assert.Equal(1, game.Us().Supply);
        game.Run(30); // the reserve has run dry
        Assert.Equal((0, 110 / 125.0), (game.Us().Reserve, game.Us().Supply));
        foreach (var system in Enum.GetValues<PowerSystem>()) game.Do(new SetPower("us", system, 0.5));
        var before = game.Us().Battery;
        Assert.Equal(before + 250, game.Run(5).Us().Battery, 5.0); // what is spare fills the main battery first
    }

    [Fact]
    public void A_damaged_plant_makes_less()
    {
        var game = Against(Skiff()).Do(new SetShields("us", true)).Run(1);
        game.Us().Part("plant").Condition = 600; // still works
        Assert.True(game.Run(2).Us().Battery < 1000);
    }

    [Theory]
    [InlineData(5000, 300)]
    [InlineData(15000, 100)]
    public void A_beam_fades_evenly_to_nothing_at_its_range(double away, double expected)
    {
        var game = Against(Skiff([Beam("gun")]), away).Do(new OpenFire("us", WeaponType.Beam)).Run(1.5);
        Assert.Equal(expected, 10000 - game.Them().Hull, 1.0); // one second of it
    }

    [Fact]
    public void More_power_loads_weapons_faster_but_does_not_make_them_stronger()
    {
        double Dealt(double level, double seconds)
        {
            var game = Against(Skiff([Beam("gun")])).Do(new SetPower("us", PowerSystem.Weapons, level), new OpenFire("us", WeaponType.Beam)).Run(seconds);
            return 10000 - game.Them().Hull;
        }
        Assert.Equal(Dealt(1, 1.2), Dealt(0.5, 1.2), 0.001);
        Assert.True(Dealt(1, 30) > Dealt(0.5, 30) * 1.3);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void Beams_fire_together_or_one_at_a_time(bool inTurn, int expected)
    {
        var game = Against(Skiff([Beam("one"), Beam("two")], inTurn ? [WeaponType.Beam] : null)).Do(new OpenFire("us", WeaponType.Beam));
        var most = 0;
        for (var i = 0; i < 100; i++) most = Math.Max(most, game.Do(new Tick()).Us().Weapons.Count(w => w.FiringAt is not null));
        Assert.Equal(expected, most);
        Assert.Equal(2, game.World.Events.Where(e => e.Kind == EventKind.WeaponFired).Select(e => e.Detail).Distinct().Count());
    }

    [Fact]
    public void A_pulse_gun_fires_a_burst_and_then_fills_again()
    {
        var gun = Beam("gun") with { Type = WeaponType.Pulse, Speed = 9000, Recharge = 40, FiresAt = 0.25, ShotCost = 0.25, Cooldown = 0.5 };
        var game = Against(Skiff([gun])).Do(new OpenFire("us", WeaponType.Pulse)).Run(3);
        var shots = game.World.Events.Where(e => e.Kind == EventKind.WeaponFired).Select(e => e.Tick).ToList();
        Assert.Equal(4, shots.Count);
        Assert.All(shots.Skip(1).Zip(shots), pair => Assert.Equal(10, pair.First - pair.Second));
        Assert.Equal(5, game.Run(10).World.Events.Count(e => e.Kind == EventKind.WeaponFired)); // a tenth of a minute later, one more
    }

    [Fact]
    public void Tubes_share_a_store_and_empty_when_another_kind_is_chosen()
    {
        var game = Against(Skiff([Tube("left"), Tube("right")]));
        Assert.All(game.Us().Weapons, t => Assert.Equal((2, 2), (t.Ready, t.Aboard))); // six aboard
        game.Do(new Launch("us")).Run(0.05);
        Assert.Equal(500, game.World.Projectiles[0].Damage);
        game.Do(new ChooseTorpedo("us", 1));
        Assert.All(game.Us().Weapons, t => Assert.Equal((0, 3), (t.Ready, t.Aboard)));
        Assert.All(game.Run(11).Us().Weapons, t => Assert.Equal((1, 1), (t.Ready, t.Aboard)));
        game.Do(new ChooseTorpedo("us", 0));
        Assert.Equal(4, game.Us().Weapons[0].Aboard); // two of the six were fired
        Assert.Equal("there is no such torpedo aboard", game.Do(new ChooseTorpedo("us", 5)).World.Events[^1].Detail);
    }

    [Fact]
    public void A_worn_shield_lets_more_through()
    {
        var game = Against(Skiff([Beam("gun")]), 1000).Do(new SetShields("them", true), new OpenFire("us", WeaponType.Beam)).Run(1.2);
        var early = 10000 - game.Them().Hull;
        game.Run(3);
        var later = 10000 - game.Them().Hull - early;
        Assert.InRange(early, 1, 60);
        Assert.True(later > early * 2);
    }

    [Fact]
    public void Teams_share_what_is_damaged_and_what_is_destroyed_stays_so()
    {
        var game = Against(Skiff());
        game.Us().Part("jet").Condition = 400;
        Assert.Equal(700, game.Run(10).Us().Part("jet").Condition, 2.0); // all three teams on one part, 10 a second each
        game.Us().Part("jet").Condition = 1000;
        game.Us().Part("emitter").Condition = 400;
        Assert.Equal(550, game.Run(10).Us().Part("emitter").Condition, 2.0); // twice the work
        game.Us().Part("emitter").Condition = 1000;
        game.Us().Part("eyes").Condition = 0;
        game.Us().Hull = 5000;
        game.Run(10);
        Assert.Equal((0, 5300), (game.Us().Part("eyes").Condition, game.Us().Hull), (a, b) => a.Item1 == b.Item1 && Math.Abs(a.Item2 - b.Item2) < 2);
        Assert.False(game.Us().Sees("them")); // without sensors there are no targets
    }

    [Fact]
    public void Our_additions_can_be_left_out()
    {
        var game = Setup.TwoShips(new(0, 0, -2000), new Order(OrderKind.Hold)).Do(new SetTarget("us", "them"));
        foreach (var addition in Enum.GetValues<Addition>()) game.Do(new TurnOff(addition));
        Assert.Equal("boarding is switched off", Crews.WhyNotBoard(game.World, game.Us()));
        Assert.Equal("riding currents is switched off", Currents.WhyNot(game.World, game.Us(), new(0, 0, 90000)));
        game.Do(new OpenFire("us", WeaponType.Beam)).Run(20);
        Assert.Equal((Morale.Steady, Morale.Steady), (game.Us().Morale, game.Them().Morale));
    }

    [Fact]
    public void A_battle_between_such_ships_replays_exactly()
    {
        var spec = Skiff([Beam("gun"), Tube("tube")], [WeaponType.Beam]);
        var game = Setup.TwoShips(new(3000, 500, -15000), new Order(OrderKind.Attack, "us"), us: spec, theirs: spec)
            .Do(new SetOrder("us", new(OrderKind.Attack, "them")), new ChooseTorpedo("us", 1)).Run(90);
        Assert.Contains(game.World.Events, e => e.Kind == EventKind.HullHit);
        Assert.Equal(game.DescribeWorld(), Session.Load(game.SaveCommands()).DescribeWorld());
    }

    // ---- Reading ----

    [Fact]
    public void A_ship_is_read_with_its_numbers_as_written()
    {
        mod.Write("Scripts/Tactical/Projectiles/Big Dart.py", "def GetLaunchSpeed():\n\treturn(20.0)\ndef GetDamage():\n\treturn 750.0\ndef GetName():\n\treturn('BIG DART')\ndef GetGuidanceLifetime():\n\treturn 6.0\n");
        mod.Write("Scripts/Ships/Hardpoints/skiff.py", File.ReadAllText(Path.Combine(mod.Folder, "Scripts/Ships/Hardpoints/skiff.py")) + """

            Core.SetMaxCondition(700.000000)
            Core.SetMainConduitCapacity(560.000000)
            Shields.SetMaxCondition(300.000000)
            Eyes.SetMaxCondition(300.000000)
            Eyes.SetBaseSensorRange(1000.000000)
            Jet.SetMaxCondition(300.000000)
            Drive.SetMaxAccel(2.000000)
            Drive.SetMaxAngularAccel(0.100000)
            Gun.SetMaxCondition(100.000000)
            Gun.SetMaxDamage(480.000000)
            Gun.SetMaxCharge(5.000000)
            Gun.SetMinFiringCharge(3.000000)
            Gun.SetNormalDischargeRate(1.000000)
            Gun.SetRechargeRate(0.100000)
            Beam.SetMaxCondition(100.000000)
            Beam.SetMaxDamageDistance(80.000000)
            Cloak.SetMaxCondition(100.000000)
            Darts = App.TorpedoSystemProperty_Create("Darts")
            Darts.SetMaxTorpedoes(0, 40)
            Darts.SetTorpedoScript(0, "Tactical.Projectiles.Big Dart")
            Darts.SetNumAmmoTypes(1)
            Darts.SetSingleFire(1)
            Fore = App.TorpedoTubeProperty_Create("Fore Tube")
            Fore.SetMaxCondition(100.000000)
            Fore.SetReloadDelay(30.000000)
            Fore.SetMaxReady(2)
            """.Replace("            ", ""));
        var game = new GameFolders([mod.Folder]);
        var ship = TrueShip.Read(game, game.Ship("Skiff")!);
        Assert.Empty(ship.Problems);
        var spec = ship.Spec;
        Assert.Equal((1000, 500, 560), (spec.Hull, spec.Power.Output, spec.Original!.MainConduit));
        Assert.Equal((5 * 175, 2 * 175), (spec.Engines!.MaxSpeed, spec.Engines.Acceleration));
        Assert.Equal(0.5 * 180 / Math.PI, spec.Engines.TurnRate, 1e-9);
        Assert.Equal((2000, 1000), (spec.Shields.Strength.Front, spec.Shields.Strength.Rear));
        var gun = spec.Weapons.Single(w => w.Type == WeaponType.Beam);
        Assert.Equal((480, 5, 50, 0.6, 150 * 175), (gun.Damage, gun.Duration, gun.Recharge, gun.FiresAt, gun.Range));
        Assert.Equal((0.3 * 180 / Math.PI, 0.5 * 180 / Math.PI), (gun.Arc.Left, gun.Arc.Right), (a, b) => Math.Abs(a.Item1 - b.Item1) + Math.Abs(a.Item2 - b.Item2) < 1e-3);
        Assert.Equal(new TorpedoType("BIG DART", 40, 750, 3500, 0.15 * 180 / Math.PI, 6), Assert.Single(spec.Original.Torpedoes));
        Assert.Equal([WeaponType.Torpedo], spec.Original.OneAtATime);
        var tube = spec.Weapons.Single(w => w.Type == WeaponType.Torpedo);
        Assert.Equal((30, 2), (tube.Recharge, tube.Ready));
        Assert.True(ship.Model.Glb.Length > 100);

        var report = SettingsReport.Write(ship);
        Assert.Contains("- used     SetMaxDamage\n", report);
        Assert.Contains("- NOT USED SetInnerCoreColor: how a beam looks", report);
    }

    [Fact]
    public void A_shot_whose_script_is_missing_is_reported()
    {
        mod.Write("Scripts/Ships/Hardpoints/skiff.py", "Gun = App.PulseWeaponProperty_Create(\"Gun\")\nGun.SetModuleName(\"Tactical.Projectiles.Lost\")\n");
        var game = new GameFolders([mod.Folder]);
        Assert.Contains(TrueShip.Read(game, game.Ship("Skiff")!).Problems, p => p.Contains("\"Lost\""));
    }

    /// <summary>Reads every ship of a real game or mod, on a computer that has one:
    /// set BC_GAME to its folder. Elsewhere this is skipped.</summary>
    [Fact]
    public void Every_ship_of_a_real_game_folder_can_be_read()
    {
        var folder = Environment.GetEnvironmentVariable("BC_GAME");
        Assert.SkipUnless(Directory.Exists(folder), "BC_GAME does not name a folder");
        var game = new GameFolders([folder!]);
        Assert.NotEmpty(game.Ships);
        var bad = 0;
        foreach (var source in game.Ships)
        {
            try { if (ShipFile.Check(TrueShip.Read(game, source).Spec).Count > 0) bad++; }
            catch (InvalidDataException) { bad++; }
        }
        Assert.True(bad * 50 <= game.Ships.Count, $"{bad} of {game.Ships.Count} could not be read"); // one in fifty
    }
}
