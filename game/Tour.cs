// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>
/// An automatic player for checking the game. It clicks the real buttons and
/// presses the real keys, so it only succeeds if a person could do the same.
///
///   godot --path game -- --tour=stations --shots=/some/folder
///
/// It ends with exit code 0 if every step worked.
/// </summary>
public partial class Tour : Node
{
    // "press:X" clicks a tile, "set:X=N" presses a scale at N, "steer:N" presses the
    // compass at a bearing, "watch:N" plays N seconds as a person would see them
    // and notes whether the target stayed in view, "key:K" presses a key, "hold:K" holds it for a second, "run:N" lets N
    // seconds pass at once, "real:N" waits N real seconds, "see:X" saves a
    // picture, and "check:X" is one of the checks below.
    private static readonly Dictionary<string, string[]> Routes = new()
    {
        ["stations"] =
        [
            "see:start", "real:3", "check:time moved", "key:Space", "real:1", "check:paused", "key:Space",
            "set:SPEED=100", "run:12", "check:at speed", "steer:60", "run:12", "check:turned", "set:CLIMB=30", "run:6", "check:climbing", "set:CLIMB=0",
            "press:NEXT", "check:has target", "see:locked", "press:INTERCEPT", "run:5", "check:intercepting", "key:G", "check:shields up",
            "set:SHLD=125", "check:shield power", "press:SCAN", "run:12", "check:scanned", "press:Aim: ENGINES", "check:aiming", "see:scanned",
            "press:HAIL", "press:GREET", "press:ASK ABOUT THE WRECK", "press:OFFER TERMS", "run:4", "see:hail", "press:REPAIRS", "press:Repair Bridge", "see:repairs",
            "press:FINDINGS", "see:findings", "press:LOG", "see:log", "press:LOG", "press:CAMERA", "real:1", "see:chase", "press:CAMERA", "see:tactical",
            "hold:A", "check:by hand", "press:PRACTICE", "press:HOLD STILL", "press:LET US TOW THEM", "press:TRACTOR", "run:2", "check:towed", "see:practice", "press:Fly gilded-oath", "real:0.5", "check:flying the other", "press:PRACTICE", "press:Face meridian", "real:0.5", "check:swapped",
        ],
        ["battle"] =
        [
            "press:NEXT", "press:SKIRMISH", "press:SHIELDS", "press:BEAMS", "press:TORPEDOES", "until:fight", "see:beams", "press:FASTER", "watch:45", "check:kept in view", "press:SLOWER",
            "see:battle", "until:gun lost", "see:gun-lost", "run:1", "until:gun back", "see:gun-back", "until:over", "see:over", "press:RESTART", "check:restarted",
        ],
        ["shield"] =
        [
            "press:SHIELDS", "portrait:player -0.55,0.35,-1.2", "real:0.05", "see:raising", "real:2", "see:idle", "portrait:",
            "press:NEXT", "press:INTERCEPT", "press:TORPEDOES", "until:shield struck", "portrait:other -0.6,0.3,-1.1", "real:0.05", "see:struck", "real:0.05", "see:ring", "real:0.15", "see:spread", "portrait:",
            "press:BEAMS", "until:fight", "portrait:other -0.6,0.3,-1.1", "real:0.6", "see:beam", "portrait:player -0.35,0.35,-1.3", "real:0.5", "see:ours", "real:0.4", "see:ours-later",
            "until:shield down", "real:0.1", "see:collapse", "portrait:", "real:0.5", "see:deck",
        ],
        ["portraits"] =
        [
            "portrait:player -0.55,0.28,-0.75", "see:meridian-bow", "portrait:player 0.6,0.35,0.85", "see:meridian-stern",
            "portrait:other -0.6,0.25,-0.8", "see:oath-bow", "portrait:other 0.75,0.3,0.6", "see:oath-side", "portrait:", "see:scene",
            "press:NEXT", "press:SKIRMISH", "press:SHIELDS", "press:BEAMS", "press:TORPEDOES", "until:section", "real:0.3", "portrait:other -0.7,0.3,-0.75", "see:oath-damaged",
            "portrait:player -0.6,0.3,-0.8", "see:meridian-damaged", "portrait:", "until:destroyed", "portrait:lost 1.1,0.5,1.1", "real:0.7", "see:blast", "real:2.0", "see:apart", "real:4", "see:adrift",
        ],
        ["converted"] =
        [
            "portrait:player -0.55,0.35,-0.7", "see:bow", "portrait:player 0.55,0.45,0.75", "see:stern", "portrait:player 0.05,-0.6,-0.65", "see:below", "portrait:",
            "press:NEXT", "press:SKIRMISH", "press:SHIELDS", "press:BEAMS", "press:TORPEDOES", "press:Aim: WHOLE SHIP", "until:fight", "see:fight", "until:hurt", "portrait:player -0.6,0.4,-0.6", "real:0.4", "see:hurt", "portrait:", "until:over",
        ],
        // Run with --their-crew=60, so that the ship can be taken.
        ["boarding"] =
        [
            "press:NEXT", "press:SKIRMISH", "press:SHIELDS", "press:BEAMS", "press:TORPEDOES",
            "press:TRACTOR", "until:held", "real:0.2", "see:tractor", "portrait:other -1.2,0.7,-1.6", "see:cone", "portrait:",
            "until:open", "press:SEND TEAM", "real:0.9", "see:pods", "press:BEAM SETTING", "until:fight", "real:0.3", "see:disabling", "press:BEAM SETTING", "until:fight", "real:0.3", "see:at-crew", "press:BEAM SETTING",
            "until:captured", "see:captured", "target:other", "press:HAIL", "see:orders", "press:TAKE COMMAND", "real:0.5", "check:in command", "steer:90", "run:15", "see:prize",
        ],
        // These start on the opening screen.
        ["mission"] =
        [
            "see:missions", "press:BROKEN.JSON HAS MISTAKES", "see:mistakes", "press:THE LONG TOW", "see:tow-briefing", "press:FIRST LIGHT", "press:RAISE SHIELDS FIRST", "see:briefing", "press:HAIL FIRST", "press:BEGIN", "real:0.5",
            "run:3", "real:0.4", "see:speech", "reply:a-ask", "real:0.4", "until:replies", "real:0.4", "see:approach", "press:ILSK", "run:1", "real:0.4", "see:counsel", "reply:a-fast", "target:wreck", "press:INTERCEPT", "until:near wreck", "press:SCAN", "until:trigger found-wreck", "press:MISSION", "order:sweep",
            "until:trigger swept", "target:recorder", "press:INTERCEPT", "until:near recorder", "real:0.4", "see:recorder", "press:SCAN", "order:entries", "until:trigger read-recorder", "reply:f-welcome", "until:replies", "real:0.4", "see:hask", "reply:f-knew", "reply:f-discreet",
            "until:trigger light", "order:listen", "until:trigger at-the-wreck", "target:oath", "press:HAIL", "until:quiet", "press:SPEAK WITH HASK", "until:replies", "real:0.4", "see:channel", "reply:h-show", "until:replies", "press:BEAMS", "run:1", "see:hold", "press:RESPECT THE HOLD",
            "reply:h-terms", "until:replies", "real:0.4", "see:terms", "reply:seal", "until:mission over", "real:0.5", "see:ending", "press:PLAY AGAIN", "real:0.5", "check:restarted", "press:MISSIONS", "real:0.5", "press:PRACTICE RANGE", "press:BEGIN", "real:0.5", "press:PRACTICE",
        ],
        ["mission-fight"] =
        [
            "press:FIRST LIGHT", "press:BEGIN", "real:0.5", "reply:a-hold", "reply:f-law", "reply:f-stand", "until:trigger met", "target:oath", "press:SHIELDS", "press:SKIRMISH", "press:BEAMS", "run:1", "press:OVERRIDE IT. FIRE.", "press:TORPEDOES", "until:trigger fight", "run:40", "real:0.5", "see:fight", "until:mission over", "real:0.5", "see:ending", "press:STAY HERE",
        ],
        ["engines"] =
        [
            "press:NEXT", "press:INTERCEPT", "run:12", "see:chase", "portrait:player 0.45,0.35,0.95", "see:stern", "portrait:player 0.9,0.2,0.4", "see:side", "portrait:player 0,0.05,1.1", "see:astern",
        ],
        ["ships"] = ["portrait:player -0.62,0.42,-0.75", "see:player-bow", "portrait:player 0.6,0.4,0.8", "see:player-stern", "portrait:other -0.62,0.42,-0.75", "see:other-bow", "portrait:other 0.6,0.4,0.8", "see:other-stern"],
        ["shape"] =
        [
            "portrait:player -0.62,0.42,-0.75", "see:bow", "portrait:player 0.6,0.4,0.8", "see:stern", "portrait:player 0,1.15,0.01", "see:top", "portrait:player -1.05,0.06,0", "see:side",
            "portrait:player 0.5,-0.55,-0.7", "see:below", "portrait:player -0.16,0.16,-0.5", "see:near",
        ],
        ["map"] =
        [
            "key:Tab", "check:map open", "see:map", "map-turn:120,-40", "see:turned", "press:MAP VIEW", "see:above", "map:orr", "check:moon chosen", "map:other", "check:has target", "see:chosen", "map-steer:90", "run:14", "check:eastward", "check:level", "see:under-way",
            "map-steer:other", "run:10", "check:toward them", "key:Tab", "check:map closed", "key:Shift+Tab", "check:other target", "press:MAP", "check:map open", "key:Escape", "check:map closed", "see:closed",
        ],
        ["course"] =
        [
            "press:PRACTICE", "press:HOLD STILL", "press:PRACTICE", "run:1", "key:Tab", "press:PLOT COURSE", "map-at:12,-6", "map-at:22,-16", "map-at:8,-24", "check:three points", "see:plotted",
            "map-drag:2 40,10", "check:moved level", "map-drag:Shift+2 0,-60", "check:raised", "map-remove:3", "check:two points", "key:Escape", "check:map open", "map-turn:-150,-60", "see:raised",
            "press:FOLLOW COURSE", "check:following", "run:12", "set:SPEED=50", "check:half speed", "check:following", "see:following", "key:Key7", "check:stopped", "key:Key7", "check:following", "set:SPEED=100",
            "until:course done", "run:8", "check:stopped", "see:done", "map-at:Shift+5,5", "check:one point", "press:CLEAR", "check:no points", "map-zoom:3", "map-move:80,20", "see:moved", "key:Tab", "check:map closed",
        ],
        ["ride"] =
        [
            "press:NEXT", "key:Key8", "check:map open", "map-look:derelict", "see:choosing", "map-look:wreck", "see:not-there", "map:derelict", "check:riding", "real:2", "key:Tab", "until:charging", "real:1", "see:charging",
            "until:departed", "real:1", "see:crossing", "until:arrived", "real:0.1", "see:arrived", "run:30", "check:at the derelict", "see:derelict",
            "key:Tab", "press:PLOT COURSE", "map-at:6,-6", "map-zoom:-14", "map-at:60,-30", "see:mixed", "map-toggle:2", "check:a leg to ride", "see:mixed",
        ],
        ["rocks"] =
        [
            "press:PRACTICE", "press:HOLD STILL", "press:SEND A FRAGMENT", "press:PRACTICE", "run:1", "target:fragment", "check:on course", "key:Tab", "real:0.3", "see:map", "key:Tab", "press:INTERCEPT", "until:beside it", "press:SCAN", "until:rock scanned", "real:0.5", "see:scanned",
            "press:TRACTOR", "real:1", "run:20", "real:0.3", "see:towing", "key:C", "real:0.6", "see:beam", "key:C", "key:C", "press:TRACTOR", "press:SHIELDS", "run:2", "press:RAM", "until:deflected", "real:0.15", "see:deflected", "check:pushed aside",
            "press:INTERCEPT", "press:BEAMS", "press:TORPEDOES", "until:broken", "real:0.25", "see:breaking", "real:3", "see:pieces",
        ],
        ["speed"] = ["press:NEXT", "press:NEXT", "press:ORBIT", "run:20", "watch:8", "see:moon"],
        ["torpedo"] =
        [
            "press:NEXT", "run:8", "press:INTERCEPT", "until:tube bears", "press:LAUNCH SALVO", "real:0.5", "portrait:player 0.55,0.22,0.5", "see:launch", "portrait:torpedo 0.42,0.20,-0.38", "real:1", "see:dart", "portrait:", "see:trails", "real:3", "see:hit",
        ],
        ["ram"] =
        [
            "press:NEXT", "press:SCAN", "press:PRACTICE", "press:HOLD STILL", "press:PRACTICE", "run:9", "press:FINDINGS", "see:odds", "press:FINDINGS", "press:RAM", "until:danger", "real:0.4", "see:warning", "until:collided", "real:0.12", "see:impact", "real:0.5", "see:after", "check:harmed",
        ],
        ["explosion"] =
        [
            "press:NEXT", "press:PRACTICE", "press:HOLD STILL", "press:PRACTICE", "press:INTERCEPT", "press:BEAMS", "press:TORPEDOES", "until:struck", "real:0.2", "see:hit", "press:FASTER", "press:FASTER", "until:over", "press:SLOWER", "press:SLOWER", "portrait:player -1.4,0.5,-2.4",
            "real:0.5", "see:burning", "real:0.6", "see:flash", "real:0.3", "see:blast", "real:0.7", "see:rolling", "real:1.2", "see:smoke", "real:2", "see:wreckage",
        ],
        ["firing"] =
        [
            "press:NEXT", "press:SKIRMISH", "press:SHIELDS", "press:BEAMS", "until:fight", "portrait:player -0.35,0.4,-0.75", "real:0.35", "see:bow", "until:fight", "real:0.2", "see:bow-again", "portrait:player 0.7,0.5,0.35", "until:fight", "real:0.15", "see:side", "until:struck", "portrait:other -0.5,0.3,-0.8", "real:0.1", "see:theirs",
        ],
        ["orbit"] =
        [
            "press:NEXT", "press:NEXT", "press:NEXT", "press:SCAN", "run:10", "check:scanned", "press:FINDINGS", "see:wreck", "press:FINDINGS",
            "press:NEXT", "press:NEXT", "press:ORBIT", "run:100", "see:orbit",
        ],
    };

