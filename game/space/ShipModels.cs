// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Ring = FirstLight.Game.MeshBuilder.Ring;

namespace FirstLight.Game;

/// <summary>
/// The wreck and the shots, built in code, and the source of the game's own two
/// ships. The game loads those from their packages like any others; to write them
/// again after a change here, run:
///
///   godot --headless --path game -- --write-ships=/path/to/content/packages
///
/// Each ship is a set of meshes: "hull", and one for every section that can break
/// off, named after its id in ship.json. The bow points toward -Z.
/// </summary>
public static class ShipModels
{
    public static ShaderMaterial HullMaterial(float windows = 0.10f, string light = "#ffdb99", float plate = 0.34f)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://space/hull.gdshader") };
        material.SetShaderParameter("windows", windows);
        material.SetShaderParameter("window_light", new Color(light));
        material.SetShaderParameter("plate", plate);
        return material;
    }

    /// <summary>Writes the two ships as GLB files into their packages.</summary>
    public static void WriteShips(string packages)
    {
        foreach (var (id, build) in new (string, Func<Material, IEnumerable<MeshInstance3D>>)[] { ("meridian", Meridian), ("gilded-oath", GildedOath) })
        {
            // The name tells the loader that vertex colors are the paint.
            var plating = new StandardMaterial3D { ResourceName = "plating", VertexColorUseAsAlbedo = true, Metallic = 0.5f, Roughness = 0.45f };
            var ship = new Node3D { Name = id };
            foreach (var part in build(plating))
            {
                part.Mesh.SurfaceSetMaterial(0, plating);
                part.MaterialOverride = null;
                ship.AddChild(part);
            }
            var document = new GltfDocument();
            var state = new GltfState();
            var file = $"{packages}/{id}/{id}.glb";
            var result = document.AppendFromScene(ship, state);
            if (result == Error.Ok) result = document.WriteToFilesystem(state, file);
            GD.Print($"{file}: {result}");
            ship.Free();
        }
    }

    /// <summary>The Meridian: a slender survey ship. A long smooth hull, three swept
    /// vanes that ride the currents, and an open lantern of sensors at the bow.</summary>
    private static IEnumerable<MeshInstance3D> Meridian(Material material)
    {
        const string pale = "#b9c4d0", steel = "#7d8b9c", dark = "#39434f", light = "#5fe0d2";
        var hull = new MeshBuilder().Paint(pale)
            .Hull(40, false, new(-1.95f, 0.20f, 0.19f), new(-1.6f, 0.27f, 0.25f, 0.01f), new(-1.0f, 0.37f, 0.33f, 0.02f, 2.3f), new(-0.3f, 0.45f, 0.38f, 0.02f, 2.5f),
                new(0.5f, 0.48f, 0.40f, 0.01f, 2.6f), new(1.2f, 0.45f, 0.38f, 0, 2.5f), new(1.9f, 0.37f, 0.33f, 0, 2.3f), new(2.35f, 0.31f, 0.29f))
            // A raised spine with the bridge at its front.
            .Hull(20, false, new(-1.5f, 0.05f, 0.03f, 0.27f), new(-1.25f, 0.13f, 0.12f, 0.32f, 2.5f), new(-0.7f, 0.16f, 0.15f, 0.36f, 3), new(0.4f, 0.13f, 0.12f, 0.40f, 3), new(1.3f, 0.05f, 0.05f, 0.38f))
            .Paint(steel);
        // Bands around the hull, and long fairings along its sides.
        foreach (var z in new[] { -0.75f, 0.25f, 1.35f })
        {
            var (w, h) = z < 0 ? (0.415f, 0.365f) : z < 1 ? (0.488f, 0.41f) : (0.45f, 0.385f);
            hull.Hull(40, false, new(z - 0.06f, w - 0.02f, h - 0.02f, 0.015f, 2.5f), new(z - 0.04f, w + 0.02f, h + 0.02f, 0.015f, 2.5f), new(z + 0.04f, w + 0.02f, h + 0.02f, 0.015f, 2.5f), new(z + 0.06f, w - 0.02f, h - 0.02f, 0.015f, 2.5f));
        }
        foreach (var side in new[] { -1f, 1f })
        {
            hull.Paint(steel).Slab([new(-1.5f, -0.05f), new(1.2f, -0.09f), new(1.7f, 0), new(1.2f, 0.09f), new(-1.5f, 0.05f)], 0.10f, 0.03f,
                new(new Basis(Vector3.Up, Mathf.Pi / 2), new(side * 0.47f, -0.05f, 0.2f)));
            hull.Paint(light, 1.6f, 0).Box(new(side * 0.525f, -0.05f, 0.0f), new(0.012f, 0.022f, 1.7f));
            // Beam mounts above and below, matching ship.json.
            hull.Paint(dark).Rod(new(0, side * 0.36f, -1.0f), new(0, side * 0.47f, -1.0f), 0.13f, 0.10f, 20).Paint(light, 1.2f, 0).Ball(new(0, side * 0.48f, -1.0f), 0.055f);
        }
        // Main drive: a dark ring around a bright throat.
        hull.Paint(dark).Hull(32, false, new(2.3f, 0.30f, 0.28f), new(2.42f, 0.34f, 0.33f), new(2.72f, 0.36f, 0.35f), new(2.82f, 0.31f, 0.30f));
        for (var i = 0; i < 12; i++) hull.Paint(steel).Box(new Vector3(0, 0.355f, 2.57f).Rotated(Vector3.Back, Mathf.Tau * i / 12), new(0.05f, 0.05f, 0.34f), new Basis(Vector3.Back, Mathf.Tau * i / 12));
        hull.Paint("#9fe8ff", 5, 0).Rod(new(0, 0, 2.80f), new(0, 0, 2.835f), 0.25f, 0.22f, 28);
        Greebles(hull.Paint(steel), 11, 46, _ => (0.445f, 0.375f), -0.45f, 1.3f);
        yield return hull.Finish("hull", material);

        // The bow: a collar, curved ribs around the lantern, and the torpedo tube.
        var bow = new MeshBuilder().Paint(steel)
            .Hull(32, false, new(-2.20f, 0.13f, 0.13f), new(-2.12f, 0.19f, 0.19f), new(-1.98f, 0.225f, 0.215f), new(-1.90f, 0.20f, 0.19f))
            .Paint(dark).Rod(new(0, 0, -2.2f), new(0, 0, -2.75f), 0.07f, 0.05f);
        for (var i = 0; i < 6; i++)
        {
            var turn = new Basis(Vector3.Back, Mathf.Tau * i / 6);
            Vector3[] rib = [new(0, 0.16f, -2.12f), new(0, 0.30f, -2.42f), new(0, 0.36f, -2.80f), new(0, 0.31f, -3.18f), new(0, 0.16f, -3.48f), new(0, 0.03f, -3.62f)];
            for (var k = 0; k < rib.Length - 1; k++) bow.Paint(pale).Rod(turn * rib[k], turn * rib[k + 1], 0.030f - k * 0.003f, 0.027f - k * 0.003f, 8);
        }
        bow.Paint(light, 3.2f, 0).Ball(new(0, 0, -2.86f), 0.17f, 24).Paint(dark).Rod(new(0, 0, -3.55f), new(0, 0, -3.75f), 0.045f, 0.01f)
            .Paint(steel).Hull(16, false, new(-2.72f, 0.05f, 0.05f, -0.24f), new(-2.66f, 0.075f, 0.07f, -0.24f), new(-2.0f, 0.085f, 0.08f, -0.18f), new(-1.8f, 0.04f, 0.04f, -0.15f))
            .Paint("#a98be8", 2.0f, 0).Ball(new(0, -0.24f, -2.72f), 0.036f, 12);
        yield return bow.Finish("section-bow", material);

        // Three vanes, evenly around the hull, each lit along its leading edge.
        foreach (var (name, degrees) in new[] { ("dorsal", 0f), ("port", 120f), ("starboard", -120f) })
        {
            // The outline is drawn with x astern and y outward.
            var place = new Transform3D(new Basis(Vector3.Back, Mathf.DegToRad(degrees)) * new Basis(Vector3.Up, -Mathf.Pi / 2), Vector3.Zero);
            var vane = new MeshBuilder()
                .Paint(steel).Slab([new(-0.05f, 0.30f), new(1.55f, 0.30f), new(1.45f, 0.62f), new(0.25f, 0.66f)], 0.17f, 0.05f, place)
                .Paint(pale).Slab([new(0.16f, 0.58f), new(1.36f, 0.58f), new(1.62f, 1.75f), new(1.86f, 2.38f), new(1.58f, 2.46f), new(1.02f, 1.72f)], 0.075f, 0.03f, place)
                .Paint(dark).Slab([new(0.62f, 0.80f), new(1.22f, 0.80f), new(1.44f, 1.66f), new(1.16f, 1.66f)], 0.092f, 0.01f, place)
                .Paint(light, 2.4f, 0);
            Vector3[] edge = [place * new Vector3(0.13f, 0.60f, 0), place * new Vector3(0.99f, 1.74f, 0), place * new Vector3(1.56f, 2.47f, 0)];
            vane.Rod(edge[0], edge[1], 0.022f, 0.022f, 8).Rod(edge[1], edge[2], 0.022f, 0.016f, 8);
            for (var k = 0; k < 3; k++) vane.Rod(place * new Vector3(0.80f + k * 0.17f, 0.86f, 0.05f), place * new Vector3(1.20f + k * 0.10f, 1.60f, 0.05f), 0.008f, 0.008f, 6);
            vane.Paint(dark).Ball(place * new Vector3(1.73f, 2.43f, 0), 0.055f, 16).Paint(light, 2.6f, 0).Ball(place * new Vector3(1.75f, 2.47f, 0), 0.034f, 12);
            yield return vane.Finish($"section-vane-{name}", material);
        }

        // The keel pod with the second drive.
        yield return new MeshBuilder().Paint(steel)
            .Slab([new(0.7f, -0.30f), new(1.9f, -0.30f), new(1.75f, -0.56f), new(1.0f, -0.56f)], 0.12f, 0.03f, new(new Basis(Vector3.Up, -Mathf.Pi / 2), Vector3.Zero))
            .Paint(pale).Hull(28, false, new(0.25f, 0.03f, 0.03f, -0.66f), new(0.45f, 0.13f, 0.11f, -0.66f), new(0.9f, 0.19f, 0.15f, -0.66f, 2.4f), new(1.7f, 0.19f, 0.15f, -0.65f, 2.4f), new(2.1f, 0.15f, 0.13f, -0.64f))
            .Paint(dark).Hull(24, false, new(2.08f, 0.145f, 0.125f, -0.64f), new(2.14f, 0.175f, 0.155f, -0.64f), new(2.32f, 0.17f, 0.15f, -0.64f), new(2.36f, 0.14f, 0.13f, -0.64f))
            .Paint(dark).Rod(new(0, -0.78f, 1.9f), new(0, -0.82f, 1.9f), 0.06f, 0.045f, 14).Paint(light, 2.2f, 0).Ball(new(0, -0.825f, 1.9f), 0.03f, 12)
            .Paint("#9fe8ff", 5, 0).Rod(new(0, -0.64f, 2.35f), new(0, -0.64f, 2.375f), 0.11f, 0.095f, 20)
            .Finish("section-keel", material);
    }

    /// <summary>The Gilded Oath: a ship of state built like a cathedral in armor.
    /// Overlapping gold plates on a dark keep, a blade of a prow, and a tower.</summary>
    private static IEnumerable<MeshInstance3D> GildedOath(Material material)
    {
        const string gold = "#a87f42", brass = "#75583a", iron = "#37322f", ember = "#ff9a3c";
        var hull = new MeshBuilder().Paint(iron)
            .Hull(8, true, new(-2.6f, 0.34f, 0.55f), new(-1.8f, 0.50f, 0.78f), new(0.2f, 0.60f, 0.92f), new(2.2f, 0.62f, 0.95f), new(3.0f, 0.55f, 0.85f));
        foreach (var side in new[] { -1f, 1f })
        {
            // Plates overlap from bow to stern, each larger than the last.
            for (var i = 0; i < 4; i++)
            {
                var (z, tall) = (0.15f + i * 0.78f, 0.98f + i * 0.09f);
                Plate(hull, side, z, tall, 0.62f + i * 0.035f, i % 2 == 0 ? gold : brass);
                hull.Paint(ember, 1.5f, 0).Box(new(side * (0.70f + i * 0.035f), 0.0f, z + 0.38f), new(0.02f, tall * 1.1f, 0.018f));
            }
            // Ribs along the keep, above and below.
            for (var i = 0; i < 6; i++)
                foreach (var up in new[] { -1f, 1f })
                    hull.Paint(brass).Box(new(side * 0.24f, up * 0.90f, -0.9f + i * 0.72f), new(0.09f, 0.16f, 0.30f), new Basis(Vector3.Right, up * 0.15f));
        }
        // Beam emitters on both sides and over the stern, where ship.json has them.
        foreach (var at in new Vector3[] { new(-0.80f, 0.55f, 0.9f), new(0.80f, 0.55f, 0.9f) })
            hull.Paint(iron).Ball(at, 0.09f, 16).Paint(ember, 2.6f, 0).Ball(at + new Vector3(Mathf.Sign(at.X) * 0.065f, 0, 0), 0.042f, 12);
        hull.Paint(iron).Ball(new(0, 0.94f, 3.15f), 0.10f, 16).Paint(ember, 2.6f, 0).Ball(new(0, 0.98f, 3.21f), 0.045f, 12);
        // Keel blade, stern block and drives.
        hull.Paint(gold).Slab([new(-1.6f, -0.85f), new(2.7f, -0.85f), new(2.35f, -1.32f), new(0.2f, -1.42f), new(-0.9f, -1.15f)], 0.15f, 0.05f, new(new Basis(Vector3.Up, -Mathf.Pi / 2), Vector3.Zero))
            .Paint(iron).Box(new(0, 0, 3.15f), new(1.25f, 1.75f, 0.42f), bevel: 0.08f)
            .Paint(brass).Box(new(0, 0, 3.37f), new(1.05f, 1.5f, 0.10f), bevel: 0.03f);
        foreach (var side in new[] { -1f, 1f })
        {
            hull.Paint(iron).Hull(8, true, new(3.35f, 0.01f, 0.01f), new(3.36f, 0.01f, 0.01f));
            for (var i = 0; i < 3; i++)
                hull.Paint(iron).Box(new(side * 0.29f, 0.48f - i * 0.48f, 3.44f), new(0.42f, 0.40f, 0.12f)).Paint(ember, 5, 0).Box(new(side * 0.29f, 0.48f - i * 0.48f, 3.505f), new(0.33f, 0.30f, 0.02f));
        }
        Greebles(hull.Paint(brass), 5, 60, _ => (0.55f, 0.88f), 0.1f, 2.7f);
        yield return hull.Finish("hull", material);

        // The prow: a tall blade with the great beam in its edge.
        yield return new MeshBuilder().Paint(gold)
            .Slab([new(-4.75f, 0.0f), new(-4.1f, 0.42f), new(-2.7f, 1.02f), new(-2.2f, 1.0f), new(-2.2f, -0.95f), new(-2.7f, -1.02f), new(-4.1f, -0.42f)], 0.26f, 0.10f, new(new Basis(Vector3.Up, -Mathf.Pi / 2), Vector3.Zero))
            .Paint(iron).Hull(8, true, new(-4.0f, 0.10f, 0.12f), new(-3.4f, 0.24f, 0.30f), new(-2.5f, 0.36f, 0.56f), new(-2.3f, 0.30f, 0.45f))
            .Paint(brass).Slab([new(-3.9f, 0.10f), new(-2.6f, 0.62f), new(-2.6f, 0.36f), new(-3.7f, 0.0f)], 0.36f, 0.05f, new(new Basis(Vector3.Up, -Mathf.Pi / 2), Vector3.Zero))
            .Slab([new(-3.9f, -0.10f), new(-3.7f, 0.0f), new(-2.6f, -0.36f), new(-2.6f, -0.62f)], 0.36f, 0.05f, new(new Basis(Vector3.Up, -Mathf.Pi / 2), Vector3.Zero))
            .Paint(ember, 2.6f, 0).Rod(new(0, 0, -4.80f), new(0, 0, -4.35f), 0.03f, 0.05f, 10)
            .Finish("section-prow", material);

        // A bastion on each side, with its battery.
        foreach (var (name, side) in new[] { ("port", -1f), ("starboard", 1f) })
        {
            var bastion = new MeshBuilder();
            Plate(bastion, side, -1.55f, 0.86f, 0.52f, gold);
            Plate(bastion, side, -0.72f, 0.93f, 0.57f, brass);
            bastion.Paint(iron).Box(new(side * 0.72f, 0, -1.7f), new(0.34f, 0.62f, 1.1f), bevel: 0.07f)
                .Paint(ember, 1.4f, 0).Box(new(side * 0.90f, 0, -1.55f), new(0.012f, 0.34f, 0.5f));
            foreach (var y in new[] { -0.18f, 0f, 0.18f })
                bastion.Paint(iron).Rod(new(side * 0.76f, y, -2.15f), new(side * 0.80f, y, -2.75f), 0.055f, 0.042f).Paint(brass).Rod(new(side * 0.795f, y, -2.66f), new(side * 0.80f, y, -2.78f), 0.062f, 0.062f)
                    .Paint(ember, 2.2f, 0).Rod(new(side * 0.80f, y, -2.775f), new(side * 0.80f, y, -2.79f), 0.032f, 0.03f);
            yield return bastion.Finish($"section-{name}", material);
        }

        // The tower: stepped tiers, buttresses, and the sensor mast.
        var tower = new MeshBuilder();
        for (var i = 0; i < 4; i++)
        {
            var (w, z) = (0.46f - i * 0.09f, 1.05f + i * 0.09f);
            tower.Paint(i % 2 == 0 ? gold : iron).Box(new(0, 0.98f + i * 0.27f, z), new(w * 2, 0.29f, 1.7f - i * 0.36f), bevel: 0.05f);
            if (i > 0) tower.Paint(ember, 1.5f, 0).Box(new(0, 0.90f + i * 0.27f, z - (0.86f - i * 0.18f)), new(w * 1.5f, 0.035f, 0.02f));
        }
        foreach (var side in new[] { -1f, 1f })
            tower.Paint(brass).Slab([new(0.5f, 0.90f), new(1.9f, 0.90f), new(1.6f, 1.55f), new(1.1f, 1.72f)], 0.05f, 0.015f, new(new Basis(Vector3.Up, -Mathf.Pi / 2) * new Basis(Vector3.Right, side * 0.12f), new(side * 0.45f, 0, 0)));
        tower.Paint(iron).Ball(new(0, 1.90f, 0.62f), 0.085f, 16).Paint(ember, 2.6f, 0).Ball(new(0, 1.94f, 0.56f), 0.042f, 12);
        tower.Paint(iron).Rod(new(0, 1.85f, 1.35f), new(0, 2.65f, 1.42f), 0.05f, 0.015f, 8);
        foreach (var (y, w) in new[] { (2.1f, 0.30f), (2.3f, 0.22f), (2.48f, 0.13f) }) tower.Paint(brass).Box(new(0, y, 1.385f), new(w * 2, 0.022f, 0.05f));
        tower.Paint(ember, 3, 0).Ball(new(0, 2.67f, 1.42f), 0.035f, 10);
        yield return tower.Finish("section-tower", material);
    }

    /// <summary>One of the Oath's side plates: tall, pointed, leaning outward.</summary>
    private static void Plate(MeshBuilder to, float side, float z, float tall, float x, string color)
    {
        Vector2[] outline = [new(-0.46f, -tall * 0.55f), new(-0.20f, -tall), new(0.40f, -tall * 1.08f), new(0.50f, -tall * 0.6f), new(0.50f, tall * 0.6f), new(0.40f, tall * 1.08f), new(-0.20f, tall), new(-0.46f, tall * 0.55f)];
        var turn = new Basis(Vector3.Up, -Mathf.Pi / 2) * new Basis(Vector3.Up, side * 0.13f);
        to.Paint(color).Slab(outline, 0.13f, 0.045f, new(turn, new(side * x, 0, z)));
    }

    /// <summary>Hatches, housings and pipes scattered over a hull, always the same.</summary>
    private static void Greebles(MeshBuilder to, int seed, int count, Func<float, (float Wide, float High)> size, float bow, float stern)
    {
        var random = new Random(seed);
        for (var i = 0; i < count; i++)
        {
            var z = Mathf.Lerp(bow, stern, random.NextSingle());
            var (wide, high) = size(z);
            var angle = random.NextSingle() * Mathf.Tau;
            var way = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
            var at = new Vector3(way.X * wide, way.Y * high, z) * new Vector3(0.96f, 0.96f, 1);
            to.Box(at, new(0.05f + random.NextSingle() * 0.09f, 0.04f + random.NextSingle() * 0.03f, 0.06f + random.NextSingle() * 0.22f), new Basis(Vector3.Back, angle - Mathf.Pi / 2), 0.012f);
        }
    }

    /// <summary>A torpedo: a slim polished dart with three fins and a bright tail.</summary>
    public static Node3D Dart(Color color)
    {
        var chrome = new StandardMaterial3D { AlbedoColor = new Color("#e8edf6"), Metallic = 0.55f, Roughness = 0.16f, EmissionEnabled = true, Emission = new Color("#8f9dc4"), EmissionEnergyMultiplier = 0.35f, RimEnabled = true, Rim = 1, RimTint = 0.2f };
        var dart = new Node3D();
        dart.AddChild(Turned(new CylinderMesh { TopRadius = 0, BottomRadius = 0.026f, Height = 0.20f, RadialSegments = 16 }, chrome, -0.17f));
        dart.AddChild(Turned(new CylinderMesh { TopRadius = 0.026f, BottomRadius = 0.017f, Height = 0.20f, RadialSegments = 16 }, chrome, 0.03f));
        for (var i = 0; i < 3; i++)
        {
            var fin = new MeshInstance3D { Mesh = new PrismMesh { Size = new(0.09f, 0.10f, 0.006f), LeftToRight = 1 }, MaterialOverride = chrome };
            fin.Transform = new Transform3D(new Basis(Vector3.Back, Mathf.Tau * i / 3) * new Basis(Vector3.Up, Mathf.Pi / 2), new Vector3(0, 0.055f, 0.09f).Rotated(Vector3.Back, Mathf.Tau * i / 3));
            dart.AddChild(fin);
        }
        dart.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.019f, Height = 0.038f }, MaterialOverride = Glow(color.Lerp(Colors.White, 0.35f).ToHtml(false), 6), Position = new(0, 0, 0.15f), Scale = new(1, 1, 1.8f) });
        dart.AddChild(new OmniLight3D { LightColor = color, LightEnergy = 0.7f, OmniRange = 2.2f, Position = new(0, 0, 0.2f) });
        return dart;
    }

    /// <summary>A pulse gun's shot: a short streak.</summary>
    public static Node3D Bolt(Color color) => new MeshInstance3D
    {
        Mesh = new SphereMesh { Radius = 0.035f, Height = 0.07f, RadialSegments = 10, Rings = 5 }, MaterialOverride = Glow(color.ToHtml(false), 5), Scale = new(1, 1, 11)
    };

    private static MeshInstance3D Turned(Mesh mesh, Material material, float z) =>
        new() { Mesh = mesh, MaterialOverride = material, Rotation = new(-Mathf.Pi / 2, 0, 0), Position = new(0, 0, z) };

    /// <summary>The wreck on Orr: an old hull, broken open and long cold.</summary>
    public static Node3D Wreck()
    {
        var material = HullMaterial(0, plate: 0.4f);
        material.SetShaderParameter("hits", new Vector4[] { new(0.3f, 0.2f, -0.9f, 0.75f), new(-0.3f, 0.1f, 0.5f, 0.6f), new(0.1f, 0.4f, 1.3f, 0.7f), new(0, -0.2f, -1.9f, 0.8f) });
        material.SetShaderParameter("heat", new float[] { 0, 0, 0, 0 });
        material.SetShaderParameter("hit_count", 4);
        var wreck = new Node3D { Name = "Wreck" };
        var hull = new MeshBuilder().Paint("#6d7776").Hull(14, true, new(-2.0f, 0.35f, 0.25f), new(-1.0f, 0.6f, 0.42f), new(0.4f, 0.66f, 0.46f), new(1.6f, 0.5f, 0.36f))
            .Paint("#4a5150").Slab([new(-1.2f, 0.3f), new(1.0f, 0.3f), new(1.7f, 1.8f), new(0.9f, 1.9f)], 0.09f, 0.03f, new(new Basis(Vector3.Back, 0.7f) * new Basis(Vector3.Up, -Mathf.Pi / 2), Vector3.Zero));
        Greebles(hull, 3, 30, _ => (0.6f, 0.42f), -1.5f, 1.4f);
        var body = hull.Finish("hull", material);
        body.Rotation = new(0.2f, 0.5f, 0.35f);
        wreck.AddChild(body);
        var random = new Random(21);
        for (var i = 0; i < 14; i++)
        {
            var plate = new MeshBuilder().Paint("#59615f").Slab([new(-0.2f, -0.15f), new(0.22f, -0.1f), new(0.12f, 0.2f), new(-0.15f, 0.12f)], 0.04f, 0.01f, Transform3D.Identity).Finish($"plate{i}", material);
            plate.Position = new((random.NextSingle() - 0.5f) * 4.5f, (random.NextSingle() - 0.3f) * 1.2f, (random.NextSingle() - 0.5f) * 5);
            plate.Rotation = new(random.NextSingle() * 6, random.NextSingle() * 6, 0);
            wreck.AddChild(plate);
        }
        return wreck;
    }

    /// <summary>A weapon's color at full brightness, since light has no dark green.</summary>
    public static Color Bright(string color)
    {
        var c = new Color(color);
        var most = Mathf.Max(0.01f, Mathf.Max(c.R, Mathf.Max(c.G, c.B)));
        return new Color(c.R / most, c.G / most, c.B / most);
    }

    public static StandardMaterial3D Glow(string color, float energy) => new()
    {
        AlbedoColor = new Color(color), EmissionEnabled = true, Emission = new Color(color), EmissionEnergyMultiplier = energy,
    };
}
