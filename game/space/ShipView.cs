// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>One ship on screen: its model, shield, engine glow and beams.</summary>
public partial class ShipView : Node3D
{
    private readonly Ship ship;
    private readonly ShaderMaterial shield = new() { Shader = GD.Load<Shader>("res://space/shield.gdshader") };
    private readonly List<(Weapon Weapon, MeshInstance3D Beam)> beams = [];
    private readonly StandardMaterial3D engineGlow = ShipModels.Glow("#9fe8ff", 0);
    private readonly Node3D model;
    private readonly MeshInstance3D blast;
    private readonly StandardMaterial3D blastGlow = ShipModels.Glow("#ff9a4a", 2);
    private Vector3 from, to;
    private Quaternion turnFrom, turnTo;
    private float flare, blastAge = -1;

    public ShipView(Ship ship)
    {
        this.ship = ship;
        Name = ship.Id;
        var scale = (float)ship.Spec.Scale / SpaceView.MetersPerUnit;
        model = ShipModels.For(ship.Spec.Model);
        model.Scale = Vector3.One * scale;
        AddChild(model);

        shield.SetShaderParameter("tint", new Color(ship.Spec.Shields.Color));
        var size = (float)ship.Spec.Radius * scale;
        AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1, Height = 2 }, MaterialOverride = shield, Scale = new(size * 0.75f, size * 0.7f, size * 1.2f)
        });
        foreach (var part in ship.Subsystems.Where(p => p.Spec.Kind == SubsystemKind.Engines))
            AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.18f * scale, Height = 0.36f * scale }, MaterialOverride = engineGlow,
                Position = part.Place.ToUnits()
            });
        foreach (var weapon in ship.Weapons.Where(w => w.Spec.Type == WeaponType.Beam))
        {
            var beam = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.05f, Height = 1, RadialSegments = 6 },
                MaterialOverride = ShipModels.Glow(ship.Spec.Shields.Color, 5), TopLevel = true, Visible = false
            };
            beams.Add((weapon, beam));
            AddChild(beam);
        }
        blastGlow.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        blast = new MeshInstance3D { Mesh = new SphereMesh { Radius = 1, Height = 2 }, MaterialOverride = blastGlow, Visible = false };
        AddChild(blast);
        Capture();
        Capture();
        Place(1);
    }

    /// <summary>Remembers where the ship is after a step, so that frames between
    /// steps can show it part of the way.</summary>
    public void Capture()
    {
        (from, turnFrom) = (to, turnTo);
        to = ship.Position.ToUnits();
        var a = ship.Attitude;
        turnTo = new Quaternion((float)a.X, (float)a.Y, (float)a.Z, (float)a.W).Normalized();
    }

    public void Place(float part)
    {
        Position = from.Lerp(to, part);
        Quaternion = turnFrom.Slerp(turnTo, part);
    }

    /// <summary>Lights the shield where it was struck.</summary>
    public void Strike(Vector3 attacker, float size)
    {
        flare = Mathf.Min(1, flare + size);
        shield.SetShaderParameter("hit_from", (Quaternion.Inverse() * (attacker - Position)).Normalized());
    }

    /// <summary>A flash on the hull, or, for a lost ship, an explosion.</summary>
    public void Burst(bool lost)
    {
        if (blastAge >= 0 && !lost) return;
        blastAge = 0;
        blast.SetMeta("lost", lost);
        if (lost) model.Visible = false;
    }

    public void Animate(float dt, Func<string, Vector3?> find)
    {
        flare = Mathf.MoveToward(flare, 0, dt * 1.6f);
        shield.SetShaderParameter("flare", flare);
        shield.SetShaderParameter("strength", ship.ShieldsRaised && !ship.Destroyed ? 0.035f : 0f);
        var speed = ship.Spec.Engines is { } engines ? (float)(ship.Velocity.Length / engines.MaxSpeed) : 0;
        engineGlow.EmissionEnergyMultiplier = ship.Destroyed ? 0 : (0.3f + speed * 3) * (float)ship.Effect(PowerSystem.Engines);

        foreach (var (weapon, beam) in beams)
        {
            var target = weapon.FiringAt is { } id ? find(id) : null;
            beam.Visible = target is not null;
            if (target is not { } end) continue;
            var start = ToGlobal(weapon.Place.ToUnits());
            beam.GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, (end - start).Normalized())).Scaled(Vector3.One), (start + end) / 2)
                .ScaledLocal(new(1, start.DistanceTo(end), 1));
        }

        if (blastAge < 0) return;
        blastAge += dt;
        var lost = blast.GetMeta("lost").AsBool();
        var life = lost ? 2.5f : 0.35f;
        var age = blastAge / life;
        blast.Visible = age < 1;
        blast.Scale = Vector3.One * (lost ? 1 + 6 * Mathf.Sqrt(age) : 0.5f + age);
        blastGlow.AlbedoColor = blastGlow.AlbedoColor with { A = 1 - age };
        blastGlow.EmissionEnergyMultiplier = 2.5f * (1 - age);
        if (age >= 1) blastAge = -1;
    }
}