    private readonly Main main;
    private readonly string name;
    private readonly string? shots;
    private int pictures, timeBefore;
    private double inView;
    private string? targetBefore;
    private Vec3 pointBefore;
    private int pointsMoved;

    private Tour(Main main, string name, string? shots) => (this.main, this.name, this.shots) = (main, name, shots);

    private World World => main.Session.World;
    private Ship Us => World.FindShip(Cast.Player)!;
    private Ship Them => World.FindShip(Sandbox.Other) ?? World.Ships.First(s => s != Us);

    /// <summary>Most tours are of the practice range. Those of missions start on the
    /// opening screen, as the game does.</summary>
    public static bool StartsInPractice => OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--tour=") && !a.StartsWith("--tour=mission"));

    public static void StartIfAsked(Main main)
    {
        var arguments = OS.GetCmdlineUserArgs();
        if (Value("--tour=") is { } name) main.AddChild(new Tour(main, name, Value("--shots=")));

        string? Value(string key) => arguments.FirstOrDefault(a => a.StartsWith(key))?[key.Length..];
    }

    public override async void _Ready()
    {
        var step = "";
        try
        {
            foreach (var next in Routes[name])
            {
                step = next;
                await Seconds(0.15); // the deck refreshes ten times a second
                var (verb, what) = (step[..step.IndexOf(':')], step[(step.IndexOf(':') + 1)..]);
                switch (verb)
                {
                    case "press": await Press(what); break;
                    case "reply": // waits for the chance, then presses the reply's own tile
                        if (!Run(1200, () => World.Mission!.Replies.Any(r => r.Id == what))) throw new InvalidOperationException($"it could never be said. {State()}");
                        await Seconds(0.3);
                        await Press(World.Mission!.Replies.First(r => r.Id == what).Words);
                        break;
                    case "order":
                        if (!Run(1200, () => !World.Mission!.Talking && World.Topics.Any(t => t.Id == what))) throw new InvalidOperationException($"it could never be ordered. {State()}");
                        await Seconds(0.3);
                        await Press(World.Topics.First(t => t.Id == what).Words.ToUpperInvariant());
                        break;
                    case "set": Set(what.Split('=')[0], double.Parse(what.Split('=')[1])); break;
                    case "map-at":
                    {
                        // Clicks the map at a place so many kilometers east and south of us.
                        var firm = what.StartsWith("Shift+");
                        var km = Numbers(firm ? what[6..] : what);
                        Click(OnMap(main.Map.PlaceOf(Us.Position + new Vec3(km[0], 0, km[1]) * 1000)), shift: firm);
                        break;
                    }
                    case "map-drag":
                    {
                        var firm = what.StartsWith("Shift+");
                        var words = (firm ? what[6..] : what).Split(' ');
                        (pointBefore, pointsMoved) = (Us.Route[int.Parse(words[0]) - 1].At, int.Parse(words[0]) - 1);
                        await Drag(main.Map.PlaceOf(pointBefore), Numbers(words[1]), MouseButton.Left, firm);
                        break;
                    }
                    case "map-turn": await Drag(new Vector2(500, 420), Numbers(what), MouseButton.Left); break;
                    case "map-move": await Drag(new Vector2(500, 420), Numbers(what), MouseButton.Right); break;
                    case "map-zoom":
                        for (var i = 0; i < Math.Abs(int.Parse(what)); i++) GetViewport().PushInput(new InputEventMouseButton { Position = OnMap(main.Map.Size / 2), GlobalPosition = OnMap(main.Map.Size / 2), ButtonIndex = what[0] == '-' ? MouseButton.WheelDown : MouseButton.WheelUp, Pressed = true }, true);
                        break;
                    case "map-toggle": Click(OnMap(main.Map.PlaceOf(Us.Route[int.Parse(what) - 1].At))); break;
                    case "map-look":
                    {
                        var over = OnMap(main.Map.PlaceOf(World.Find(what)!.Position));
                        Input.WarpMouse(over);
                        GetViewport().PushInput(new InputEventMouseMotion { Position = over, GlobalPosition = over }, true);
                        break;
                    }
                    case "map-remove": Click(OnMap(main.Map.PlaceOf(Us.Route[int.Parse(what) - 1].At)), MouseButton.Right); break;
                    case "steer": Steer(float.Parse(what)); break;
                    case "watch": await Watch(double.Parse(what)); break;
                    case "portrait":
                        main.DeckHidden = what != "";
                        main.Space.Portrait = null;
                        if (what == "") break;
                        var way = what.Split(' ')[1].Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                        var sitter = what.Split(' ')[0];
                        if (sitter == "lost") sitter = Us.Destroyed ? Us.Id : Them.Id;
                        main.Space.Portrait = (sitter, new Vector3(way[0], way[1], way[2]));
                        break;
                    case "target": main.Send(new SetTarget(Us.Id, what)); break;
                    case "key":
                        var shift = what.StartsWith("Shift+");
                        var pressed = Enum.Parse<Key>(shift ? what[6..] : what);
                        targetBefore = Us.Target;
                        SendKey(pressed, true, shift);
                        SendKey(pressed, false, shift);
                        break;
                    case "map" or "map-steer":
                        // Clicks a contact on the map, or empty space at a bearing.
                        var spot = float.TryParse(what, out var way2) ? main.Map.PlaceOf(Us.Position) + Vector2.Up.Rotated(Mathf.DegToRad(way2)) * 150 : main.Map.PlaceOf(World.Find(what)!.Position);
                        Click(main.Map.GetGlobalTransformWithCanvas() * spot, verb == "map" ? MouseButton.Left : MouseButton.Right);
                        break;
                    case "hold": SendKey(Enum.Parse<Key>(what), true); await Seconds(1); SendKey(Enum.Parse<Key>(what), false); break;
                    case "run": Run(double.Parse(what), () => false); break;
                    case "until": if (!Run(1200, () => Reached(what))) throw new InvalidOperationException($"it never happened. {State()}"); break;
                    case "real": timeBefore = World.Time; await Seconds(double.Parse(what)); break;
                    case "see": await See(what); break;
                    case "check": if (!Check(what)) throw new InvalidOperationException($"not so. {State()}"); break;
                }
            }
            foreach (var taken in World.Ships.Where(s => s.Captor is not null)) GD.Print($"Tour {name}: {taken.Id} was taken by {taken.Captor}");
            GD.Print($"Tour {name}: {Sounds.Played} sounds played");
            GD.Print($"Tour {name}: done, {World.Seconds:0} s simulated, {main.Session.Commands.Count} commands");
            var same = Session.Replay(main.Session.Commands).DescribeWorld() == main.Session.DescribeWorld();
            GD.Print($"Tour {name}: replay {(same ? "matches" : "DIFFERS")}");
            GetTree().Quit(same ? 0 : 1);
        }
        catch (Exception problem)
        {
            GD.PrintErr($"Tour {name} failed at \"{step}\": {problem.Message}");
            GetTree().Quit(1);
        }
    }

