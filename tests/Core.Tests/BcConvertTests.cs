// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.BcConvert;
using FirstLight.Original;
using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>Tests the converter on a tiny mod made up here. Real mods belong to
/// others and are never part of this repository.</summary>
public sealed class BcConvertTests : IDisposable
{
    private readonly TestMod mod = new();
    private string Mod => mod.Folder;
    private string Around => mod.Around;

    public void Dispose() => mod.Dispose();

    private ShipSpec Converted()
    {
        var to = new Converter(Mod, Assert.Single(ModShip.Find(Mod))).Convert(Path.Combine(Around, "out"));
        Assert.Equal("skiff", Path.GetFileName(to));
        return ShipPackage.Load([Path.Combine(Around, "out")], "skiff").Ship; // valid by the game's own rules
    }

    [Fact]
    public void The_model_is_read_and_turned_our_way()
    {
        var nif = new NifFile(TestMod.Nif());
        var piece = Assert.Single(nif.Pieces());
        Assert.Equal("Main Hull", piece.Name);
        Assert.Equal("skiff_glow.tga", piece.Texture);
        Assert.Equal(new System.Numerics.Vector3(0, 100, 10), piece.Points[0]); // the node lifted it
        Assert.Equal(1, nif.Skipped["NiPointLight"]);
        Assert.Empty(nif.Notes);
        Assert.Equal(1.005, Converted().Radius, 0.2);
    }

    [Fact]
    public void The_script_becomes_a_valid_ship()
    {
        var ship = Converted();
        var gun = Assert.Single(ship.Weapons, w => w.Type == WeaponType.Beam);
        Assert.True(Assert.Single(ship.Weapons, w => w.Type == WeaponType.Tractor).Pull > 0);
        Assert.True(ship.Crew!.Size > ship.Crew.StrikeTeam);
        Assert.True(gun.Position.X is < -0.45 and > -0.5 && gun.Position.Y == 0.2, "the middle of its strip"); // ahead is -z here
        Assert.Equal(new Vec3(-1, 0, 0), gun.Forward);
        Assert.Equal((ship.Radius * 0.2, 9000), (gun.Blast, gun.FullRange), (a, b) => Math.Abs(a.Item1 - b.Item1) < 0.001 && a.Item2 == b.Item2);
        // The script lists the arc backward: -17 to 29 degrees. Beams see 60 to each side at least.
        Assert.Equal((60, 60), (gun.Arc.Left, gun.Arc.Right));
        Assert.Equal(new Vec3(0, 0.25, 1.5), ship.Subsystems.Single(p => p.Kind == SubsystemKind.Engines).Position);
        Assert.Equal(2, ship.Shields.Strength.Front / ship.Shields.Strength.Rear);
        Assert.True(ship.Subsystems.Single(p => p.Kind == SubsystemKind.Power).Critical);
    }

    [Fact]
    public void The_report_says_what_was_and_was_not_converted()
    {
        Converted();
        var report = File.ReadAllText(Path.Combine(Around, "out/skiff/REPORT.md"));
        Assert.Contains("1 textures, 1 with glowing windows", report);
        Assert.Contains("A cloak (1)", report);
        Assert.DoesNotContain("Tractor beams", report);
        Assert.Contains("guessed from the hull", report);
        Assert.Contains("NiPointLight", report);
        Assert.Contains("main-hull", report);
    }

    [Fact]
    public void Pictures_are_unpacked()
    {
        var picture = Picture.ReadTga(TestMod.Tga());
        Assert.Equal((2, 1), (picture.Width, picture.Height));
        Assert.Equal([255, 0, 0, 255, 0, 255, 0, 0], picture.Pixels);
        Assert.Equal(0x89, picture.ToPng()[0]);
    }

    [Fact]
    public void Other_files_are_refused()
    {
        Assert.Contains("not a NIF 3.1 file", Assert.Throws<InvalidDataException>(() => new NifFile(new byte[200])).Message);
    }

    [Fact]
    public void A_beam_bank_becomes_a_strip_with_its_own_color()
    {
        var ship = Converted();
        var gun = ship.Weapons.Single(w => w.Type == WeaponType.Beam);
        Assert.Equal("#ff4000", gun.Color);
        // The bank faces port, 0.2 outward from (-0.3, 0.2, -1), and is 0.5 wide.
        Assert.All(gun.Strip!, p => Assert.Equal(1, Math.Pow((p.X + 0.3) / 0.2, 2) + Math.Pow((p.Z + 1) / 0.5, 2), 0.01));
        Assert.All(gun.Strip!, p => Assert.True(p.X < -0.3 && Math.Abs(p.Y - 0.2) < 0.001));
        Assert.Equal(1.0, ship.Size!.Value.X, 0.01);
    }
}
