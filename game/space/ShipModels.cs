// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;

namespace FirstLight.Game;

/// <summary>
/// Stand-in models built from simple shapes, until milestone 4 loads real ones
/// from the ships' packages. The bow points toward -Z.
/// </summary>
public static class ShipModels
{
    /// <summary>The Meridian: a slim survey ship, a long keel with swept vanes
    /// for riding currents and an open lantern of sensors at the bow.</summary>
    public static Node3D Meridian()
    {
        var ship = new Node3D { Name = "Meridian" };
        var hull = Metal("#a9b8c9");
        var dark = Metal("#46566b");
        var glow = Glow("#2fb8aa", 1f);

        Spindle(ship, hull, 0.42f, 0.16f, 3.2f, new(0, 0, -1.2f));
        Spindle(ship, dark, 0.42f, 0.30f, 2.2f, new(0, 0, 1.5f), backward: true);
        Box(ship, dark, new(0.10f, 0.22f, 4.4f), new(0, -0.42f, 0.2f));
        for (var i = 0; i < 3; i++) // three vanes, evenly spaced around the keel
        {
            var arm = new Node3D { Rotation = new(0, 0, Mathf.Tau * i / 3) };
            ship.AddChild(arm);
            Box(arm, hull, new(0.05f, 1.9f, 0.7f), new(0, 1.15f, 0.9f), new(-0.55f, 0, 0));
            Box(arm, glow, new(0.06f, 1.5f, 0.04f), new(0, 1.3f, 0.63f), new(-0.55f, 0, 0));
        }
        for (var i = 0; i < 6; i++) // the lantern: ribs around a light
        {
            var rib = new Node3D { Position = new(0, 0, -3.25f), Rotation = new(0, 0, Mathf.Tau * i / 6) };
            ship.AddChild(rib);
            Box(rib, dark, new(0.03f, 0.03f, 1.0f), new(0, 0.24f, 0));
        }
        Ball(ship, glow, 0.13f, new(0, 0, -3.25f));
        Ball(ship, Glow("#58c8f0", 1.6f), 0.24f, new(0, 0, 2.62f));
        return ship;
    }

    /// <summary>The Gilded Oath: a tall, armored ship of state. Stacked gold
    /// slabs around a dark core, with a blade of a prow.</summary>
    public static Node3D GildedOath()
    {
        var ship = new Node3D { Name = "GildedOath" };
        var gold = Metal("#b98a3e", 0.65f);
        var dark = Metal("#3a2a24");
        var glow = Glow("#e08a30", 1f);

        Box(ship, dark, new(1.0f, 1.6f, 6.0f), new(0, 0, 0.3f));
        for (var i = 0; i < 5; i++)
        {
            var size = 1f - i * 0.13f;
            foreach (var side in new[] { -1f, 1f })
                Box(ship, gold, new(0.16f, 2.5f * size, 1.05f), new(side * (0.62f + 0.05f * i), 0.05f, 2.4f - i * 1.15f), new(0, side * 0.12f, side * -0.10f));
        }
        Wedge(ship, gold, new(3.0f, 2.2f, 0.5f), new(0, 0.05f, -3.6f));
        for (var i = 0; i < 3; i++)
            Box(ship, gold, new(0.7f - i * 0.18f, 0.35f, 1.8f - i * 0.45f), new(0, 0.98f + i * 0.33f, 1.4f));
        Box(ship, glow, new(1.04f, 0.05f, 4.6f), new(0, 0.42f, 0.2f));
        Box(ship, glow, new(1.04f, 0.05f, 4.6f), new(0, -0.42f, 0.2f));
        foreach (var x in new[] { -0.28f, 0.28f })
            Box(ship, Glow("#ff9a3c", 1.6f), new(0.3f, 0.9f, 0.1f), new(x, 0, 3.32f));
        return ship;
    }

    /// <summary>A stand-in for the wreck: a broken spine and scattered plates.</summary>
    public static Node3D Wreck()
    {
        var wreck = new Node3D { Name = "Wreck" };
        var metal = Metal("#7d8a8f", 0.7f);
        Box(wreck, metal, new(0.5f, 0.5f, 3.0f), new(0, 0.35f, 0), new(0.25f, 0.4f, 0.1f));
        Box(wreck, metal, new(0.4f, 0.4f, 1.6f), new(1.2f, 0.3f, -1.7f), new(-0.3f, 1.1f, 0.4f));
        for (var i = 0; i < 9; i++)
            Box(wreck, metal, new(0.08f, 0.9f - i * 0.05f, 0.5f),
                new(Mathf.Sin(i * 2.4f) * (0.8f + i * 0.18f), 0.25f, Mathf.Cos(i * 2.4f) * (0.8f + i * 0.18f)), new(i * 0.7f, i * 1.3f, i * 0.4f));
        Ball(wreck, Glow("#a98be8", 2.5f), 0.12f, new(0, 0.75f, 0.4f));
        return wreck;
    }

    public static Node3D For(string model) => model switch
    {
        "meridian.glb" => Meridian(),
        "gilded-oath.glb" => GildedOath(),
        _ => new MeshInstance3D { Mesh = new BoxMesh { Size = new(1.5f, 1, 5) } },
    };

    public static StandardMaterial3D Glow(string color, float energy) => new()
    {
        AlbedoColor = new Color(color),
        EmissionEnabled = true,
        Emission = new Color(color),
        EmissionEnergyMultiplier = energy,
    };

    private static StandardMaterial3D Metal(string color, float metallic = 0.4f) =>
        new() { AlbedoColor = new Color(color), Metallic = metallic, Roughness = 0.45f };

    private static void Box(Node3D parent, Material material, Vector3 size, Vector3 at, Vector3 turn = default) =>
        Add(parent, new BoxMesh { Size = size }, material, at, turn);

    private static void Ball(Node3D parent, Material material, float radius, Vector3 at) =>
        Add(parent, new SphereMesh { Radius = radius, Height = radius * 2 }, material, at, default);

    private static void Spindle(Node3D parent, Material material, float wide, float narrow, float length, Vector3 at, bool backward = false) =>
        Add(parent, new CylinderMesh { BottomRadius = wide, TopRadius = narrow, Height = length, RadialSegments = 8, Rings = 1 },
            material, at, new(backward ? Mathf.Pi / 2 : -Mathf.Pi / 2, 0, 0));

    /// <summary>A prow: a triangular blade pointing forward.</summary>
    private static void Wedge(Node3D parent, Material material, Vector3 size, Vector3 at) =>
        Add(parent, new PrismMesh { Size = size }, material, at, new(-Mathf.Pi / 2, 0, Mathf.Pi / 2));

    private static void Add(Node3D parent, PrimitiveMesh mesh, Material material, Vector3 at, Vector3 turn)
    {
        mesh.Material = material;
        parent.AddChild(new MeshInstance3D { Mesh = mesh, Position = at, Rotation = turn });
    }
}
