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
            // Nor a broad band when an old thread drifts past the camera.
            var half = Mathf.Clamp(Width * (0.25f + 0.75f * left), toward.Length() * 0.0007f, toward.Length() * 0.0022f);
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

/// <summary>A strike team crossing: a handful of small pods that dart over on
/// curved paths and strike the hull.</summary>
public partial class StrikePods(ShipView from, ShipView to) : Node3D
{
    private const int Count = 4;
    private const float Crossing = 1.6f;
    private readonly List<(MeshInstance3D Pod, Vector3 Start, Vector3 End, Vector3 Bend, float Delay)> pods = [];
    private float age;

    public override void _Ready()
    {
        for (var i = 0; i < Count; i++)
        {
            var pod = new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.03f, Height = 0.12f }, MaterialOverride = ShipModels.Glow("#ffd9a0", 3), Visible = false };
            AddChild(pod);
            pods.Add((pod, Effects.Any(0.25f), Effects.Any(0.45f), Effects.Any(1.6f), i * 0.16f));
            AddChild(new Thread(pod, new Color("#ffb060")));
        }
    }

    public override void _Process(double delta)
    {
        age += (float)delta * Adrift.Pace;
        foreach (var (pod, start, end, bend, delay) in pods.ToList())
        {
            var part = (age - delay) / Crossing;
            if (part < 0) { pod.Position = from.ToGlobal(start); continue; }
            if (part >= 1)
            {
                if (pod.IsQueuedForDeletion()) continue;
                Effects.Sparks(to, end, Vector3.Up, 12, 1.5f);
                pods.RemoveAll(p => p.Pod == pod);
                pod.QueueFree();
                continue;
            }
            pod.Visible = true;
            var (a, b) = (from.ToGlobal(start), to.ToGlobal(end));
            var next = a.Lerp(b, part) + bend * Mathf.Sin(part * Mathf.Pi);
            if (next.DistanceTo(pod.Position) > 0.001f) pod.Quaternion = new Quaternion(Vector3.Up, (next - pod.Position).Normalized());
            pod.Position = next;
        }
        if (age > 8) QueueFree();
    }
}
