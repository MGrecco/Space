// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>
/// Runs the game: turns the player's input into commands, keeps time, and shows
/// the world on screen. Every rule lives in the core.
/// </summary>
public partial class Main : Node
{
    private static readonly int[] Paces = [1, 2, 4, 8];

    private readonly Control root = new() { Theme = Ui.Theme(), MouseFilter = Control.MouseFilterEnum.Ignore };
    private Node stage = null!; // everything that belongs to one session
    private SpaceView space = null!;
    private StationPanels panels = null!;
    private Markers markers = null!;
    private VBoxContainer callouts = null!;
    private Label state = null!, ending = null!;
    private Button pause = null!;
    private int eventsShown, pace;
    private double untilStep, untilRefresh;
    private Vec3 handTurn;

    public Session Session { get; private set; } = new();
    public bool Paused { get; private set; }
    private Ship Us => Session.World.FindShip(Sandbox.Player)!;

    public override void _Ready()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Start();
        Tour.StartIfAsked(this);
    }

    private void Start()
    {
        if (stage is not null) { RemoveChild(stage); stage.QueueFree(); }
        Ui.Clear(root);
        Session = new Session();
        foreach (var command in Sandbox.Setup()) Session.Send(command);
        (eventsShown, untilStep, pace, Paused, handTurn) = (0, 0, 0, false, Vec3.Zero);

        AddChild(stage = new Node());
        stage.AddChild(space = new SpaceView(Session.World));
        space.Clicked += at => { if (markers.At(at) is { } id) Send(new SetTarget(Us.Id, id)); };
        space.Pointed += direction => panels.Course(direction, Math.Max(panels.SpeedOrdered, 0.25));

        markers = new Markers(space, Session.World) { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(markers);
        markers.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        callouts = Ui.Column(6);
        callouts.MouseFilter = Control.MouseFilterEnum.Ignore;
        Place(callouts, 0, 0, 0, 0, 14, 14, 480, 400);

        ending = Ui.Heading("", 34);
        ending.HorizontalAlignment = HorizontalAlignment.Center;
        Place(ending, 0, 0, 1, 0, 0, 120, 0, 170);

        panels = new StationPanels(Session, Send);
        Place(panels, 0, 1, 1, 1, 10, -StationPanels.Height - 10, -10, -10);
        Place(TimeBar(), 1, 0, 1, 0, -650, 10, -10, 56);
        Step(); // so that sensors have looked around once
    }

    private Control TimeBar()
    {
        state = Ui.Inline(Ui.Small("", Ui.Ink));
        state.CustomMinimumSize = new(120, 0);
        pause = Ui.Plain("Pause", TogglePause);
        pause.CustomMinimumSize = new(86, 0);
        var cameras = new OptionButton { TooltipText = "C changes the camera" };
        foreach (var name in new[] { "Chase view", "Tactical view", "Target view" }) cameras.AddItem(name);
        cameras.ItemSelected += i => space.SetMode((CameraMode)(int)i);
        cameras.Name = "Cameras";
        return Ui.Panel(Ui.Row(8, state, pause, Ui.Plain("Faster", () => ChangePace(1)), Ui.Plain("Slower", () => ChangePace(-1)),
            cameras, Ui.Plain("Restart", () => Callable.From(Start).CallDeferred())), opacity: 0.85f);
    }

    public override void _Process(double delta)
    {
        if (!Paused)
        {
            // If the computer falls behind, time slows down rather than skipping.
            untilStep = Math.Min(untilStep + delta * Paces[pace], World.Step * 40);
            for (; untilStep >= World.Step; untilStep -= World.Step) Step();
        }
        space.Draw((float)(untilStep / World.Step), (float)delta * (Paused ? 0 : 1));
        untilRefresh -= delta;
        if (untilRefresh > 0) return;
        untilRefresh = 0.1;
        Refresh();
    }

    /// <summary>Moves the simulation on by one step.</summary>
    public void Step()
    {
        Session.Send(new Tick());
        space.Stepped();
        ShowEvents();
    }

    public void Send(ICommand command)
    {
        Session.Send(command);
        ShowEvents();
        untilRefresh = 0;
    }

    private void Refresh()
    {
        var w = Session.World;
        state.Text = $"{(int)w.Seconds / 60:00}:{(int)w.Seconds % 60:00}  {(Paused ? "paused" : $"×{Paces[pace]}")}";
        pause.Text = Paused ? "Resume" : "Pause";
        panels.Refresh();
        ending.Text = Us.Destroyed ? "The Meridian is lost" : Us.Surrendered ? "The Meridian has surrendered"
            : w.FindShip(Sandbox.Other) is not { } other ? "" : other.Destroyed ? "The Gilded Oath is lost" : other.Surrendered ? "The Gilded Oath has surrendered" : "";
    }

    private void ShowEvents()
    {
        var w = Session.World;
        for (; eventsShown < w.Events.Count; eventsShown++)
        {
            var e = w.Events[eventsShown];
            if (Callouts.For(w, e) is not var (who, text, color)) continue;
            var seconds = e.Tick / World.TicksPerSecond;
            panels.AddToLog($"{seconds / 60:00}:{seconds % 60:00}", who, text, color);
            var line = Ui.Panel(Ui.Voice(who, text, color, 15), opacity: 0.6f);
            line.MouseFilter = Control.MouseFilterEnum.Ignore;
            callouts.AddChild(line);
            if (callouts.GetChildCount() > 6) { var old = callouts.GetChild(0); callouts.RemoveChild(old); old.QueueFree(); }
            var fade = line.CreateTween();
            fade.TweenInterval(9);
            fade.TweenProperty(line, "modulate:a", 0.0, 2);
            fade.TweenCallback(Callable.From(line.QueueFree));
        }
    }

    // ---- Input ----

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey { Echo: false } key) return;
        if (key.Pressed && Shortcut(key.PhysicalKeycode))
        {
            GetViewport().SetInputAsHandled(); // or it would also press the focused button
            return;
        }
        FlyByHand(key);
    }

    private bool Shortcut(Key key)
    {
        switch (key)
        {
            case Key.Space: TogglePause(); return true;
            case Key.Equal: ChangePace(1); return true;
            case Key.Minus: ChangePace(-1); return true;
            case Key.Tab: NextTarget(); return true;
            case Key.C: NextCamera(); return true;
            case Key.G: Send(new SetShields(Us.Id, !Us.ShieldsRaised)); return true;
            case Key.B: Send(Us.Firing.Contains(WeaponType.Beam) ? new CeaseFire(Us.Id, WeaponType.Beam) : new OpenFire(Us.Id, WeaponType.Beam)); return true;
            case Key.X: Send(new Launch(Us.Id)); return true;
            case Key.T: Send(new Scan(Us.Id, Us.Target ?? "")); return true;
            case Key.R: ChangeSpeed(0.1); return true;
            case Key.F: ChangeSpeed(-0.1); return true;
            case >= Key.Key1 and <= Key.Key7: panels.Open((int)(key - Key.Key1)); return true;
            default: return false;
        }
    }

    /// <summary>Turns while keys are held; letting go stops the turn.</summary>
    private void FlyByHand(InputEventKey key)
    {
        if (key.PhysicalKeycode is not (Key.W or Key.S or Key.A or Key.D or Key.Q or Key.E)) return;
        GetViewport().SetInputAsHandled();
        var turn = new Vec3(Held(Key.S) - Held(Key.W), Held(Key.A) - Held(Key.D), Held(Key.Q) - Held(Key.E));
        if (turn == handTurn) return;
        var speed = panels.SpeedOrdered;
        handTurn = turn;
        Send(new TakeHelm(Us.Id, turn.X, turn.Y, turn.Z, speed));

        double Held(Key k) => (k == key.PhysicalKeycode ? key.Pressed : Input.IsPhysicalKeyPressed(k)) ? 1 : 0;
    }

    private void ChangeSpeed(double change)
    {
        var speed = Math.Clamp(Math.Round(panels.SpeedOrdered + change, 1), 0, 1);
        var m = Us.Maneuver;
        Send(m.Kind == ManeuverKind.Course ? new SetCourse(Us.Id, m.Heading, speed) : new TakeHelm(Us.Id, handTurn.X, handTurn.Y, handTurn.Z, speed));
    }

    private void NextTarget()
    {
        var ids = Us.Contacts.Where(c => c.InRange).Select(c => c.Id).ToList();
        if (ids.Count > 0) Send(new SetTarget(Us.Id, ids[(ids.IndexOf(Us.Target ?? "") + 1) % ids.Count]));
    }

    private void NextCamera()
    {
        var next = ((int)space.Mode + 1) % 3;
        space.SetMode((CameraMode)next);
        ((OptionButton)root.FindChild("Cameras", true, false)).Selected = next;
    }

    private void TogglePause()
    {
        Paused = !Paused;
        untilRefresh = 0;
    }

    private void ChangePace(int change)
    {
        pace = Math.Clamp(pace + change, 0, Paces.Length - 1);
        untilRefresh = 0;
    }

    private void Place(Control control, float left, float top, float right, float bottom,
        float leftGap, float topGap, float rightGap, float bottomGap)
    {
        root.AddChild(control);
        (control.AnchorLeft, control.AnchorTop, control.AnchorRight, control.AnchorBottom) = (left, top, right, bottom);
        (control.OffsetLeft, control.OffsetTop, control.OffsetRight, control.OffsetBottom) = (leftGap, topGap, rightGap, bottomGap);
    }
}
