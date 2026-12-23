// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;

namespace FirstLight.Game;

/// <summary>Short-lived effects: fireballs, sparks and drifting wreckage.</summary>
public static class Effects
{
    private static readonly Random Chance = new(17);

    /// <summary>A fireball that grows, burns out and removes itself.</summary>
    public static void Fireball(Node3D parent, Vector3 at, float size, float life)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://space/fireball.gdshader") };
        material.SetShaderParameter("seed", Chance.NextSingle() * 50);
        var ball = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 96, Rings = 48 }, MaterialOverride = material,
            Position = at, Scale = Vector3.One * size * 0.25f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(ball);
        var tween = ball.CreateTween().SetParallel();
        tween.TweenProperty(ball, "scale", Vector3.One * size, life).SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        tween.TweenMethod(Callable.From<float>(age => material.SetShaderParameter("age", age)), 0f, 1f, life);
        tween.Chain().TweenCallback(Callable.From(ball.QueueFree));
    }

    /// <summary>A burst of glowing fragments.</summary>
    public static void Sparks(Node3D parent, Vector3 at, Vector3 way, int count, float speed, float size = 0.013f)
    {
        var sparks = Particles(count, 0.9f, size, "#ffa040", 3);
        sparks.Position = at;
        sparks.OneShot = true;
        sparks.Explosiveness = 0.95f;
        var motion = (ParticleProcessMaterial)sparks.ProcessMaterial;
        motion.Direction = way;
        motion.Spread = 55;
        (motion.InitialVelocityMin, motion.InitialVelocityMax) = (speed * 0.25f, speed);
        parent.AddChild(sparks);
        sparks.Emitting = true;
        sparks.Finished += sparks.QueueFree;
    }

    /// <summary>Fire venting from a hole, until it is stopped.</summary>
    public static GpuParticles3D Fire(Vector3 at, Vector3 way, float size)
    {
        // White-hot at the hole, then orange, then a dull red as it thins out.
        var cooling = new Gradient { Offsets = [0, 0.25f, 0.6f, 1], Colors = [new(1.6f, 1.1f, 0.6f, 0.9f), new(1.5f, 0.55f, 0.12f, 0.75f), new(0.7f, 0.12f, 0.03f, 0.4f), new(0.15f, 0.03f, 0.02f, 0)] };
        var fire = Particles(34, 1.0f, size, "#ffffff", 1);
        fire.Position = at;
        fire.DrawPass1 = new QuadMesh { Size = Vector2.One * size * 1.5f, Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://space/flame.gdshader") } };
        var motion = (ParticleProcessMaterial)fire.ProcessMaterial;
        motion.ColorRamp = new GradientTexture1D { Gradient = cooling };
        var swell = new Curve();
        swell.AddPoint(new(0, 0.35f));
        swell.AddPoint(new(1, 1));
        motion.ScaleCurve = new CurveTexture { Curve = swell };
        motion.Direction = way;
        motion.Spread = 12;
        (motion.InitialVelocityMin, motion.InitialVelocityMax) = (size * 1.4f, size * 3.0f);
        return fire;
    }

    private static GpuParticles3D Particles(int count, float life, float size, string color, float energy)
    {
        var shrink = new Curve();
        shrink.AddPoint(new(0, 1));
        shrink.AddPoint(new(1, 0));
        return new GpuParticles3D
        {
            Amount = count, Lifetime = life, LocalCoords = true,
            ProcessMaterial = new ParticleProcessMaterial { Gravity = Vector3.Zero, ScaleMin = 0.4f, ScaleMax = 1, ScaleCurve = new CurveTexture { Curve = shrink }, DampingMin = 0.2f, DampingMax = 0.8f },
            DrawPass1 = new SphereMesh { Radius = size, Height = size * 2, RadialSegments = 6, Rings = 3, Material = ShipModels.Glow(color, energy) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>A chunk of ship adrift: it keeps moving and turning, and is gone
    /// after a few minutes.</summary>
    public static void SetAdrift(Node3D space, Node3D piece, Vector3 velocity, Vector3 spin, double minutes = 3)
    {
        var place = piece.GlobalTransform;
        piece.GetParent().RemoveChild(piece);
        var drift = new Adrift(velocity, spin, minutes * 60);
        space.AddChild(drift);
        drift.GlobalTransform = place;
        drift.AddChild(piece);
        piece.Transform = Transform3D.Identity;
    }

    public static Vector3 Any(float size) => new Vector3(Chance.NextSingle() - 0.5f, Chance.NextSingle() - 0.5f, Chance.NextSingle() - 0.5f) * 2 * size;
}

public partial class Adrift(Vector3 velocity, Vector3 spin, double left) : Node3D
{
    /// <summary>How fast the game is running, so that wreckage pauses with it.</summary>
    public static float Pace { get; set; } = 1;

    public override void _Process(double delta)
    {
        var dt = (float)delta * Pace;
        Position += velocity * dt;
        // Pieces turn about their own middle, not the ship's.
        if (spin.Length() > 0.001f && GetChildCount() > 0 && GetChild(0) is MeshInstance3D mesh)
        {
            var middle = mesh.GetAabb().GetCenter();
            var turn = new Basis(spin.Normalized(), spin.Length() * dt);
            Transform = Transform.TranslatedLocal(middle) * new Transform3D(turn, Vector3.Zero);
            Transform = Transform.TranslatedLocal(-middle);
        }
        if ((left -= dt) < 0) QueueFree();
    }
}