    private bool Check(string what) => what switch
    {
        "time moved" => World.Time - timeBefore is > 40 and < 75, // 3 seconds are 60 steps
        "paused" => World.Time == timeBefore,
        "at speed" => Us.Velocity.Length > 850,
        "turned" => Compass.Bearing(Us.Bow) is > 50 and < 70,
        "three points" => Us.Route.Count == 3 && Us.Route[0].At.DistanceTo(Us.Position + new Vec3(12000, 0, -6000)) < 200,
        "two points" => Us.Route.Count == 2,
        "one point" => Us.Route.Count == 1,
        "no points" => Us.Route.Count == 0,
        "moved level" => Us.Route[pointsMoved].At is var p && Math.Abs(p.Y - pointBefore.Y) < 1 && p.DistanceTo(pointBefore) > 1000,
        "raised" => Us.Route[pointsMoved].At is var p && p.Y > pointBefore.Y + 2000 && p.DistanceTo(pointBefore with { Y = p.Y }) < 1,
        "following" => Us.Maneuver.Kind == ManeuverKind.Route,
        "half speed" => Us.RouteSpeed == 0.5,
        "stopped" => Us.Maneuver.Kind == ManeuverKind.FullStop,
        "riding" => Us.Maneuver.Kind == ManeuverKind.Ride,
        "at the derelict" => Us.Sees("derelict") && Us.Position.DistanceTo(World.Find("derelict")!.Position) < 15000,
        "a leg to ride" => Us.Route.Count == 2 && !Us.Route[0].Ride && Us.Route[1].Ride,
        "on course" => World.Rocks.First(r => r.Id == "fragment") is var threat && Rocks.FateOf(World, threat) is { Strikes: true, Meets.Id: "orr" },
        "pushed aside" => World.Rocks.First(r => r.Id == "fragment").Velocity.DistanceTo(new(0, 0, -200)) > 5,
        "map open" => main.Map.Visible,
        "map closed" => !main.Map.Visible,
        "moon chosen" => Us.Target == "orr",
        "other target" => Us.Target != targetBefore,
        "eastward" => Compass.Bearing(Us.Bow) is > 80 and < 100,
        "level" => Math.Abs(Us.Bow.Y) < 0.05,
        "toward them" => Us.Bow.Dot((Them.Position - Us.Position).Direction(Vec3.Ahead)) > 0.95,
        "climbing" => Us.Bow.Y > 0.3,
        "has target" => Us.Target is not null,
        "intercepting" => Us.Maneuver.Kind == ManeuverKind.Intercept,
        "shields up" => Us.ShieldsRaised,
        "shield power" => Us.Power[PowerSystem.Shields] == 1.25,
        "aiming" => Us.TargetPart?.StartsWith("drive") == true,
        "scanned" => Us.Contacts.Any(c => c.Id == Us.Target && c.Scanned),
        "by hand" => Us.Maneuver.Kind == ManeuverKind.Helm && Us.Maneuver.Turn == Vec3.Zero,
        "kept in view" => inView > 0.97,
        "flying the other" => Us.Spec.Name == "Gilded Oath" && World.Seconds < 5,
        "swapped" => Us.Spec.Name == "Gilded Oath" && Them.Spec.Name == "Meridian",
        "in command" => Us.Id == Sandbox.Other && Us.Order is null && World.FindShip(Sandbox.Own) is var left && (left!.Destroyed || left.Order?.Kind == OrderKind.Approach),
        "towed" => Them.Held && Them.Order?.Kind == OrderKind.Hold,
        "harmed" => Us.Hull < Us.Spec.Hull * 0.5 && Them.Hull < Them.Spec.Hull,
        "restarted" => World.Seconds < 5 && !Us.Destroyed,
        _ => throw new ArgumentException($"unknown check {what}")
    };

