// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>A rock on screen, and what is seen when it breaks.</summary>
public partial class RockView : MeshInstance3D
{
    private readonly Rock rock;
    private readonly ShaderMaterial stone;
    private Vector3 from, to;

    public RockView(Rock rock)
    {
        this.rock = rock;
        stone = new ShaderMaterial { Shader = GD.Load<Shader>("res://space/rock.gdshader") };
        var seed = rock.Id.Aggregate(7, (sum, letter) => (sum * 31 + letter) % 997);
        stone.SetShaderParameter("seed", seed * 0.37f);
        if (rock.Flaw is { } flaw) stone.SetShaderParameter("flaw", new Vector3((float)flaw.X, (float)flaw.Y, (float)flaw.Z));
        Mesh = new SphereMesh { Radius = Radius, Height = Radius * 2, RadialSegments = 96, Rings = 48 };
        MaterialOverride = stone;
        Position = from = to = rock.Position.ToUnits();
    }

    public float Radius => (float)rock.Radius / SpaceView.MetersPerUnit;

    public void Capture()
    {
        (from, to) = (to, rock.Position.ToUnits());
        stone.SetShaderParameter("damage", 1 - (float)(rock.Condition / rock.Strength));
    }

    public void Place(float part) => Position = from.Lerp(to, part);

    /// <summary>Where a beam from some place meets the surface.</summary>
    public Vector3 Surface(Vector3 seen) => Position + (seen - Position).Normalized() * Radius * 0.88f;

    /// <summary>It comes apart, or strikes a moon.</summary>
    public void Finish(Node3D space)
    {
        Effects.Flash(space, Position, Radius * 2.2f, 1.6f, 1.2f);
        for (var i = 0; i < 4; i++) Effects.Fireball(space, Position + Effects.Any(Radius * 0.7f), Radius * (0.8f + i * 0.2f), 2.6f + i * 0.5f);
        Effects.Debris(space, Position, 220, Radius * 0.7f, Radius * 0.035f);
        QueueFree();
    }
}
