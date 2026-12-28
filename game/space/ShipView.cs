// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>One ship on screen: its model, shield, engines and beams, and what
/// fighting has done to it. Damage is drawn where it landed, and sections that
/// break off drift away.</summary>
public partial class ShipView : Node3D
{
    private const int MostHits = 24;

    private sealed class Wound(Vector3 at, float amount)
    {
        public Vector3 At = at;
        public float Amount = amount, Heat = 1;
        public float Radius => Mathf.Min(0.10f + Mathf.Sqrt(Amount) * 0.0185f, 0.62f);
        public GpuParticles3D? Fire;
    }

    /// <summary>A strike on the shield, whose rings are still spreading. The place
    /// is on a ball of size 1, before it is stretched into the shell.</summary>
    private sealed class Impact(Vector3 at, float force, float worn, float reach)
    {
        public Vector3 At = at;
        public float Age;
        public readonly float Force = force, Worn = worn, Reach = reach;
    }

    private const int MostImpacts = 14;
    private readonly Ship ship;
    private readonly ShaderMaterial shield = new() { Shader = GD.Load<Shader>("res://space/shield.gdshader") };
    private readonly List<ShaderMaterial> hull;
    private readonly LookSpec look;
    private readonly List<(Weapon Weapon, MeshInstance3D Beam, MeshInstance3D? Flare)> beams = [];
    private readonly List<(Subsystem Engine, ShaderMaterial Plume, MeshInstance3D Shape)> plumes = [];
    private readonly Dictionary<string, MeshInstance3D> pieces;
    private readonly Dictionary<string, Vector3[]> skin = [];
    private readonly List<Wound> wounds = [];
    private readonly List<StandardMaterial3D> lights = [];
    private float clock;
    private readonly Node3D model;
    private readonly Random chance;
    private readonly float scale;
    private readonly float[] before;
    private readonly Vector3 middle, shell;
    private Vector3 from, to, lastAttacker;
    private Quaternion turnFrom, turnTo;
    private readonly List<Impact> impacts = [];
    private float sweep = 2, hullBefore, endAge = -1;
    private bool shielded;
    private Wound? open;
    private int openUntil, blasts;

