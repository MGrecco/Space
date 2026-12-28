// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using FirstLight.BcConvert;
using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>Tests the converter on a tiny mod made up here. Real mods belong to
/// others and are never part of this repository.</summary>
public sealed class BcConvertTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("first-light-").FullName;
    private string Mod => Path.Combine(folder, "mod");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    public BcConvertTests()
    {
        Write("Data/Models/Skiff/Skiff.NIF", Nif());
        Write("Data/Models/Skiff/High/Skiff_glow.tga", Tga());
        Write("Scripts/Ships/Skiff.py", """kShipStats = { "FilenameHigh": "data/Models/Skiff/skiff.nif", "Name": "Skiff", "HardpointFile": "Skiff" }""");
        Write("Scripts/Ships/Hardpoints/skiff.py", """
            Hull = App.HullProperty_Create("Hull")
            Hull.SetMaxCondition(1000.000000)
            Hull.SetCritical(1)
            Core = App.PowerProperty_Create("Core")
            Core.SetPowerOutput(500.000000)
            Shields = App.ShieldProperty_Create("Shields")
            Shields.SetMaxShields(Shields.FRONT_SHIELDS, 2000.000000)
            Shields.SetMaxShields(Shields.REAR_SHIELDS, 1000.000000)
            Eyes = App.SensorProperty_Create("Eyes")
            Drive = App.ImpulseEngineProperty_Create("Drive")
            Drive.SetMaxSpeed(5.000000)
            Drive.SetMaxAngularVelocity(0.500000)
            Jet = App.EngineProperty_Create("Jet")
            Jet.SetEngineType(Jet.EP_IMPULSE)
            Jet.SetPosition(0.000000, -1.500000, 0.250000)
            Gun = App.PhaserProperty_Create("Port Phaser 1")
            Gun.SetPosition(-0.300000, 1.000000, 0.200000)
            GunForward = App.TGPoint3()
            GunForward.SetXYZ(-1.000000, 0.000000, 0.000000)
            GunUp = App.TGPoint3()
            GunUp.SetXYZ(0.000000, 0.000000, 1.000000)
            Gun.SetOrientation(GunForward, GunUp)
            Gun.SetDamageRadiusFactor(0.200000)
            Gun.SetMaxDamageDistance(150.000000)
            Gun.SetArcWidthAngles(0.500000, -0.300000)
            Gun.SetArcHeightAngles(0.000000, 1.000000)
            Gun.SetWidth(0.500000)
            Gun.SetLength(0.200000)
            kColor = App.TGColorA()
            kColor.SetRGBA(1.000000, 0.250000, 0.000000, 1.000000)
            Gun.SetOuterShellColor(kColor)
            kColor.SetRGBA(1.000000, 1.000000, 1.000000, 1.000000)
            Gun.SetInnerCoreColor(kColor)
            Beam = App.TractorBeamProperty_Create("Tractor")
            Beam.SetMaxDamage(80.000000)
            Cloak = App.CloakingSubsystemProperty_Create("Cloak")
            """);
    }

    private void Write(string path, string text) => Write(path, Encoding.Latin1.GetBytes(text));
    private void Write(string path, byte[] bytes)
    {
        var file = Path.Combine(Mod, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, bytes);
    }

    /// <summary>One triangle, a hundred units across, under a node that lifts it by 10.</summary>
    private static byte[] Nif()
    {
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        void Text(string t) { w.Write(t.Length); w.Write(Encoding.Latin1.GetBytes(t)); }
        void Floats(params float[] values) { foreach (var v in values) w.Write(v); }
        void Placed(uint id, string name, float up, params uint[] properties)
        {
            w.Write(id); Text(name); w.Write(0L); w.Write((ushort)0);
            Floats(0, 0, up, 1, 0, 0, 0, 1, 0, 0, 0, 1, 1, 0, 0, 0);
            w.Write(properties.Length);
            foreach (var p in properties) w.Write(p);
            w.Write(0);
        }
        w.Write(Encoding.Latin1.GetBytes("NetImmerse File Format, Version 3.1\nMade up for a test\nNo rights\nreserved\n"));
        Text("Top Level Object");
        Text("NiNode"); Placed(1, "Root", 10); w.Write(2); w.Write(2u); w.Write(9u); w.Write(0);
        Text("NiTriShape"); Placed(2, "Main Hull", 0, 4); w.Write(3u);
        Text("NiTriShapeData"); w.Write(3u); w.Write((ushort)3);
        w.Write(0xABCDu); Floats(0, 100, 0, 50, -100, 0, -50, -100, 0);
        w.Write(0u); Floats(0, 0, 0, 100); w.Write(0u);
        w.Write((ushort)1); w.Write(1u); Floats(0.5f, 0, 1, 1, 0, 1);
        w.Write((ushort)1); w.Write(3u); foreach (var c in new ushort[] { 0, 1, 2 }) w.Write(c);
        w.Write((ushort)2); w.Write((ushort)1); w.Write((ushort)7); w.Write((ushort)0);
        Text("NiTextureProperty"); w.Write(4u); Text(""); w.Write(0L); w.Write((ushort)0); w.Write(5u);
        Text("NiImage"); w.Write(5u); w.Write((byte)1); Text("skiff_glow.tga"); w.Write(7); w.Write(128f);
        Text("NiPointLight"); w.Write(9u); Text("a lamp"); Floats(1, 2, 3); // skipped
        Text("End Of File");
        return file.ToArray();
    }

    /// <summary>Two pixels by one: red and glowing, then green and dark. Run-length coded.</summary>
    private static byte[] Tga() => [0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 1, 0, 32, 8, 0x80, 0, 0, 255, 255, 0x00, 0, 255, 0, 0];

    private ShipSpec Converted()
    {
        var to = new Converter(Mod, Assert.Single(ModShip.Find(Mod))).Convert(Path.Combine(folder, "out"));
        Assert.Equal("skiff", Path.GetFileName(to));
        return ShipPackage.Load([Path.Combine(folder, "out")], "skiff").Ship; // valid by the game's own rules
    }

    [Fact]
    public void The_model_is_read_and_turned_our_way()
    {
        var nif = new NifFile(Nif());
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
        var report = File.ReadAllText(Path.Combine(folder, "out/skiff/REPORT.md"));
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
        var picture = Picture.ReadTga(Tga());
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
