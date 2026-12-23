// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

public enum CameraMode { Locked, Chase, Tactical }

/// <summary>
/// The view outside: ships, moons, shots, Selir and the stars, and the camera.
/// It reads the world and shows it; it never changes it.
/// </summary>
public partial class SpaceView : Node3D
{
    /// <summary>The scene is drawn smaller than life, to keep numbers manageable.</summary>
    public const float MetersPerUnit = 50;

    private readonly World world;
    private readonly Camera3D camera = new() { Fov = 50, Near = 0.2f, Far = 20000 };
    private readonly Node3D sky = new(); // follows the camera, so it never gets nearer
    private readonly Dictionary<string, ShipView> ships = [];
    private readonly Dictionary<int, MeshInstance3D> shots = [];
    private MultiMeshInstance3D dust = null!;
    private Vector3[] dustPlaces = [];
    private int eventsShown;
    private float part, yaw = 0.35f, pitch = 0.28f, zoom = 1;
    private Quaternion view = Quaternion.Identity;
    private bool dragged;
    private float lookX, lookY, sinceDrag = 9;
    private Vector3 offset;
    private string? lastTarget;

    public SpaceView(World world) => this.world = world;

    public CameraMode Mode { get; private set; } = CameraMode.Locked;

    /// <summary>True while the camera is holding a target in view.</summary>
    public bool Tracking => Mode == CameraMode.Locked && Watched is not null;
    private Vector3? Watched => PlaceOf(world.FindShip(Sandbox.Player)!.Target);
    public Camera3D Camera => camera;

    /// <summary>A click on the view that was not a drag.</summary>
    public event Action<Vector2>? Clicked;

    /// <summary>A right click: the direction in space under the pointer.</summary>
    public event Action<Vec3>? Pointed;

