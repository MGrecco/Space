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
    private Deck deck = null!;
    private Drawers drawers = null!;
    private VBoxContainer alerts = null!;
    private Markers markers = null!;
    private TacticalMap map = null!;
    private VBoxContainer callouts = null!;
    private Label state = null!, ending = null!;
    private Tile pause = null!, camera = null!, sound = null!, mapTile = null!;
    private readonly Sounds sounds = new();
    private PanelContainer danger = null!, passage = null!;
    private readonly List<(string Time, string Who, string Text, Color Color)> said = [];
    private int eventsShown, pace;
    private double untilStep, untilRefresh;
    private Vec3 handTurn;

    public Session Session { get; private set; } = new();
    public bool Paused { get; private set; }
    public SpaceView Space => space;
    public TacticalMap Map => map;

    /// <summary>For pictures: the view without the deck.</summary>
    public bool DeckHidden { set => root.Visible = !value; }
    private MissionScreen? screen;
    private PanelContainer? hold, outcome, speech;
    private Line? lastSaid;
    private string spoken = "";
    private Label? patience;
    private string? held;

    /// <summary>The mission being played, with its ships and the captain's standing
    /// orders; null on the practice range.</summary>
    private (Mission Mission, IReadOnlyDictionary<string, ShipPackage> Packages, IReadOnlyDictionary<string, string> Orders)? chosen;

    private Ship Us => Session.World.FindShip(Cast.Player)!;

    public override void _Ready()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        const string write = "--write-ships=";
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(write)) is { } folder)
        {
            ShipModels.WriteShips(folder[write.Length..]);
            GetTree().Quit();
            SetProcess(false);
            return;
        }
        // On very dense screens the 3D is drawn a little smaller and sharpened,
        // which keeps it smooth. The deck stays at full sharpness.
        GetViewport().Scaling3DMode = Viewport.Scaling3DModeEnum.Fsr;
        GetWindow().SizeChanged += FitDetail;
        FitDetail();
        Sounds.Silent = OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--tour="));
        AddChild(sounds);
        const string mission = "--mission=";
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(mission)) is { } asked) ShowMissions(asked[mission.Length..]);
        else if (Tour.StartsInPractice) Start();
        else ShowMissions();
        Tour.StartIfAsked(this);
    }

    private void FitDetail() => GetViewport().Scaling3DScale = Mathf.Clamp(2600f / Mathf.Max(GetWindow().Size.X, 1), 0.6f, 1);

    private void Start()
    {
        if (stage is not null) { RemoveChild(stage); stage.QueueFree(); }
        Ui.Clear(root);
        (screen, hold, outcome, held, speech, patience, lastSaid, spoken) = (null, null, null, null, null, null, null, "");
        Session = new Session();
        if (chosen is var (mission, packages, orders))
        {
            Session.Send(new StartMission(mission, packages.ToDictionary(p => p.Key, p => p.Value.Ship), orders));
            Cast.Begin(Session.World, mission.Ships.Select(s => KeyValuePair.Create(s.Id, packages[s.Package])));
        }
        else
        {
            foreach (var command in Sandbox.Setup()) Session.Send(command);
            Cast.Begin(Session.World, Sandbox.Packages);
        }
        (eventsShown, untilStep, pace, Paused, handTurn) = (0, 0, 0, false, Vec3.Zero);

        AddChild(stage = new Node());
        stage.AddChild(space = new SpaceView(Session.World));
        space.Clicked += at => { if (markers.At(at) is { } id) Send(new SetTarget(Us.Id, id)); };
        space.Pointed += direction => deck.Course(direction, Math.Max(deck.SpeedOrdered, 0.25));

        markers = new Markers(space, Session.World) { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(markers);
        markers.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        // Under the warnings and the conversation, which matter just as much with it open.
        map = new TacticalMap(Session.World);
        map.Chosen += id => Send(new SetTarget(Us.Id, id));
        map.Steered += direction => deck.Course(direction, Math.Max(deck.SpeedOrdered, 0.25));
        map.Plotted += points => Send(new SetRoute(Us.Id, points, Us.RouteSpeed));
        map.Followed += FollowCourse;
        map.Rode += place => Send(new RideCurrent(Us.Id, place));
        Place(map, 0, 0, 1, 1, 0, 0, 0, -Deck.Height - 14);

        callouts = Ui.Column(6);
        callouts.MouseFilter = Control.MouseFilterEnum.Ignore;
        Place(callouts, 0, 0, 0, 0, 10, 10, 390, 400);

        ending = Ui.Heading("", 34);
        ending.HorizontalAlignment = HorizontalAlignment.Center;
        Place(ending, 0, 0, 1, 0, 0, 120, 0, 170);

        alerts = Ui.Column(4);
        alerts.MouseFilter = Control.MouseFilterEnum.Ignore;
        Place(alerts, 0.5f, 0, 0.5f, 0, -230, 176, 230, 300);

        // A warning that stays until the danger is over.
        danger = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        danger.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Ui.Alarm, ContentMarginTop = 9, ContentMarginBottom = 9 });
        var warning = Ui.Strong("", Ui.Abyss, 22);
        warning.HorizontalAlignment = HorizontalAlignment.Center;
        danger.AddChild(warning);
        Place(danger, 0.5f, 0, 0.5f, 0, -260, 112, 260, 160);

        // How a charge or a crossing is going.
        passage = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        passage.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color("#a98be8"), ContentMarginTop = 7, ContentMarginBottom = 7 });
        var going = Ui.Strong("", Ui.Abyss, 18);
        going.HorizontalAlignment = HorizontalAlignment.Center;
        passage.AddChild(going);
        Place(passage, 0.5f, 0, 0.5f, 0, -260, 66, 260, 104);

        said.Clear();
        AddStations();
        Place(TimeBar(), 1, 0, 1, 0, -870, 10, -10, 52);
        Step(); // so that sensors have looked around once
        if (chosen is null && Sandbox.Problem is { } problem) Alert(problem);
    }

    /// <summary>The opening screen, over a quiet view of space. Naming a mission opens
    /// its briefing.</summary>
    private void ShowMissions(string? open = null)
    {
        chosen = null;
        Start();
        Ui.Clear(root);
        space.Portrait = (Cast.Player, new Vector3(-0.9f, 0.35f, -0.95f));
        root.AddChild(screen = new MissionScreen(open, (mission, packages, orders) =>
        {
            chosen = mission is null ? null : (mission, packages!, orders!);
            Callable.From(Start).CallDeferred();
        }));
        screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    /// <summary>What someone is saying, large and by itself, until it has been read;
    /// and once they are done, what the captain can say to it. Space goes on behind.</summary>
    private void ShowSpeech()
    {
        var mission = Session.World.Mission;
        var line = mission?.Speaking;
        var replies = line is null && mission is { Conversation: not null } ? mission.Replies : [];
        var now = line is not null ? line.Who + line.Text + mission!.SpeakingUntil : string.Join("|", replies.Select(r => r.Id));
        if (patience is not null && mission?.PatienceUntil is { } until) {
            // No one is hurried before they need to be.
            var left = (until - Session.World.Time) / World.TicksPerSecond;
            patience.Text = left > 25 ? "" : $"They are waiting for an answer: {Math.Max(0, left)} s";
        }
        if (now == spoken) return;
        spoken = now;
        patience = null;
        if (speech is not null) { root.RemoveChild(speech); speech.QueueFree(); speech = null; }
        if (line is null && replies.Count == 0 || lastSaid is null) return;
        var color = lastSaid.Alarm ? Ui.Alarm : Callouts.IsStranger(Session.World, lastSaid.Who) ? Ui.Twilight : Ui.Current;
        var content = Ui.Column(7, Ui.Voice(lastSaid.Who, lastSaid.Text, color, line is null ? 17 : 21));
        content.MouseFilter = Control.MouseFilterEnum.Ignore;
        if (line is not null)
        {
            var next = Ui.Small("Enter: go on");
            next.HorizontalAlignment = HorizontalAlignment.Right;
            content.AddChild(next);
        }
        else
        {
            for (var i = 0; i < replies.Count; i++)
            {
                var id = replies[i].Id;
                content.AddChild(new Tile(replies[i].Words, Ui.Ink, () => Send(new Say(Us.Id, id)), $"{i + 1}", 40));
            }
            if (mission!.Advisers.Count > 0)
            {
                var ask = Ui.Row(6, Ui.Inline(Ui.Small("Ask")));
                foreach (var who in mission.Advisers) ask.AddChild(new Tile(who.ToUpperInvariant(), Ui.Current, () => Send(new Ask(Us.Id, who)), height: 28));
                content.AddChild(ask);
            }
            if (mission.PatienceUntil is not null) content.AddChild(patience = Ui.Small("", Ui.Twilight));
        }
        speech = Ui.Panel(content, color, 0.86f);
        speech.MouseFilter = Control.MouseFilterEnum.Ignore;
        speech.GrowVertical = Control.GrowDirection.Begin;
        Place(speech, 0, 1, 1, 1, 410, -Deck.Height - 22, -574, -Deck.Height - 22);
    }

    /// <summary>An officer's objection, and the captain's two answers to it.</summary>
    private void ShowHold()
    {
        var id = Session.World.Mission?.Hold;
        if (id == held) return;
        held = id;
        if (hold is not null) { root.RemoveChild(hold); hold.QueueFree(); hold = null; }
        if (id is null) return;
        var asked = Session.World.Mission!.Mission.Holds!.First(h => h.Id == id);
        var answers = Ui.Row(10, new Tile(asked.Respect.ToUpperInvariant(), Ui.Current, () => Send(new AnswerHold(Us.Id, false)), height: 46), new Tile(asked.Override.ToUpperInvariant(), Ui.Alarm, () => Send(new AnswerHold(Us.Id, true)), height: 46));
        hold = Ui.Panel(Ui.Column(12, Ui.Voice(asked.Who, asked.Text, Ui.Alarm, 18), answers), Ui.Alarm);
        Place(hold, 0, 0, 1, 0, 410, 210, -574, 210);
    }

    /// <summary>How the mission ended, with space still going by behind it.</summary>
    private void ShowOutcome()
    {
        if (outcome is not null || Session.World.Mission is not { Ending: { } id } mission) return;
        var lines = Ui.Column(12, Ui.Heading(mission.Mission.Endings.First(e => e.Id == id).Title, 40));
        foreach (var line in mission.Outcome) lines.AddChild(Ui.Column(2, Ui.Section(line.Who), Ui.Text(line.Text, size: 17)));
        lines.AddChild(Ui.Row(10,
            new Tile("STAY HERE", Ui.Twilight, () => outcome!.Visible = false, height: 44),
            new Tile("PLAY AGAIN", Ui.Current, () => Callable.From(Start).CallDeferred(), height: 44),
            new Tile("ALL MISSIONS", Ui.Current, () => Callable.From(() => ShowMissions()).CallDeferred(), height: 44)));
        outcome = Ui.Panel(lines, Ui.Line, 0.88f);
        if (drawers.Shown != "") drawers.Toggle(drawers.Shown);
        Place(outcome, 0.5f, 0, 0.5f, 0, -340, 90, 340, 90);
    }

    /// <summary>The deck and drawers of the ship the player commands.</summary>
    private void AddStations()
    {
        drawers = new Drawers(Session, Send, () => Callable.From(Start).CallDeferred(), id => Callable.From(() => TakeCommand(id)).CallDeferred());
        Place(drawers, 0, 0, 1, 1, 10, 66, -10, -Deck.Height - 20);
        deck = new Deck(Session, Send, space, drawers, NextTarget);
        Place(deck, 0, 1, 1, 1, 10, -Deck.Height - 10, -10, -10);
        foreach (var (time, who, text, color) in said) drawers.AddToLog(time, who, text, color);
    }

    /// <summary>Moves the player to another ship on their side. The one they leave
    /// follows it.</summary>
    private void TakeCommand(string id)
    {
        var old = Us.Id;
        Send(new SetOrder(id, null));
        if (!Us.Destroyed) Send(new SetOrder(old, new Order(OrderKind.Approach, id, 3000)));
        Session.Send(new TakeCommand(id));
        Cast.Player = id;
        foreach (var station in new Control[] { drawers, deck }) { root.RemoveChild(station); station.QueueFree(); }
        AddStations();
        Refresh();
    }

    /// <summary>True once the enemy has taken the ship the player commands.</summary>
    private bool Taken => Us.Faction != Cast.Side;

    private Control TimeBar()
    {
        var color = new Color("#8fb4e8");
        state = Ui.Inline(Ui.Small("", Ui.Ink));
        state.CustomMinimumSize = new(104, 0);
        var row = Ui.Row(5, state);
        pause = new Tile("PAUSE", color, TogglePause, "Spc", 34);
        row.AddChild(pause);
        row.AddChild(new Tile("SLOWER", color, () => ChangePace(-1), "-", 34));
        row.AddChild(new Tile("FASTER", color, () => ChangePace(1), "=", 34));
        mapTile = new Tile("MAP", color, ToggleMap, "Tab", 34);
        row.AddChild(mapTile);
        camera = new Tile("", color, NextCamera, "C", 34) { AccessibilityName = "CAMERA" };
        row.AddChild(camera);
        sound = new Tile("SOUND", color, () => { Sounds.NextLevel(); Refresh(); }, "/", 34);
        row.AddChild(sound);
        row.AddChild(new Tile("MISSIONS", color, () => Callable.From(() => ShowMissions()).CallDeferred(), height: 34));
        row.AddChild(new Tile("RESTART", color, () => Callable.From(Start).CallDeferred(), height: 34));
        return row;
    }

    public override void _Process(double delta)
    {
        if (screen is not null)
        {
            // Behind the opening screen the ship only turns slowly.
            var (id, from) = space.Portrait!.Value;
            space.Portrait = (id, from.Rotated(Vector3.Up, (float)delta * 0.03f));
            space.Draw(1, (float)delta, 1);
            return;
        }
        if (!Paused)
        {
            // If the computer falls behind, time slows down rather than skipping.
            untilStep = Math.Min(untilStep + delta * Paces[pace], World.Step * 40);
            for (; untilStep >= World.Step; untilStep -= World.Step) Step();
        }
        space.Draw((float)(untilStep / World.Step), (float)delta, Paused ? 0 : Paces[pace]);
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
        if (command is IShipCommand && Taken) return; // no one is listening
        Session.Send(command);
        ShowEvents();
        untilRefresh = 0;
    }

    private void Refresh()
    {
        var w = Session.World;
        state.Text = $"{(int)w.Seconds / 60:00}:{(int)w.Seconds % 60:00}  {(Paused ? "paused" : $"×{Paces[pace]}")}";
        pause.Show(Paused, true, Paused ? "RESUME" : "PAUSE");
        camera.Show(space.Tracking, true, space.Tracking ? "LOCKED ON" : space.Mode == CameraMode.Tactical ? "TACTICAL" : "CHASE");
        mapTile.Show(map.Visible);
        sound.Show(Sounds.Level == "SOUND", true, Sounds.Level);
        var ahead = Us.Destroyed ? null : Collisions.Ahead(w, Us);
        danger.Visible = ahead is not null;
        if (ahead is { } threat)
        {
            var rammed = threat.What is Ship { Maneuver.Kind: ManeuverKind.Ram } rammer && rammer.Maneuver.Target == Us.Id;
            danger.GetChild<Label>(0).Text = $"{(rammed ? "THEY ARE RAMMING US" : Us.Maneuver.Kind == ManeuverKind.Ram ? "BRACE FOR IMPACT" : "COLLISION AHEAD")}  ·  {Math.Ceiling(threat.Seconds):0} s";
            danger.Modulate = Colors.White with { A = w.Time / 5 % 2 == 0 ? 1 : 0.7f };
        }
        passage.Visible = Us.Charge > 0 || Us.Crossing is not null;
        passage.GetChild<Label>(0).Text = Us.Crossing is { } on ? $"RIDING THE CURRENT  ·  {Math.Ceiling(on.Seconds * (1 - on.Done)):0} s"
            : $"CHARGING TO RIDE A CURRENT  ·  {Us.Charge * 100:0}%";
        sounds.Keep(Us, Paused, ahead is not null);
        deck.Refresh();
        drawers.Refresh();
        space.Track();
        ending.Text = w.Mission?.Ending is null ? Outcome(w) : "";
        ShowSpeech();
        ShowHold();
        if (speech is not null) speech.Visible = hold is null; // one question at a time
        ShowOutcome();
    }

    private string Outcome(World w)
    {
        var us = Us.Spec.Name;
        if (Us.Destroyed) return $"The {us} is lost";
        if (Taken) return $"The {us} has been taken";
        if (Us.Surrendered) return $"The {us} has surrendered";
        if (w.Ships.FirstOrDefault(s => s.Id != Us.Id) is not { } other) return "";
        var them = other.Spec.Name;
        return other.Captor == Us.Id ? $"The {them} is ours" : other.Faction == Us.Faction ? "" : other.Destroyed ? $"The {them} is lost" : other.Surrendered ? $"The {them} has surrendered"
            : w.Events.Any(e => e.Kind == EventKind.Escaped && e.Ship == other.Id) && !Us.Sees(other.Id) ? $"The {them} got away" : "";
    }

    private void ShowEvents()
    {
        var w = Session.World;
        for (; eventsShown < w.Events.Count; eventsShown++)
        {
            var e = w.Events[eventsShown];
            sounds.Hear(w, e, Us);
            if (Callouts.For(w, e) is not var (who, text, color)) continue;
            var seconds = e.Tick / World.TicksPerSecond;
            said.Add(($"{seconds / 60:00}:{seconds % 60:00}", who, text, color));
            drawers.AddToLog(said[^1].Time, who, text, color);
            if (color == Ui.Alarm && e.Ship == Cast.Player) Alert(text);
            if (e.Kind == EventKind.Said) lastSaid = new Line(e.Other!, e.Detail!, e.Amount > 0);
            if (e.Kind == EventKind.Said && w.Mission!.Ending is null) pace = 0; // no one can read at eight times the speed
            if (e.Kind is EventKind.HoldRaised or EventKind.Said) continue; // it has a panel of its own
            var line = Ui.Panel(Ui.Voice(who, text, color, 14), opacity: 0.55f);
            line.MouseFilter = Control.MouseFilterEnum.Ignore;
            callouts.AddChild(line);
            if (callouts.GetChildCount() > 5) { var old = callouts.GetChild(0); callouts.RemoveChild(old); old.QueueFree(); }
            var fade = line.CreateTween();
            fade.TweenInterval(6 + text.Length / 16.0); // time enough to read it
            fade.TweenProperty(line, "modulate:a", 0.0, 2);
            fade.TweenCallback(Callable.From(line.QueueFree));
        }
    }

    /// <summary>A loss of our own, shown large in the middle of the view.</summary>
    private void Alert(string text)
    {
        // The same news twice is still one alert.
        foreach (var shown in alerts.GetChildren().OfType<Control>())
            if (shown.GetChild<Label>(0).Text == text.ToUpperInvariant()) { alerts.RemoveChild(shown); shown.QueueFree(); }
        var line = Ui.Strong(text.ToUpperInvariant(), Ui.Ink, 17);
        line.HorizontalAlignment = HorizontalAlignment.Center;
        var box = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Ui.Alarm with { A = 0.72f }, ContentMarginTop = 5, ContentMarginBottom = 5 });
        box.AddChild(line);
        alerts.AddChild(box);
        if (alerts.GetChildCount() > 3) { var old = alerts.GetChild(0); alerts.RemoveChild(old); old.QueueFree(); }
        var fade = box.CreateTween();
        fade.TweenInterval(4);
        fade.TweenProperty(box, "modulate:a", 0.0, 1);
        fade.TweenCallback(Callable.From(box.QueueFree));
    }

    // ---- Input ----

    public override void _Input(InputEvent e)
    {
        if (screen is not null || e is not InputEventKey { Echo: false } key) return;
        if (key.Pressed && Shortcut(key.PhysicalKeycode, key.ShiftPressed))
        {
            GetViewport().SetInputAsHandled(); // or it would also press the focused button
            return;
        }
        FlyByHand(key);
    }

    private bool Shortcut(Key key, bool shift)
    {
        // While the captain has something to say, the number keys say it.
        if (key is >= Key.Key1 and <= Key.Key9 && speech is not null && hold is null && Session.World.Mission is { SomeoneSpeaks: false, Replies: { Count: > 0 } replies })
        {
            var number = (int)(key - Key.Key1);
            if (number < replies.Count) Send(new Say(Us.Id, replies[number].Id));
            return true;
        }
        switch (key)
        {
            case Key.Space: TogglePause(); return true;
            case Key.Equal: ChangePace(1); return true;
            case Key.Minus: ChangePace(-1); return true;
            case Key.Enter or Key.KpEnter when Session.World.Mission?.Speaking is not null: Send(new Continue(Us.Id)); return true;
            case Key.Tab when shift: NextTarget(); return true;
            case Key.Tab: ToggleMap(); return true;
            case Key.Escape when map.Visible: if (!map.StopChoosing()) ToggleMap(); return true;
            case Key.Key7: FollowCourse(); return true;
            case Key.Key8: if (!map.Visible) ToggleMap(); map.ToggleRiding(); return true;
            case Key.C: NextCamera(); return true;
            case Key.G: deck.ToggleShields(); return true;
            case Key.B: deck.ToggleFire(WeaponType.Beam); return true;
            case Key.N: deck.ToggleFire(WeaponType.Pulse); return true;
            case Key.M: deck.ToggleFire(WeaponType.Torpedo); return true;
            case Key.X: Send(new Launch(Us.Id)); return true;
            case Key.Z: deck.ToggleFire(WeaponType.Tractor); return true;
            case Key.Key1: deck.Do(Drill.HardTurn); return true;
            case Key.Key2: deck.Do(Drill.ReinforceShield); return true;
            case Key.Key3: deck.Do(Drill.Overload); return true;
            case Key.Key4: Send(new Board(Us.Id)); return true;
            case Key.Key5: deck.ToggleBeams(); return true;
            case Key.Key6: deck.Ram(); return true;
            case Key.Slash: Sounds.NextLevel(); Refresh(); return true;
            case Key.T: Send(new Scan(Us.Id, Us.Target ?? "")); return true;
            case Key.R: ChangeSpeed(0.1); return true;
            case Key.F: ChangeSpeed(-0.1); return true;
            case Key.K: deck.Maneuver(ManeuverKind.Skirmish); return true;
            case Key.I: deck.Maneuver(ManeuverKind.Intercept); return true;
            case Key.O: deck.Maneuver(ManeuverKind.Orbit); return true;
            case Key.L: deck.Maneuver(ManeuverKind.KeepDistance); return true;
            case Key.V: deck.Maneuver(ManeuverKind.Evade); return true;
            case Key.H: deck.Maneuver(ManeuverKind.FullStop); return true;
            case Key.Y: drawers.Toggle("HAIL"); return true;
            case Key.U: drawers.Toggle("REPAIRS"); return true;
            case Key.J: drawers.Toggle("FINDINGS"); return true;
            case Key.P: drawers.Toggle("LOG"); return true;
            case Key.Key0: drawers.Toggle(Session.World.Mission is null ? "PRACTICE" : "MISSION"); return true;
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
        var speed = deck.SpeedOrdered;
        handTurn = turn;
        Send(new TakeHelm(Us.Id, turn.X, turn.Y, turn.Z, speed));

        double Held(Key k) => (k == key.PhysicalKeycode ? key.Pressed : Input.IsPhysicalKeyPressed(k)) ? 1 : 0;
    }

    private void ChangeSpeed(double change)
    {
        var speed = Math.Clamp(Math.Round(deck.SpeedOrdered + change, 1), 0, 1);
        var m = Us.Maneuver;
        if (m.Kind == ManeuverKind.Route) Send(new SetRoute(Us.Id, Us.Route, speed));
        else Send(m.Kind == ManeuverKind.Course ? new SetCourse(Us.Id, m.Heading, speed) : new TakeHelm(Us.Id, handTurn.X, handTurn.Y, handTurn.Z, speed));
    }

    private void NextTarget()
    {
        var ids = Us.Contacts.Where(c => c.InRange).Select(c => c.Id).ToList();
        if (ids.Count > 0) Send(new SetTarget(Us.Id, ids[(ids.IndexOf(Us.Target ?? "") + 1) % ids.Count]));
    }

    private void NextCamera()
    {
        space.SetMode((CameraMode)(((int)space.Mode + 1) % 3));
        untilRefresh = 0;
    }

    /// <summary>Takes up the plotted course, or stops if the ship is on it.</summary>
    private void FollowCourse() =>
        Send(new SetManeuver(Us.Id, Us.Maneuver.Kind == ManeuverKind.Route ? ManeuverKind.FullStop : ManeuverKind.Route));

    private void ToggleMap()
    {
        map.Toggle();
        markers.Visible = !map.Visible;
        untilRefresh = 0;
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