    private bool Reached(string what) => what switch
    {
        _ when what.StartsWith("trigger ") => World.Mission!.Fired.ContainsKey(what[8..]),
        "replies" => World.Mission!.Replies.Count > 0,
        "quiet" => !World.Mission!.Talking,
        _ when what.StartsWith("near ") => World.Find(what[5..]) is { } thing && Sensors.Gap(Us, thing) < Sensors.ScanReach(Us, thing),
        "beside it" => World.Find("fragment") is { } it && Us.Position.DistanceTo(it.Position) < 5000,
        "rock scanned" => Us.Contacts.Any(c => c.Id == "fragment" && c.Scanned),
        "deflected" => World.Events.Any(e => e.Kind == EventKind.Deflected),
        "broken" => World.Events.Any(e => e.Kind == EventKind.Broken && e.Ship == "fragment"),
        "charging" => Us.Charge > 0.6,
        "departed" => Us.Crossing is not null,
        "arrived" => World.Events.Any(e => e.Kind == EventKind.Arrived && e.Ship == Us.Id),
        "course done" => World.Events.Any(e => e.Kind == EventKind.CourseDone),
        "mission over" => World.Mission!.Ending is not null,
        "fight" => Us.Weapons.Any(w => w.FiringAt is not null),
        "struck" => Them.Weapons.Any(w => w.FiringAt is not null),
        "danger" => Collisions.Ahead(World, Us) is { Seconds: < 4 },
        "collided" => World.Events.Any(e => e.Kind == EventKind.Collided && e.Ship == Us.Id),
        "open" => Crews.WhyNotBoard(World, Us) is null,
        "held" => Them.Held || Them.Captor is not null,
        "captured" => Them.Captor == Us.Id || Board(),
        "shield struck" => World.Events.Any(e => e.Kind == EventKind.ShieldHit && e.Ship == Them.Id),
        "shield down" => World.Events.Any(e => e.Kind == EventKind.ShieldDown && e.Ship == Us.Id),
        "destroyed" => Them.Destroyed || Us.Destroyed,
        "hurt" => Us.Hull < Us.Spec.Hull * 0.55 || Over,
        "tube bears" => Us.Weapons.Any(w => w.Spec.Type == WeaponType.Torpedo && World.StateOf(Us, w) == WeaponState.Ready),
        "section" => World.Events.Count(e => e.Kind == EventKind.SectionLost) >= 2 || Over,
        "gun lost" => Us.Weapons.Any(w => w.Destroyed) || Over,
        "gun back" => Us.Weapons.Any(w => w.Wrecked && w.Works) || Over,
        _ => Over
    };

