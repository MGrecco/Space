// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;

namespace FirstLight.Core.Tests;

/// <summary>A tiny mod with one ship, made up here. Real mods belong to others and are
/// never part of this repository.</summary>
public sealed class TestMod : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("first-light-").FullName;
    public string Around => folder;
    public string Folder => Path.Combine(folder, "mod");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    public TestMod()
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
            Gun = App.PhaserProperty_Create("Port Beam 1")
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

    public void Write(string path, string text) => Write(path, Encoding.Latin1.GetBytes(text));
    private void Write(string path, byte[] bytes)
    {
        var file = Path.Combine(Folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, bytes);
    }

    /// <summary>One triangle, a hundred units across, under a node that lifts it by 10.</summary>
    public static byte[] Nif()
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
    public static byte[] Tga() => [0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 1, 0, 32, 8, 0x80, 0, 0, 255, 255, 0x00, 0, 255, 0, 0];
}