    public override void _Ready()
    {
        AddChild(camera);
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("#050912"),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color("#7f93b8"), AmbientLightEnergy = 0.5f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic, GlowEnabled = true, GlowIntensity = 0.7f,
            }
        });
        var star = new DirectionalLight3D { LightColor = new Color("#ffe6c0"), LightEnergy = 1.7f };
        AddChild(star);
        star.LookAtFromPosition(new(-80, 50, 60), Vector3.Zero);

        AddChild(sky);
        AddStars();
        sky.AddChild(Ball("res://space/selir.gdshader", 1500, new(3600, 1100, -8000)));
        foreach (var body in world.Bodies) AddBody(body);
        foreach (var ship in world.Ships) AddChild(ships[ship.Id] = new ShipView(ship));
        AddDust();
    }

    public Vector3? PlaceOf(string? id) =>
        id is null ? null : ships.TryGetValue(id, out var ship) ? ship.Position : world.BodyById(id)?.Position.ToUnits();

    public void SetMode(CameraMode mode)
    {
        Mode = mode;
        (yaw, pitch) = mode == CameraMode.Tactical ? (0.6f, 0.7f) : (0.35f, 0.28f);
        zoom = mode == CameraMode.Tactical ? 2.5f : 1;
    }

    /// <summary>Call after each step of the simulation.</summary>
    public void Stepped()
    {
        foreach (var ship in ships.Values) ship.Capture();
        for (; eventsShown < world.Events.Count; eventsShown++) Show(world.Events[eventsShown]);
    }

    /// <summary>Draws the moment a part of the way from the last step to the next.</summary>
    public void Draw(float partOfStep, float dt)
    {
        part = partOfStep;
        foreach (var ship in ships.Values) ship.Place(part);
        foreach (var ship in ships.Values) ship.Animate(dt, PlaceOf);
        DrawShots();
        MoveCamera(dt);
        MoveDust();
    }

    private void Show(SimEvent e)
    {
        if (!ships.TryGetValue(e.Ship, out var ship)) return;
        switch (e.Kind)
        {
            case EventKind.ShieldHit: ship.Strike(PlaceOf(e.Other) ?? Vector3.Zero, 0.6f); break;
            case EventKind.HullHit: ship.Burst(lost: false); break;
            case EventKind.ShipDestroyed: ship.Burst(lost: true); break;
        }
    }

    private void DrawShots()
    {
        foreach (var gone in shots.Keys.Where(n => world.Projectiles.All(p => p.Number != n)).ToList())
        {
            shots[gone].QueueFree();
            shots.Remove(gone);
        }
        foreach (var p in world.Projectiles)
        {
            if (!shots.TryGetValue(p.Number, out var shot))
            {
                var torpedo = p.Type == WeaponType.Torpedo;
                var radius = torpedo ? 0.35f : 0.2f;
                shots[p.Number] = shot = new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = radius, Height = radius * 2, RadialSegments = 8, Rings = 4 },
                    MaterialOverride = ShipModels.Glow(torpedo ? "#a98be8" : "#ffb868", 6), Scale = torpedo ? Vector3.One : new(0.7f, 0.7f, 5),
                };
                AddChild(shot);
            }
            // The next step is not known yet, so shots are drawn a step ahead.
            shot.Position = (p.Position - p.Velocity * (World.Step * (1 - part))).ToUnits();
            var direction = p.Velocity.ToUnits();
            shot.Quaternion = Basis.LookingAt(direction, Mathf.Abs(direction.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up).GetRotationQuaternion();
        }
    }

    // ---- Camera ----

    private void MoveCamera(float dt)
    {
        var own = ships[Sandbox.Player];
        var size = (float)world.FindShip(Sandbox.Player)!.Radius / MetersPerUnit;
        var distance = size * 4.5f * zoom;
        sinceDrag += dt;
        if (Tracking && Watched is { } foe && foe.DistanceTo(own.Position) > 0.5f)
        {
            // Stand behind our ship, a little above and to one side, and look
            // straight at the target: both stay in view wherever it goes. A drag
            // looks elsewhere for a moment.
            if (sinceDrag > 1.5f) (lookX, lookY) = (Mathf.MoveToward(lookX, 0, dt * 2), Mathf.MoveToward(lookY, 0, dt * 2));
            var toward = (foe - own.Position).Normalized();
            var up = Mathf.Abs(toward.Y) > 0.97f ? own.Quaternion * Vector3.Up : Vector3.Up;
            var right = toward.Cross(up).Normalized();
            var place = -toward * distance + toward.Cross(right).Normalized() * -distance * 0.13f + right * distance * 0.22f;
            var ease = 1 - Mathf.Exp(-dt * 7);
            offset = offset.Lerp(place, ease);
            camera.Position = own.Position + offset;
            // The deck covers the bottom of the window, so aim below the target.
            var aim = Basis.LookingAt((foe - camera.Position).Normalized(), up) * new Basis(Vector3.Right, -0.13f);
            view = view.Slerp(aim.GetRotationQuaternion(), ease).Normalized();
            camera.Basis = new Basis(view) * new Basis(Vector3.Up, lookX) * new Basis(Vector3.Right, lookY);
            camera.VOffset = 0;
        }
        else
        {
            var wanted = (Mode == CameraMode.Tactical ? Basis.Identity : new Basis(own.Quaternion)) * new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, -pitch);
            view = view.Slerp(wanted.GetRotationQuaternion(), 1 - Mathf.Exp(-dt * (sinceDrag < 0.3f ? 20 : 4))).Normalized();
            offset = view * new Vector3(0, 0, distance);
            camera.Transform = new Transform3D(new Basis(view), own.Position + offset);
            camera.VOffset = -distance * 0.16f;
        }
        sky.Position = camera.Position;
    }

    /// <summary>Goes back to holding the target when a new one is chosen.</summary>
    public void Track()
    {
        var target = world.FindShip(Sandbox.Player)!.Target;
        if (target is not null && target != lastTarget && Mode == CameraMode.Chase) Mode = CameraMode.Locked;
        lastTarget = target;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion { ButtonMask: var held } motion when (held & MouseButtonMask.Left) != 0:
                dragged |= motion.Relative.Length() > 1.5f;
                sinceDrag = 0;
                if (Tracking)
                {
                    lookX -= motion.Relative.X * 0.004f;
                    lookY = Mathf.Clamp(lookY - motion.Relative.Y * 0.004f, -1.2f, 1.2f);
                    break;
                }
                yaw -= motion.Relative.X * 0.005f;
                pitch = Mathf.Clamp(pitch + motion.Relative.Y * 0.005f, -1.45f, 1.45f);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left:
                if (left.Pressed) dragged = false;
                else if (!dragged) Clicked?.Invoke(left.Position);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } right:
                var d = camera.ProjectRayNormal(right.Position);
                Pointed?.Invoke(new Vec3(d.X, d.Y, d.Z));
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }: Zoom(0.92f); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }: Zoom(1.08f); break;
            case InputEventMagnifyGesture pinch: Zoom(1 / pinch.Factor); break;
            case InputEventPanGesture pan: Zoom(1 + pan.Delta.Y * 0.03f); break;
        }
    }

    private void Zoom(float factor) => zoom = Mathf.Clamp(zoom * factor, 0.5f, 60);

    // ---- Building the scene ----

    private void AddBody(Body body)
    {
        var at = body.Position.ToUnits();
        if (body.Radius > 1000) { AddChild(Ball("res://space/orr.gdshader", (float)body.Radius / MetersPerUnit, at)); return; }
        var wreck = ShipModels.Wreck();
        wreck.Position = at;
        wreck.Scale = Vector3.One * ((float)body.Radius / MetersPerUnit * 0.8f);
        AddChild(wreck);
    }

    private static MeshInstance3D Ball(string shader, float radius, Vector3 at) => new()
    {
        Mesh = new SphereMesh { Radius = radius, Height = radius * 2, RadialSegments = 128, Rings = 64 },
        MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>(shader) }, Position = at,
    };

    private void AddStars()
    {
        var random = new Random(4);
        sky.AddChild(Dots(1600, "#dce6f5", _ =>
            (new Vector3(Next(), Next(), Next()).Normalized() * 15000, 12 + 26 * Mathf.Pow(random.NextSingle(), 4))));
        float Next() => random.NextSingle() * 2 - 1 + 0.0001f;
    }

    // Specks drifting past, which make the ship's speed visible.
    private const float DustBox = 120;

    private void AddDust()
    {
        var random = new Random(8);
        dustPlaces = [.. Enumerable.Range(0, 350).Select(_ => new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * DustBox)];
        AddChild(dust = Dots(dustPlaces.Length, "#7f8ca3", i => (dustPlaces[i], 0.07f)));
    }

    private void MoveDust()
    {
        // The same specks are reused around the camera, wherever it goes.
        var corner = camera.Position - Vector3.One * DustBox / 2;
        for (var i = 0; i < dustPlaces.Length; i++)
        {
            var at = corner + (dustPlaces[i] - corner).PosMod(DustBox);
            dust.Multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.07f), at));
        }
    }

    private static MultiMeshInstance3D Dots(int count, string color, Func<int, (Vector3 At, float Size)> place)
    {
        var dots = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new SphereMesh { Radius = 0.5f, Height = 1, RadialSegments = 6, Rings = 3 }, InstanceCount = count,
        };
        for (var i = 0; i < count; i++)
        {
            var (at, size) = place(i);
            dots.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * size), at));
        }
        return new MultiMeshInstance3D
        {
            Multimesh = dots, ExtraCullMargin = 16000,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(color) },
        };
    }
}

public static class Units
{
    /// <summary>From meters in the simulation to units on screen.</summary>
    public static Vector3 ToUnits(this Vec3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z) / SpaceView.MetersPerUnit;
}