    /// <summary>Sends another strike team whenever one can cross.</summary>
    private bool Board()
    {
        if (Crews.WhyNotBoard(World, Us) is null) main.Send(new Board(Us.Id));
        return false;
    }

    private string State() => string.Join("; ", World.Ships.Select(s => $"{s.Id}: hull {s.Hull:0}, {s.Maneuver.Kind}, {s.Velocity.Length:0} m/s, order {s.Order?.Kind}, target {s.Target}, "
        + $"firing {string.Join("+", s.Firing)}, weapons {string.Join("+", s.Weapons.Select(w => World.StateOf(s, w)))}, out {string.Join("+", s.Parts.Where(p => !p.Works).Select(p => p.Id))}"))
        + $"; at {World.Seconds:0} s";

    private bool Over => World.Events.Any(e => e.Kind == EventKind.Escaped) || Us.Destroyed || Them.Destroyed || Us.Surrendered || Them.Surrendered || World.Ships.Any(s => s.Captor is not null);

    /// <summary>Lets the game run by itself, checking every frame whether a
    /// person could see the target.</summary>
    private async Task Watch(double seconds)
    {
        int seen = 0, frames = 0;
        var started = (double)Time.GetTicksMsec();
        var until = World.Seconds + seconds;
        while (World.Seconds < until && !Over)
        {
            await Frames(1);
            if (main.Space.PlaceOf(Us.Target) is not { } at) continue;
            frames++;
            var camera = main.Space.Camera;
            var size = GetViewport().GetVisibleRect().Size;
            var point = camera.IsPositionBehind(at) ? new Vector2(-1, -1) : camera.UnprojectPosition(at);
            if (new Rect2(0, 0, size.X, size.Y - Deck.Height - 10).HasPoint(point)) seen++;
        }
        inView = frames == 0 ? 0 : (double)seen / frames;
        GD.Print($"Tour {name}: target in view {inView * 100:0}% of {frames} frames, {frames / (Time.GetTicksMsec() - started) * 1000:0} a second at {GetWindow().Size}");
    }

