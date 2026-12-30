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
    public const float MetersPerUnit = 150;

    private readonly World world;
    private readonly Camera3D camera = new() { Fov = 58, Near = 0.05f, Far = 20000 };
    private readonly Node3D sky = new(); // follows the camera, so it never gets nearer
    private readonly Dictionary<string, ShipView> ships = [];
    private readonly Dictionary<int, (Node3D Shape, bool Torpedo)> shots = [];
    private MultiMeshInstance3D dust = null!;
    private readonly ShaderMaterial stream = new();
    private float carried, streamed;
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
    public bool Tracking => Mode == CameraMode.Locked && Watched is not null && world.FindShip(Cast.Player)!.Crossing is null;
    private Vector3? Watched => PlaceOf(world.FindShip(Cast.Player)!.Target);
    public Camera3D Camera => camera;

    /// <summary>A click on the view that was not a drag.</summary>
    public event Action<Vector2>? Clicked;

    /// <summary>A right click: the direction in space under the pointer.</summary>
    public event Action<Vec3>? Pointed;

    public override void _Ready()
    {
        AddChild(camera);
        var toStar = new Vector3(-0.75f, 0.42f, 0.5f).Normalized();
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://space/sky.gdshader") }, RadianceSize = Sky.RadianceSizeEnum.Size128, ProcessMode = Sky.ProcessModeEnum.Quality },
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color("#8b94a8"), AmbientLightEnergy = 0.13f,
                ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
                TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapExposure = 1.05f, TonemapWhite = 9,
                GlowEnabled = true, GlowIntensity = 0.5f, GlowBloom = 0.01f, GlowHdrThreshold = 1.0f, GlowHdrLuminanceCap = 8,
                SsaoEnabled = true, SsaoRadius = 0.6f, SsaoIntensity = 1.6f,
            }
        });
        var star = new DirectionalLight3D { LightColor = new Color("#ffe9cc"), LightEnergy = 2.9f, ShadowEnabled = true, DirectionalShadowMaxDistance = 260, ShadowBias = 0.03f };
        AddChild(star);
        star.LookAtFromPosition(toStar * 100, Vector3.Zero);
        // A weak light from the far side, as if from the gas, so nothing is lost in black.
        var fill = new DirectionalLight3D { LightColor = new Color("#8198c4"), LightEnergy = 0.22f };
        AddChild(fill);
        fill.LookAtFromPosition(-toStar * 100, Vector3.Zero);

        // The film finish lies over space and under every control.
        var film = new CanvasLayer { Layer = -1 };
        var print = new ColorRect { Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://space/film.gdshader") }, MouseFilter = Control.MouseFilterEnum.Ignore };
        print.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        // Under it, the threads of a current when we ride one.
        stream.Shader = GD.Load<Shader>("res://space/current.gdshader");
        var threads = new ColorRect { Material = stream, MouseFilter = Control.MouseFilterEnum.Ignore };
        threads.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        film.AddChild(threads);
        film.AddChild(print);
        AddChild(film);

        AddChild(sky);
        var selir = new Vector3(3900, 900, -8200);
        sky.AddChild(Ball("res://space/selir.gdshader", 2100, selir));
        sky.AddChild(Ball("res://space/air.gdshader", 2100 * 1.035f, selir));
        foreach (var body in world.Bodies) AddBody(body);
        foreach (var ship in world.Ships) Add(ship);
        AddDust();
    }

    private void Add(Ship ship)
    {
        colors[ship.Id] = world.Factions[ship.Faction].WeaponColor;
        AddChild(ships[ship.Id] = new ShipView(ship, colors[ship.Id]));
    }

    public Vector3? PlaceOf(string? id) =>
        id is null ? null : ships.TryGetValue(id, out var ship) ? ship.Position : rocks.TryGetValue(id, out var rock) ? rock.Position : world.BodyById(id)?.Position.ToUnits();

    public void SetMode(CameraMode mode)
    {
        Mode = mode;
        (yaw, pitch) = mode == CameraMode.Tactical ? (0.6f, 0.7f) : (0.35f, 0.28f);
        zoom = mode == CameraMode.Tactical ? 2.5f : 1;
    }

    /// <summary>Call after each step of the simulation.</summary>
    public void Stepped()
    {
        // What happened comes first, so that damage knows where it came from.
        for (; eventsShown < world.Events.Count; eventsShown++) Show(world.Events[eventsShown]);
        foreach (var ship in ships.Values) ship.Capture();
        foreach (var rock in world.Rocks)
        {
            if (!rocks.TryGetValue(rock.Id, out var shown)) AddChild(rocks[rock.Id] = shown = new RockView(rock));
            shown.Capture();
        }
    }

    /// <summary>Draws the moment a part of the way from the last step to the next.</summary>
    public void Draw(float partOfStep, float dt, float pace)
    {
        part = partOfStep;
        foreach (var ship in ships.Values) ship.Place(part);
        foreach (var rock in rocks.Values) rock.Place(part);
        Adrift.Pace = pace;
        foreach (var ship in ships.Values) ship.Animate(dt * pace, (id, shooter) => ships.TryGetValue(id, out var target) ? (target.Surface(shooter), 1) : rocks.TryGetValue(id, out var rock) ? (rock.Surface(shooter), Math.Max(1, rock.Radius * 0.8f)) : PlaceOf(id) is { } place ? (place, 1) : null);
        DrawShots();
        foreach (var ship in world.Ships) if (ship.Id != Cast.Player && !ship.Destroyed) ships[ship.Id].Visible = ship.Here;
        MoveCamera(dt);
        MoveDust();
        Stream(dt * pace);
    }

    /// <summary>The current streaming past, from where our bow points.</summary>
    private void Stream(float dt)
    {
        var us = world.FindShip(Cast.Player)!;
        var wanted = us.Crossing is { } crossing ? (crossing.Done > 0.85 ? 0.35f : 1) : (float)us.Charge * 0.22f;
        carried = Mathf.MoveToward(carried, us.Destroyed ? 0 : wanted, dt * (wanted > carried ? 2.5f : 1.8f));
        streamed += dt * (0.25f + carried * 2.6f);
        var size = GetViewport().GetVisibleRect().Size;
        var bow = camera.Position + us.Bow.ToUnits().Normalized() * 1000;
        if (!camera.IsPositionBehind(bow)) stream.SetShaderParameter("ahead", camera.UnprojectPosition(bow) / size);
        stream.SetShaderParameter("shape", size.X / size.Y);
        stream.SetShaderParameter("strength", Portrait is null ? carried : 0);
        stream.SetShaderParameter("run", streamed);
    }

    private void Show(SimEvent e)
    {
        if (e.Kind == EventKind.BodyFound && !placed.Contains(e.Ship)) AddBody(world.BodyById(e.Ship)!);
        if (e.Kind == EventKind.ShipArrived && !ships.ContainsKey(e.Ship)) Add(world.FindShip(e.Ship)!);
        if (e.Kind is EventKind.Broken or EventKind.Struck && rocks.Remove(e.Ship, out var gone)) gone.Finish(this);
        if (!ships.TryGetValue(e.Ship, out var ship)) return;
        switch (e.Kind)
        {
            case EventKind.ShieldDown: ship.Collapse(Enum.Parse<Facing>(e.Detail!)); break;
            case EventKind.HullHit: ship.AttackedFrom(PlaceOf(e.Other) ?? Vector3.Zero); break;
            case EventKind.SectionLost: ship.BreakOff(e.Detail!, this); break;
            case EventKind.ShipDestroyed: ship.Finish(); break;
            case EventKind.Departed or EventKind.Arrived:
                // Departures are seen where the ship was, arrivals where it now is.
                Effects.Flash(this, (e.Kind == EventKind.Departed ? world.FindShip(e.Ship)!.Crossing?.From.ToUnits() : null) ?? world.FindShip(e.Ship)!.Position.ToUnits(), 9, 1.3f, 0.9f, "#8fe8ff");
                break;
            case EventKind.Collided:
                ship.AttackedFrom(PlaceOf(e.Other) ?? Vector3.Zero);
                ship.Crash(PlaceOf(e.Other) ?? Vector3.Zero, Mathf.Clamp((float)e.Amount / 700, 0.1f, 1.5f));
                if (e.Ship == Cast.Player) shake = Mathf.Clamp((float)e.Amount / 300, 0.2f, 1.6f);
                break;
            case EventKind.Boarded when ships.TryGetValue(e.Other ?? "", out var sender): AddChild(new StrikePods(sender, ship)); break;
        }
    }

    /// <summary>What ships fire in when a weapon has no color of its own: that of
    /// the people who built them, even after they are taken.</summary>
    private readonly Dictionary<string, string> colors = [];
    private readonly Dictionary<string, RockView> rocks = [];
    private float shake;

    private void DrawShots()
    {
        foreach (var gone in shots.Keys.Where(n => world.Projectiles.All(p => p.Number != n)).ToList())
        {
            // A shot that ends beside a ship has struck it.
            var (shot, torpedo) = shots[gone];
            foreach (var ship in ships.Values)
                if (ship.Position.DistanceTo(shot.Position) < ship.Reach) ship.Strike(shot.Position, torpedo ? 1.5f : 0.7f, torpedo ? 2.2f : 0.9f);
            foreach (var rock in rocks.Values)
                if (rock.Position.DistanceTo(shot.Position) < rock.Radius + 1.5f) { Effects.Fireball(this, rock.Surface(shot.Position), torpedo ? 1.6f : 0.5f, 1.2f); Effects.Flash(this, rock.Surface(shot.Position), torpedo ? 1.6f : 0.5f, 0.5f); }
            shot.QueueFree();
            shots.Remove(gone);
        }
        foreach (var p in world.Projectiles)
        {
            var shot = shots.TryGetValue(p.Number, out var known) ? known.Shape : null;
            if (shot is null)
            {
                var color = ShipModels.Bright(world.FindShip(p.From) is { } shooter ? (p.Type == WeaponType.Torpedo ? shooter.Torpedo?.Color : null) ?? shooter.Weapons.First(w => w.Id == p.Weapon).Spec.Color ?? colors[p.From] : "#ffffff");
                // The original's torpedoes are points of light, without a trail.
                var original = world.FindShip(p.From)?.Spec.Original is not null;
                shot = p.Type != WeaponType.Torpedo ? ShipModels.Bolt(color) : original ? ShipModels.Star(color) : ShipModels.Dart(color);
                shots[p.Number] = (shot, p.Type == WeaponType.Torpedo);
                AddChild(shot);
                shot.Position = p.Position.ToUnits(); // or its trail would begin in the middle of the map
                if (p.Type == WeaponType.Torpedo && !original) AddChild(new Thread(shot, color));
            }
            // The next step is not known yet, so shots are drawn a step ahead.
            shot.Position = (p.Position - p.Velocity * (World.Step * (1 - part))).ToUnits();
            var direction = p.Velocity.ToUnits();
            shot.Quaternion = Basis.LookingAt(direction, Mathf.Abs(direction.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up).GetRotationQuaternion();
        }
    }

    // ---- Camera ----

    /// <summary>For pictures: a ship to look at, from a direction and distance in
    /// ship lengths, instead of the usual view.</summary>
    public (string Id, Vector3 From)? Portrait { get; set; }

    private void MoveCamera(float dt)
    {
        // A crash shakes the view for a moment.
        shake = Mathf.MoveToward(shake, 0, dt * 0.9f);
        camera.HOffset = shake * shake * 0.25f * Mathf.Sin(Time.GetTicksMsec() * 0.055f);
        if (Portrait is { Id: "torpedo" } close && shots.Values.LastOrDefault().Shape is { } dart)
        {
            camera.VOffset = 0;
            camera.LookAtFromPosition(dart.ToGlobal(close.From), dart.Position);
            sky.Position = camera.Position;
            return;
        }
        if (Portrait is { } portrait && ships.TryGetValue(portrait.Id, out var sitter))
        {
            var span = (float)world.FindShip(portrait.Id)!.Radius / MetersPerUnit * 2;
            camera.VOffset = 0;
            camera.LookAtFromPosition(sitter.ToGlobal(portrait.From * span), sitter.Position);
            sky.Position = camera.Position;
            return;
        }
        var own = ships[Cast.Player];
        var size = (float)world.FindShip(Cast.Player)!.Radius / MetersPerUnit;
        var distance = size * 3.3f * zoom;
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
        var target = world.FindShip(Cast.Player)!.Target;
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

    private readonly HashSet<string> placed = [];

    private void AddBody(Body body)
    {
        placed.Add(body.Id);
        var at = body.Position.ToUnits();
        if (body.Radius > 2000)
        {
            var moon = Ball("res://space/orr.gdshader", (float)body.Radius / MetersPerUnit, at);
            AddChild(moon);
            return;
        }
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

    // Specks drifting past, which make the ship's speed visible.
    private const float DustBox = 60;

    private void AddDust()
    {
        var random = new Random(8);
        dustPlaces = [.. Enumerable.Range(0, 700).Select(_ => new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * DustBox)];
        AddChild(dust = Dots(dustPlaces.Length, "#7f8ca3", i => (dustPlaces[i], 0.012f)));
    }

    private void MoveDust()
    {
        // The same specks are reused around the camera, wherever it goes.
        var corner = camera.Position - Vector3.One * DustBox / 2;
        for (var i = 0; i < dustPlaces.Length; i++)
        {
            var at = corner + (dustPlaces[i] - corner).PosMod(DustBox);
            dust.Multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.012f), at));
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