    public ShipView(Ship ship, string usualColor)
    {
        this.ship = ship;
        Name = ship.Id;
        chance = new Random(ship.Spec.Name.Length * 31);
        scale = (float)ship.Spec.RadiusInMeters / ShipLoader.Reach / SpaceView.MetersPerUnit;
        look = ship.Spec.Look ?? new();
        (pieces, hull) = ShipLoader.Load(Cast.PackageOf(ship.Id));
        model = new Node3D { Name = "Model", Scale = Vector3.One * scale };
        AddChild(model);
        foreach (var piece in pieces.Values)
        {
            model.AddChild(piece);
            skin[piece.Name] = [.. Enumerable.Range(0, piece.Mesh.GetSurfaceCount())
                .SelectMany(i => piece.Mesh.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array())];
        }
        hullBefore = (float)ship.Hull;
        before = [.. ship.Parts.Select(p => (float)p.Condition)];

        shield.SetShaderParameter("tint", new Color(ship.Spec.Shields.Color));
        // The shield is an egg fitted loosely around whatever the model is.
        var bounds = pieces.Values.Select(p => p.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b));
        middle = bounds.GetCenter() * scale;
        shell = (bounds.Size * 0.62f + Vector3.One * 0.9f) * scale;
        AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 96, Rings = 48 }, MaterialOverride = shield, Scale = shell, Position = middle,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        foreach (var engine in ship.Subsystems.Where(p => p.Spec.Kind == SubsystemKind.Engines))
        {
            var plume = new ShaderMaterial { Shader = GD.Load<Shader>("res://space/plume.gdshader") };
            plume.SetShaderParameter("tint", new Color(look.Plume));
            plume.SetShaderParameter("strength", 0.45f + 0.55f * (float)look.PlumeSize);
            var shape = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.05f, Height = 1, CapTop = false, CapBottom = false, RadialSegments = 24 },
                MaterialOverride = plume, Rotation = new(-Mathf.Pi / 2, 0, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            plumes.Add((engine, plume, shape));
            AddChild(shape);
        }
        // Running lights: small, slow and steady, as on a great ship.
        foreach (var (color, side) in new[] { ("#ff4030", -1f), ("#38ff7a", 1f) })
        {
            var glow = ShipModels.Glow(color, 0);
            lights.Add(glow);
            var edge = skin.Values.SelectMany(p => p).MaxBy(p => p.X * side);
            AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.022f * scale, Height = 0.044f * scale }, MaterialOverride = glow, Position = edge * scale });
        }
        foreach (var weapon in ship.Weapons.Where(w => w.Spec.Type is WeaponType.Beam or WeaponType.Tractor))
        {
            var pull = weapon.Spec.Type == WeaponType.Tractor;
            var color = ShipModels.Bright(weapon.Spec.Color ?? usualColor);
            var beam = new MeshInstance3D
            {
                // A tractor beam spreads out until it holds the whole ship.
                Mesh = pull ? new CylinderMesh { TopRadius = 1, BottomRadius = 0.12f, Height = 1, RadialSegments = 48, CapTop = false, CapBottom = false }
                    : new CylinderMesh { TopRadius = 0.014f, BottomRadius = 0.022f, Height = 1, RadialSegments = 8 },
                MaterialOverride = pull ? new ShaderMaterial { Shader = GD.Load<Shader>("res://space/tractor.gdshader") } : Halo(color), TopLevel = true, Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            MeshInstance3D? flare = null;
            if (!pull)
            {
                // A pale core inside the colored light, and a flare where it leaves the hull.
                var core = ShipModels.Glow(color.Lerp(Colors.White, 0.7f).ToHtml(false), 2.6f);
                beam.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.004f, BottomRadius = 0.007f, Height = 1, RadialSegments = 6 }, MaterialOverride = core, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                flare = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.045f, Height = 0.09f, RadialSegments = 12, Rings = 6 }, MaterialOverride = Halo(color), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                AddChild(flare);
            }
            beams.Add((weapon, beam, flare));
            AddChild(beam);
        }
        Capture();
        Capture();
        Place(1);
    }

    /// <summary>Remembers where the ship is after a step, so that frames between
    /// steps can show it part of the way, and marks any new damage.</summary>
    public void Capture()
    {
        (from, turnFrom) = (to, turnTo);
        to = ship.Position.ToUnits();
        var a = ship.Attitude;
        turnTo = new Quaternion((float)a.X, (float)a.Y, (float)a.Z, (float)a.W).Normalized();
        MarkDamage();
    }

    public void Place(float part)
    {
        Position = from.Lerp(to, part);
        Quaternion = turnFrom.Slerp(turnTo, part);
    }

    /// <summary>Shots that end within this distance have hit the ship.</summary>
    public float Reach => (float)(ship.Spec.RadiusInMeters / SpaceView.MetersPerUnit) * 1.5f + 1.5f;

    /// <summary>A shot meets the shield: a flash, and rings that spread from it.</summary>
    public void Strike(Vector3 from, float force, float reach)
    {
        var way = (Quaternion.Inverse() * (from - Position)).Normalized();
        if (Holds(way)) Ripple(way, force, reach);
    }

    /// <summary>One side of the shield gives way.</summary>
    public void Collapse(Facing side)
    {
        var way = side switch
        {
            Facing.Front => Vector3.Forward, Facing.Rear => Vector3.Back, Facing.Top => Vector3.Up,
            Facing.Bottom => Vector3.Down, Facing.Left => Vector3.Left, _ => Vector3.Right
        };
        Ripple(way, 2.6f, 3.2f, worn: 1);
    }

    private static Facing SideOf(Vector3 way) => Combat.FacingOf(new Vec3(way.X, way.Y, way.Z));

    private bool Holds(Vector3 way) =>
        ship.ShieldsRaised && !ship.ShieldsDown[(int)SideOf(way)] && ship.Effect(PowerSystem.Shields) > 0;

    private void Ripple(Vector3 way, float force, float reach, float? worn = null)
    {
        var side = SideOf(way);
        var left = ship.Spec.Shields.Strength[side] is > 0 and var full ? (float)(ship.Shields[(int)side] / full) : 0;
        if (impacts.Count == MostImpacts) impacts.Remove(impacts.MaxBy(i => i.Age)!);
        impacts.Add(new((way / shell).Normalized(), force, worn ?? 1 - left, reach));
    }

    /// <summary>A beam keeps pressing on the shield, and rings follow each other
    /// from where it lands.</summary>
    private void Press(Vector3 way)
    {
        var at = (way / shell).Normalized();
        if (impacts.Find(i => i.Age < 0.38f && i.At.Dot(at) > 0.9f) is { } last) last.At = at;
        else Ripple(way, 0.7f, 0.95f);
    }

    public void AttackedFrom(Vector3 attacker) => lastAttacker = attacker;

    /// <summary>Where a beam aimed at this ship ends: on the shield if it holds,
    /// or on the hull where it is burning.</summary>
    public Vector3 Surface(Vector3 shooter)
    {
        var way = (Quaternion.Inverse() * (shooter - Position)).Normalized();
        if (Holds(way))
        {
            Press(way);
            return ToGlobal(middle + way / (way / shell).Length());
        }
        return ToGlobal(open is not null ? open.At * scale : Vector3.Zero);
    }

    // ---- Damage ----

    private void MarkDamage()
    {
        var parts = ship.Parts.ToList();
        var lost = hullBefore - (float)ship.Hull;
        hullBefore = (float)ship.Hull;
        var struck = -1;
        for (var i = 0; i < before.Length; i++)
        {
            if (before[i] - parts[i].Condition > 0.01 && struck < 0) struck = i;
            before[i] = (float)parts[i].Condition;
        }
        if (lost <= 0.01f) return;

        // A beam keeps burning one place for a while; anything else hits anew.
        if (open is null || --openUntil <= 0 || lost > 20)
        {
            var way = (turnTo.Inverse() * (lastAttacker - to)).Normalized();
            var near = struck >= 0 ? parts[struck].Place.ToUnits() / scale : Vector3.Zero;
            var place = OnSkin(near + way * 0.9f + Effects.Any(0.45f));
            open = wounds.Find(w => w.At.DistanceTo(place) < 0.22f);
            if (open is null)
            {
                open = new Wound(place, 0);
                wounds.Add(open);
                if (wounds.Count > MostHits) Forget(wounds.MinBy(w => w == open ? float.MaxValue : w.Amount)!);
            }
            openUntil = 14;
            Effects.Sparks(this, open.At * scale, Outward(open.At), lost > 20 ? 40 : 14, lost > 20 ? 5 : 2.5f);
            if (lost > 20)
            {
                Effects.Fireball(this, open.At * scale, 0.45f + lost * 0.002f, 1.5f);
                Effects.Flash(this, open.At * scale + Outward(open.At) * 0.2f, 0.45f + lost * 0.002f, 0.5f, 0.7f);
                Effects.Debris(this, open.At * scale, 10, 1.2f, 0.02f);
            }
        }
        open.Amount += lost;
        open.Heat = 1;
        if (open is { Amount: > 160, Fire: null } && wounds.Count(w => w.Fire is not null) < 5)
        {
            open.Fire = Effects.Fire(open.At * scale, Outward(open.At), 0.32f * scale);
            AddChild(open.Fire);
        }
    }

    private void Forget(Wound wound)
    {
        wound.Fire?.QueueFree();
        wounds.Remove(wound);
    }

    private static Vector3 Outward(Vector3 at) => (at with { Z = at.Z * 0.15f }).Normalized() is var way && way.IsNormalized() ? way : Vector3.Up;

    /// <summary>The nearest place on what is left of the hull.</summary>
    private Vector3 OnSkin(Vector3 near)
    {
        var (best, distance) = (Vector3.Zero, float.MaxValue);
        foreach (var points in skin.Values)
            for (var i = chance.Next(3); i < points.Length; i += 3)
                if (points[i].DistanceSquaredTo(near) is var d && d < distance) (best, distance) = (points[i], d);
        return best;
    }

    /// <summary>A section breaks away, burning, and leaves a hole behind.</summary>
    public void BreakOff(string id, Node3D space)
    {
        var section = ship.Sections.FirstOrDefault(s => s.Id == id);
        if (section is null || !pieces.Remove(id, out var piece)) return;
        skin.Remove(id, out var edge);
        var center = piece.Mesh.GetAabb().GetCenter();
        // It tears where the section and the rest of the hull are closest.
        var stump = Enumerable.Range(0, 80).Select(_ => edge![chance.Next(edge.Length)]).Select(p => (Joint: OnSkin(p), From: p))
            .MinBy(pair => pair.Joint.DistanceTo(pair.From)).Joint;
        foreach (var wound in wounds.Where(w => w.At.DistanceTo(center) < 0.9f).ToList()) Forget(wound);
        open = null;
        var tear = new Wound(stump, 620);
        wounds.Add(tear);
        AddChild(tear.Fire = Effects.Fire(stump * scale, Outward(center), 0.5f * scale));

        // The piece keeps its scars, and gets a torn end of its own.
        for (var i = 0; i < piece.Mesh.GetSurfaceCount(); i++)
        {
            var own = (ShaderMaterial)piece.Mesh.SurfaceGetMaterial(i).Duplicate();
            own.SetShaderParameter("hits", new Vector4[] { new(stump.X, stump.Y, stump.Z, 0.55f), new(center.X, center.Y, center.Z, 0.22f) });
            own.SetShaderParameter("heat", new[] { 1f, 0.6f });
            own.SetShaderParameter("hit_count", 2);
            own.SetShaderParameter("glow", 0.0f);
            piece.SetSurfaceOverrideMaterial(i, own);
            var cool = piece.CreateTween();
            cool.TweenMethod(Callable.From<float>(h => own.SetShaderParameter("heat", new[] { h, h * 0.6f })), 1f, 0.05f, 25);
        }

        var away = (Quaternion * Outward(center)).Normalized();
        for (var i = 0; i < 4; i++) Effects.Fireball(this, (stump.Lerp(center, i / 3f) + Effects.Any(0.15f)) * scale, 0.7f + i * 0.25f, 1.5f + i * 0.4f);
        Effects.Flash(this, stump * scale, 1.4f, 0.8f);
        Effects.Debris(this, stump * scale, 40, 1.8f, 0.035f);
        Effects.Sparks(this, stump * scale, Outward(center), 60, 5, 0.018f);
        Effects.SetAdrift(space, piece, ship.Velocity.ToUnits() * 0.92f + away * 1.6f, Effects.Any(0.8f));
    }

    /// <summary>The ship is lost: blasts run along it, then it comes apart.</summary>
    public void Finish() => endAge = 0;

    private void ComeApart(Node3D space)
    {
        foreach (var wound in wounds) wound.Fire?.QueueFree();
        foreach (var (_, piece) in pieces)
        {
            var away = piece.Mesh.GetAabb().GetCenter();
            Effects.SetAdrift(space, piece, ship.Velocity.ToUnits() * 0.12f + Quaternion * away.Normalized() * (piece.Name == "hull" ? 0.05f : 0.75f), Effects.Any(piece.Name == "hull" ? 0.18f : 0.7f), 8);
        }
        pieces.Clear();
    }

    /// <summary>Colored light that adds to whatever is behind it.</summary>
    private static StandardMaterial3D Halo(Color color)
    {
        var halo = ShipModels.Glow(color.ToHtml(false), 3);
        halo.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
        halo.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        halo.AlbedoColor = color with { A = 0.6f };
        return halo;
    }

    /// <summary>Two hulls meet: fire and torn plating between them.</summary>
    public void Crash(Vector3 other, float force)
    {
        var at = ToLocal(Position + (other - Position).Normalized() * scale * 2);
        for (var i = 0; i < 3; i++) Effects.Fireball(this, at + Effects.Any(0.7f) * scale, (0.9f + force * 1.4f) * scale, 1.6f + i * 0.4f);
        Effects.Flash(this, at, (1.2f + force) * scale, 0.9f);
        Effects.Debris(this, at, 70, 2.5f + force, 0.04f);
        Effects.Sparks(this, at, at.Normalized(), 140, 7 + force * 6, 0.024f);
    }

    // ---- Every frame ----

    private void AnimateShield(float dt)
    {
        var up = ship.ShieldsRaised && !ship.Destroyed;
        // Raising it sends one glow along the ship from bow to stern.
        if (up && !shielded) sweep = -1.3f;
        shielded = up;
        sweep = Mathf.Min(2, sweep + dt * 2.2f);
        foreach (var impact in impacts) impact.Age += dt;
        impacts.RemoveAll(i => i.Age > 2.8f);
        var (places, forces) = (new Vector4[MostImpacts], new Vector4[MostImpacts]);
        for (var i = 0; i < impacts.Count; i++)
        {
            var hit = impacts[i];
            (places[i], forces[i]) = (new(hit.At.X, hit.At.Y, hit.At.Z, hit.Age), new(hit.Force, hit.Worn, hit.Reach, 0));
        }
        shield.SetShaderParameter("impacts", places);
        shield.SetShaderParameter("forces", forces);
        shield.SetShaderParameter("impact_count", impacts.Count);
        shield.SetShaderParameter("strength", up ? 1f : 0f);
        shield.SetShaderParameter("sweep", up ? sweep : 2f);
    }

    public void Animate(float dt, Func<string, Vector3, (Vector3 At, float Width)?> aim)
    {
        clock += dt;
        foreach (var light in lights) light.EmissionEnergyMultiplier = !ship.Destroyed && clock % 2.4f < 0.35f ? 12 : 0.4f;
        AnimateShield(dt);

        var speed = ship.Spec.Engines is { } engines ? (float)(ship.Velocity.Length / engines.MaxSpeed) : 0;
        foreach (var (engine, plume, shape) in plumes)
        {
            var on = !ship.Destroyed && engine.Works && !engine.Gone;
            var size = (float)look.PlumeSize;
            var length = (0.35f + speed * 2.6f) * scale * Mathf.Sqrt(size) * (0.4f + 0.6f * size);
            shape.Visible = on;
            shape.Scale = new(scale * size, length, scale * size);
            shape.Position = engine.Place.ToUnits() + new Vector3(0, 0, length / 2 + 0.22f * scale * size);
            plume.SetShaderParameter("power", (0.25f + speed * 1.1f) * (float)ship.Power[PowerSystem.Engines]);
        }

        foreach (var (weapon, beam, flare) in beams)
        {
            var start = ToGlobal(weapon.FiresFrom.ToUnits());
            var target = weapon.FiringAt is { } id ? aim(id, start) : null;
            beam.Visible = target is not null;
            if (flare is not null) (flare.Visible, flare.Position) = (beam.Visible, weapon.FiresFrom.ToUnits());
            if (target is not var (end, width)) continue;
            var wide = 1f;
            if (beam.MaterialOverride is ShaderMaterial force)
            {
                force.SetShaderParameter("reach", start.DistanceTo(end));
                wide = width;
            }
            else
            {
                // Disabling beams are thinner and flutter. Beams against the crew
                // are a faint, wide haze that throbs.
                wide = ship.Beams switch { BeamSetting.Disable => 0.55f + 0.25f * Mathf.Sin(clock * 60), BeamSetting.Crew => 2.2f + 0.8f * Mathf.Sin(clock * 14), _ => 1 };
                ((StandardMaterial3D)beam.MaterialOverride).EmissionEnergyMultiplier = ship.Beams switch { BeamSetting.Disable => 1.4f, BeamSetting.Crew => 0.7f, _ => 3 };
            }
            beam.GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, (end - start).Normalized())), (start + end) / 2)
                .ScaledLocal(new(wide, start.DistanceTo(end), wide));
        }

        var hits = new Vector4[MostHits];
        var heat = new float[MostHits];
        for (var i = 0; i < Math.Min(wounds.Count, MostHits); i++)
        {
            var w = wounds[i];
            w.Heat = Mathf.MoveToward(w.Heat, 0.08f, dt * 0.04f);
            (hits[i], heat[i]) = (new(w.At.X, w.At.Y, w.At.Z, w.Radius), w.Heat);
        }
        foreach (var material in hull)
        {
            material.SetShaderParameter("glow", ship.Destroyed ? 0f : 1f);
            material.SetShaderParameter("hits", hits);
            material.SetShaderParameter("heat", heat);
            material.SetShaderParameter("hit_count", Math.Min(wounds.Count, MostHits));
        }

        if (endAge < 0) return;
        endAge += dt;
        for (; blasts < 9 && endAge > blasts * 0.3f; blasts++)
        {
            var place = OnSkin(Effects.Any(2.5f)) * scale;
            Effects.Fireball(this, place, 1.0f + blasts * 0.16f, 1.8f);
            Effects.Flash(this, place * 1.1f, 0.8f + blasts * 0.1f, 0.5f, 0.6f);
        }
        if (endAge < 3.0f || pieces.Count == 0) return;
        // The reactor goes: one great flash, then fire rolling out in several clouds.
        Effects.Flash(this, Vector3.Zero, 7 * scale, 2.2f, 1.6f);
        Effects.Fireball(this, Vector3.Zero, 5.5f * scale, 7.0f);
        for (var i = 0; i < 5; i++) Effects.Fireball(this, Effects.Any(1.8f) * scale, (2.0f + i * 0.4f) * scale, 4.5f + i * 0.6f);
        Effects.Sparks(this, Vector3.Zero, Vector3.Up, 220, 13, 0.028f, 180);
        Effects.Debris(this, Vector3.Zero, 260, 3.5f, 0.09f);
        ComeApart(GetParent<Node3D>());
    }
}