    private bool Run(double seconds, Func<bool> done)
    {
        for (var i = 0; i < seconds * World.TicksPerSecond; i++)
        {
            if (done()) return true;
            main.Step();
        }
        return done();
    }

    private async Task Press(string what)
    {
        var button = Visible<BaseButton>().FirstOrDefault(b => b.AccessibilityName == what)
            ?? throw new InvalidOperationException("there is no such tile");
        if (button.Disabled) throw new InvalidOperationException("the button is disabled");
        for (Node? n = button; n is not null; n = n.GetParent()) if (n is ScrollContainer scroll) scroll.EnsureControlVisible(button);
        await Frames(2);
        var pressed = false;
        button.Pressed += () => pressed = true;
        Click(button.GetGlobalTransformWithCanvas() * (button.Size / 2));
        if (!pressed) throw new InvalidOperationException("the click did nothing; something may be covering the button");
    }

    private static float[] Numbers(string text) => [.. text.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture))];

    private Vector2 OnMap(Vector2 at) => main.Map.GetGlobalTransformWithCanvas() * at;

    /// <summary>Drags on the map, in steps, as a hand does.</summary>
    private async Task Drag(Vector2 from, float[] by, MouseButton button, bool shift = false)
    {
        var (at, step, mask) = (OnMap(from), new Vector2(by[0], by[1]) / 10, button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right);
        Press(true);
        for (var i = 0; i < 10; i++)
        {
            at += step;
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = step, ButtonMask = mask, ShiftPressed = shift }, true);
            await Frames(1);
        }
        Press(false);

        void Press(bool down) => GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = down, ShiftPressed = shift, ButtonMask = down ? mask : 0 }, true);
    }

    private void Click(Vector2 at, MouseButton button = MouseButton.Left, bool shift = false)
    {
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        foreach (var down in new[] { true, false })
            GetViewport().PushInput(new InputEventMouseButton
            {
                Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = down, ShiftPressed = shift, ButtonMask = !down ? 0 : button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right
            }, true);
    }

    private void Set(string scale, double value)
    {
        var found = Visible<Control>().OfType<Scale>().First(c => c.AccessibilityName == scale);
        Click(found.GetGlobalTransformWithCanvas() * found.PlaceOf(value));
    }

    private void Steer(float bearing)
    {
        var compass = Visible<Control>().OfType<Compass>().First();
        Click(compass.GetGlobalTransformWithCanvas() * (compass.Size / 2 + Vector2.Up.Rotated(Mathf.DegToRad(bearing)) * 45));
    }

    private void SendKey(Key key, bool down, bool shift = false) =>
        GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down, ShiftPressed = shift }, true);

    private async Task See(string what)
    {
        if (shots is null) return;
        await Seconds(what is "blast" or "apart" or "launch" or "dart" or "trails" or "pods" or "disabling" or "at-crew" or "tractor" or "cone" ? 0.05 : 1.2); // lets the camera settle
        // Draw now: a hidden window would otherwise never draw another frame.
        RenderingServer.ForceDraw();
        RenderingServer.ForceDraw(); // the close-up viewer is drawn one frame behind
        GetViewport().GetTexture().GetImage().SavePng($"{shots}/{name}-{++pictures:00}-{what}.png");
    }

    private IEnumerable<T> Visible<T>() where T : Control =>
        main.FindChildren("*", "Control", true, false).OfType<T>().Where(c => c.IsVisibleInTree());

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
