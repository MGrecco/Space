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

    /// <summary>The Meridian: two long hulls joined by a central deck. The bows are
    /// tall and thin, and broaden aft into low, wide sterns. In the open bay between
    /// them the sensors are strung like a harp.</summary>
    private static IEnumerable<MeshInstance3D> Meridian(Material material)
    {
        const string pale = "#b4bdc6", deck = "#8d98a4", steel = "#6f7b88", dark = "#2c343d", light = "#5fe0d2", drive = "#9fe8ff", warm = "#ffd9a0";
        const float inside = 0.69f, bulkhead = -1.75f; // the inner face is straight; the bow breaks off at the bulkhead
        // The starboard hull. The port one is its mirror image.
        Ring[] shape = [.. new (float Z, float Wide, float High, float Shape)[]
        {
            (-3.34f, 0.010f, 0.13f, 2.2f), (-3.15f, 0.045f, 0.20f, 2.3f), (-2.8f, 0.105f, 0.26f, 2.5f), (-2.3f, 0.185f, 0.315f, 2.8f), (bulkhead, 0.265f, 0.35f, 3), (-0.9f, 0.365f, 0.38f, 3.4f),
            (0.1f, 0.44f, 0.385f, 3.6f), (1.1f, 0.46f, 0.365f, 3.7f), (1.9f, 0.43f, 0.31f, 3.8f), (2.5f, 0.38f, 0.23f, 3.8f), (2.82f, 0.345f, 0.175f, 3.8f),
        }.Select(r => new Ring(r.Z, r.Wide, r.High, 0.02f, r.Shape, inside + r.Wide))];

        var hull = new MeshBuilder();
        foreach (var side in new[] { -1f, 1f })
        {
            hull.Paint(pale).Hull(52, false, Mirror(Cut(shape, bulkhead, 2.82f, 30), side));
            // Along the hull: a raised walkway, a belt outside with a line of light, and a darker one inside.
            hull.Paint(deck).Hull(24, false, Mirror(Along(-1.55f, 2.35f, z => At(shape, z) is var r ? new(z, 0.42f * r.Wide, 0.05f, r.Lift + r.High, 3.6f, r.Side) : default), side));
            hull.Paint(steel).Hull(24, false, Mirror(Along(-1.6f, 2.55f, z => At(shape, z) is var r ? new(z, 0.045f, 0.34f * r.High, 0.02f, 3.6f, r.Side + r.Wide - 0.005f) : default), side));
            hull.Paint(light, 1.5f, 0).Hull(8, false, Mirror([.. Cut(shape, -1.1f, 2.1f, 20).Select(r => new Ring(r.Z, 0.010f, 0.010f, 0.02f, 2, r.Side + r.Wide + 0.038f))], side));
            // Bands where the frames are.
            foreach (var z in new[] { -0.45f, 0.75f, 1.75f }) Band(hull.Paint(steel), shape, z, side);
            // The drives are slots of light across the stern.
            hull.Paint(dark).Hull(44, false, Mirror([.. new[] { (2.74f, -0.01f), (2.79f, 0.022f), (2.95f, 0.014f), (3.0f, -0.02f) }.Select(b => At(shape, 2.82f) is var r ? new Ring(b.Item1, r.Wide + b.Item2, r.High + b.Item2, 0.02f, 4, r.Side) : default)], side));
            foreach (var y in new[] { -0.052f, 0.092f }) hull.Paint(drive, 4.5f, 0).Hull(24, false, Mirror([new(2.99f, 0.27f, 0.045f, y, 5, 1.035f), new(3.012f, 0.262f, 0.040f, y, 5, 1.035f)], side));
            Fittings(hull.Paint(steel), side < 0 ? 11 : 23, 60, shape, -1.4f, 2.4f, side);
        }
        // The central deck begins as a rounded nose in the bay and widens to meet the hulls.
        Ring[] middle = [new(-1.52f, 0.05f, 0.03f, 0, 2.4f), new(-1.42f, 0.17f, 0.085f, 0, 2.6f), new(-1.1f, 0.40f, 0.15f, 0, 2.8f), new(-0.65f, 0.68f, 0.20f, 0, 3), new(0, 0.84f, 0.235f, 0, 3.2f), new(1.2f, 0.88f, 0.25f, 0, 3.4f), new(2.1f, 0.84f, 0.21f, 0, 3.8f), new(2.4f, 0.80f, 0.16f, 0, 4)];
        hull.Paint(deck).Hull(48, false, Cut(middle, -1.52f, 2.4f, 30))
            // The hangar, open to the stern.
            .Paint(dark).Box(new(0, 0, 2.40f), new(0.84f, 0.20f, 0.05f), bevel: 0.015f).Paint(warm, 1.3f, 0).Box(new(0, -0.01f, 2.427f), new(0.66f, 0.10f, 0.012f));
        // Decks stepped up toward the bridge, whose windows look forward.
        Ring[] lower = [new(-0.72f, 0.06f, 0.03f, 0.19f, 2.6f), new(-0.55f, 0.24f, 0.10f, 0.21f, 2.8f), new(-0.15f, 0.40f, 0.17f, 0.24f, 3.2f), new(0.6f, 0.47f, 0.20f, 0.25f, 3.5f), new(1.4f, 0.42f, 0.17f, 0.25f, 3.5f), new(2.0f, 0.20f, 0.06f, 0.22f, 3)];
        Ring[] upper = [new(-0.18f, 0.05f, 0.03f, 0.43f, 2.6f), new(-0.05f, 0.18f, 0.08f, 0.44f, 2.8f), new(0.25f, 0.29f, 0.12f, 0.46f, 3.2f), new(0.75f, 0.29f, 0.12f, 0.46f, 3.4f), new(1.25f, 0.14f, 0.06f, 0.43f, 3)];
        Ring[] bridge = [new(0.06f, 0.03f, 0.02f, 0.595f, 2.6f), new(0.13f, 0.11f, 0.045f, 0.60f, 2.8f), new(0.3f, 0.165f, 0.065f, 0.605f, 3.2f), new(0.55f, 0.15f, 0.055f, 0.60f, 3.2f), new(0.78f, 0.05f, 0.02f, 0.575f, 2.8f)];
        hull.Paint(steel).Hull(44, false, Cut(lower, -0.72f, 2.0f, 26)).Paint(pale).Hull(44, false, Cut(upper, -0.18f, 1.25f, 22)).Paint(steel).Hull(36, false, Cut(bridge, 0.06f, 0.78f, 18))
            .Paint(light, 2.2f, 0).Hull(36, false, [.. Cut(bridge, 0.075f, 0.36f, 10).Select(r => r with { Wide = r.Wide + 0.004f, High = 0.009f, Lift = 0.618f, Shape = 2.6f })]);
        // Beam mounts above and below, matching ship.json.
        Mount(hull, new(0, 0.315f, -0.47f), Vector3.Up);
        Mount(hull, new(0, -0.205f, -0.55f), Vector3.Down);
        Fittings(hull.Paint(steel), 7, 40, middle, -0.6f, 2.1f, 1);
        yield return hull.Finish("hull", material);

        foreach (var (name, side) in new[] { ("port", -1f), ("starboard", 1f) })
        {
            var part = new MeshBuilder().Paint(pale).Hull(52, false, Mirror(Cut(shape, -3.34f, bulkhead, 22), side))
                // A long dark cheek on the inside, facing the sensors.
                .Paint(dark).Hull(16, false, Mirror(Along(-2.95f, -1.78f, z => new(z, 0.02f, 0.10f, 0.02f, 3.6f, inside)), side));
            Band(part.Paint(steel), shape, -2.35f, side);
            Mount(part, new(side * (At(shape, -2.0f) is var r ? r.Side + r.Wide - 0.012f : 0), 0.02f, -2.0f), new(side, 0, 0));
            Fittings(part.Paint(steel), side < 0 ? 31 : 37, 12, shape, -2.7f, -1.85f, side);
            yield return part.Finish($"section-bow-{name}", material);
        }

        // The sensors: two arched spars across the bay with strings between them. The
        // torpedo tube and the tractor are slung beneath.
        var harp = new MeshBuilder();
        Vector3 Arch(float x, float z) => (1 - x * x / 0.5f) is var bend ? new(x, 0.02f + 0.10f * bend, z - 0.20f * bend) : default;
        foreach (var (z, thick) in new[] { (-2.45f, 0.026f), (-1.32f, 0.034f) })
            for (var i = -8; i < 8; i++) harp.Paint(steel).Rod(Arch(i * 0.0885f, z), Arch((i + 1) * 0.0885f, z), thick, thick, 12);
        for (var i = -6; i <= 6; i++) harp.Paint(light, 2.4f, 0).Rod(Arch(i * 0.092f, -2.45f), Arch(i * 0.092f, -1.32f), 0.006f, 0.006f, 6);
        harp.Paint(steel).Hull(28, false, Along(-2.12f, -1.2f, z => new(z, 0.15f, 0.075f, -0.09f, 3.6f)))
            .Paint(dark).Box(new(0, -0.09f, -2.115f), new(0.20f, 0.085f, 0.03f), bevel: 0.01f).Paint("#a98be8", 2.2f, 0).Box(new(0, -0.09f, -2.134f), new(0.13f, 0.04f, 0.006f))
            .Paint(steel).Rod(new(0, 0.10f, -1.5f), new(0, -0.06f, -1.42f), 0.03f, 0.03f, 10);
        Mount(harp, new(0, -0.165f, -1.6f), Vector3.Down);
        yield return harp.Finish("section-harp", material);

        // The mast house behind the bridge, with masts of different heights.
        Ring[] house = [new(1.22f, 0.04f, 0.03f, 0.41f, 2.8f), new(1.36f, 0.15f, 0.08f, 0.42f, 3.2f), new(1.7f, 0.17f, 0.10f, 0.42f, 3.4f), new(2.02f, 0.05f, 0.03f, 0.34f, 3)];
        var mast = new MeshBuilder().Paint(steel).Hull(32, false, Cut(house, 1.22f, 2.02f, 16))
            .Paint(dark).Rod(new(-0.10f, 0.48f, 1.40f), new(-0.10f, 0.90f, 1.46f), 0.014f, 0.006f, 8).Rod(new(0.10f, 0.48f, 1.40f), new(0.10f, 0.78f, 1.44f), 0.014f, 0.006f, 8)
            .Box(new(-0.10f, 0.74f, 1.435f), new(0.16f, 0.010f, 0.02f)).Box(new(-0.10f, 0.82f, 1.445f), new(0.10f, 0.010f, 0.02f)).Paint(light, 3, 0).Ball(new(-0.10f, 0.905f, 1.46f), 0.012f, 8);
        Mount(mast, new(0, 0.52f, 1.70f), Vector3.Up);
        yield return mast.Finish("section-mast", material);

        // The keel house under the deck.
        Ring[] low = [new(-0.1f, 0.05f, 0.03f, -0.22f, 2.8f), new(0.25f, 0.22f, 0.10f, -0.25f, 3.2f), new(1.3f, 0.30f, 0.15f, -0.27f, 3.6f), new(2.0f, 0.20f, 0.07f, -0.22f, 3.4f), new(2.2f, 0.05f, 0.03f, -0.19f, 3)];
        var keel = new MeshBuilder().Paint(steel).Hull(36, false, Cut(low, -0.1f, 2.2f, 24))
            .Paint(warm, 1.1f, 0).Hull(16, false, [.. Cut(low, 0.4f, 1.6f, 12).Select(r => r with { Wide = r.Wide + 0.003f, High = 0.007f })]);
        Mount(keel, new(0, -0.42f, 1.3f), Vector3.Down);
        yield return keel.Finish("section-keel", material);
    }

    /// <summary>The cross-section at any place along a hull, on a smooth curve through
    /// the ones that are given.</summary>
    private static Ring At(Ring[] rings, float z)
    {
        var i = Math.Clamp(Array.FindLastIndex(rings, r => r.Z <= z), 0, rings.Length - 2);
        Ring a = rings[Math.Max(i - 1, 0)], b = rings[i], c = rings[i + 1], d = rings[Math.Min(i + 2, rings.Length - 1)];
        var t = Mathf.Clamp((z - b.Z) / (c.Z - b.Z), 0, 1);
        float Curve(Func<Ring, float> of) => Mathf.CubicInterpolateInTime(of(b), of(c), of(a), of(d), t, c.Z - b.Z, Math.Min(a.Z - b.Z, -0.001f), Math.Max(d.Z - b.Z, c.Z - b.Z + 0.001f));
        return new(z, Math.Max(Curve(r => r.Wide), 0.005f), Math.Max(Curve(r => r.High), 0.005f), Curve(r => r.Lift), Curve(r => r.Shape), Curve(r => r.Side));
    }

    /// <summary>A stretch of a hull in many fine steps.</summary>
    private static Ring[] Cut(Ring[] rings, float from, float to, int steps) => [.. Enumerable.Range(0, steps + 1).Select(i => At(rings, Mathf.Lerp(from, to, (float)i / steps)))];

    /// <summary>A long low shape that follows a hull and tapers to nothing at both ends.</summary>
    private static Ring[] Along(float from, float to, Func<float, Ring> shape) => [.. Enumerable.Range(0, 29).Select(i =>
    {
        var t = i / 28f;
        var full = Mathf.Sqrt(Mathf.Clamp(Math.Min(t, 1 - t) * 7, 0.004f, 1));
        return shape(Mathf.Lerp(from, to, t)) is var r ? r with { Wide = r.Wide * full, High = r.High * full } : default;
    })];

    /// <summary>The same cross-sections, for the port side when side is -1.</summary>
    private static Ring[] Mirror(Ring[] rings, float side) => [.. rings.Select(r => r with { Side = r.Side * side })];

    /// <summary>A narrow band around a hull, just proud of it.</summary>
    private static void Band(MeshBuilder to, Ring[] hull, float z, float side) =>
        to.Hull(52, false, Mirror([.. new[] { (-0.045f, -0.015f), (-0.034f, 0.006f), (0.034f, 0.006f), (0.045f, -0.015f) }.Select(b => At(hull, z + b.Item1) is var r ? r with { Wide = r.Wide + b.Item2, High = r.High + b.Item2 } : default)], side));

    /// <summary>A beam mount: a low housing on the hull with a slot of light.</summary>
    private static void Mount(MeshBuilder to, Vector3 at, Vector3 way)
    {
        var turn = new Basis(way.Cross(Vector3.Back), way, Vector3.Back);
        to.Paint("#2c343d").Box(at, new(0.15f, 0.07f, 0.34f), turn, 0.022f).Paint("#5fe0d2", 2.2f, 0).Box(at + way * 0.034f, new(0.035f, 0.012f, 0.24f), turn, 0.004f);
    }

    /// <summary>Hatches and housings lying flat on a hull, always the same ones.</summary>
    private static void Fittings(MeshBuilder to, int seed, int count, Ring[] hull, float bow, float stern, float side)
    {
        var random = new Random(seed);
        for (var i = 0; i < count; i++)
        {
            var r = At(hull, Mathf.Lerp(bow, stern, random.NextSingle()));
            // On the top or the bottom.
            var (across, up) = (random.NextSingle() * 1.1f - 0.55f, random.Next(2) == 0 ? 1f : -1f);
            var at = new Vector3(r.Side + across * r.Wide, r.Lift + up * (r.High - 0.004f) * Mathf.Pow(1 - Mathf.Pow(Math.Abs(across), r.Shape), 1 / r.Shape), r.Z);
            to.Box(at * new Vector3(side, 1, 1), new(0.03f + random.NextSingle() * 0.07f, 0.022f, 0.06f + random.NextSingle() * 0.20f), null, 0.007f);
        }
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

    /// <summary>A torpedo as the original game shows them: a ball of light.</summary>
    public static Node3D Star(Color color)
    {
        var star = new Node3D();
        star.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.05f, Height = 0.1f, RadialSegments = 12, Rings = 6 }, MaterialOverride = Glow(color.Lerp(Colors.White, 0.6f).ToHtml(false), 6) });
        star.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.09f, Height = 0.18f, RadialSegments = 12, Rings = 6 }, MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = color with { A = 0.45f }, BlendMode = BaseMaterial3D.BlendModeEnum.Add, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        } });
        star.AddChild(new OmniLight3D { LightColor = color, LightEnergy = 0.7f, OmniRange = 2.2f });
        return star;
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
