// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;

namespace FirstLight.Game;

/// <summary>A thread of light drawn behind something as it moves. When that is
/// gone the thread hangs in space for a moment, thins and fades.</summary>
public partial class Thread : MeshInstance3D
{
    private const float Life = 4.5f, Width = 0.010f;
    private readonly Node3D leader;
    private readonly Color color;
    private readonly ImmediateMesh ribbon = new();
    private readonly List<(Vector3 At, float Age)> points = [];

    public Thread(Node3D leader, Color color)
    {
        (this.leader, this.color) = (leader, color);
        Mesh = ribbon;
        TopLevel = true;
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta * Adrift.Pace;
        for (var i = 0; i < points.Count; i++) points[i] = (points[i].At, points[i].Age + dt);
        points.RemoveAll(p => p.Age > Life);
        var flying = IsInstanceValid(leader) && !leader.IsQueuedForDeletion();
        if (flying)
        {
            var tail = leader.ToGlobal(new(0, 0, 0.2f));
            if (points.Count == 0 || points[^1].At.DistanceTo(tail) > 0.08f) points.Add((tail, 0));
        }
        else if (points.Count < 2) { QueueFree(); return; }

        ribbon.ClearSurfaces();
        if (points.Count < 2 || GetViewport().GetCamera3D() is not { } camera) return;
        ribbon.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (var i = 0; i < points.Count; i++)
        {
            var along = points[Math.Min(i + 1, points.Count - 1)].At - points[Math.Max(i - 1, 0)].At;
            var toward = camera.GlobalPosition - points[i].At;
            var left = 1 - points[i].Age / Life;
            // Never thinner than a pixel or so, or it would break up far away.
            var half = Mathf.Max(Width * (0.25f + 0.75f * left), toward.Length() * 0.0007f);
            var across = along.Cross(toward).Normalized() * half;
            var shade = color * (0.25f + 0.75f * left);
            ribbon.SurfaceSetColor(shade with { A = left });
            ribbon.SurfaceAddVertex(points[i].At + across);
            ribbon.SurfaceSetColor(shade with { A = left });
            ribbon.SurfaceAddVertex(points[i].At - across);
        }
        ribbon.SurfaceEnd();
    }
}
