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
    // "press:X" clicks a button or tab, "pick:A=B" chooses B in the list showing
    // A, "key:K" presses a key, "hold:K" holds it for a second, "run:N" lets N
    // seconds pass at once, "real:N" waits N real seconds, "see:X" saves a
    // picture, and "check:X" is one of the checks below.
    private static readonly Dictionary<string, string[]> Routes = new()
    {
        ["stations"] =
        [
            "see:start", "real:3", "check:time moved", "key:Space", "real:1", "check:paused", "key:Space",
            "press:100%", "run:12", "check:at speed", "see:helm", "press:Starboard 45°", "run:12", "check:turned", "press:Climb 30°", "press:Level off",
            "key:Tab", "check:has target", "press:Intercept", "run:5", "check:intercepting", "pick:Chase view=Target view", "see:target-view",
            "press:Tactical", "press:Raise shields", "check:shields up", "press:More power to shields", "see:tactical", "press:Lower shields",
            "press:Science", "press:Gilded Oath", "run:1", "press:Scan target", "run:12", "check:scanned", "see:science",
            "press:Engineering", "press:Repair Bridge first", "see:engineering",
            "press:Communications", "press:Greet them", "press:Offer terms", "run:4", "see:communications", "press:Log", "see:log",
            "pick:Target view=Tactical view", "see:tactical-view", "hold:A", "check:by hand", "press:Practice", "press:Hold still",
        ],
        ["battle"] =
        [
            "key:Tab", "press:Helm", "press:Intercept", "press:Tactical", "press:Raise shields", "run:14", "press:Fire beams", "press:Fire torpedoes at will",
            "until:fight", "see:beams", "run:20", "see:battle", "pick:Chase view=Target view", "run:25", "see:battle-3",
            "press:Engineering", "see:damage", "until:over", "see:over", "press:Restart", "check:restarted",
        ],
        ["orbit"] =
        [
            "press:Science", "press:Orr", "press:Helm", "press:Orbit", "run:100", "see:orbit", "press:Science", "press:Wreck", "press:Scan target", "run:10",
            "check:scanned", "see:wreck",
        ],
    };

    private readonly Main main;
    private readonly string name;
    private readonly string? shots;
    private int pictures, timeBefore;

    private Tour(Main main, string name, string? shots) => (this.main, this.name, this.shots) = (main, name, shots);

    private World World => main.Session.World;
    private Ship Us => World.FindShip(Sandbox.Player)!;
    private Ship Them => World.FindShip(Sandbox.Other)!;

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
                await Frames(4);
                var (verb, what) = (step[..step.IndexOf(':')], step[(step.IndexOf(':') + 1)..]);
                switch (verb)
                {
                    case "press": await Press(what); break;
                    case "pick": Pick(what); break;
                    case "key": SendKey(Enum.Parse<Key>(what), true); SendKey(Enum.Parse<Key>(what), false); break;
                    case "hold": SendKey(Enum.Parse<Key>(what), true); await Seconds(1); SendKey(Enum.Parse<Key>(what), false); break;
                    case "run": Run(double.Parse(what), () => false); break;
                    case "until": if (!Run(1200, () => Reached(what))) throw new InvalidOperationException("it never happened"); break;
                    case "real": timeBefore = World.Time; await Seconds(double.Parse(what)); break;
                    case "see": await See(what); break;
                    case "check": if (!Check(what)) throw new InvalidOperationException("not so"); break;
                }
            }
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
        "turned" => Us.Bow.X > 0.6,
        "has target" => Us.Target is not null,
        "intercepting" => Us.Maneuver.Kind == ManeuverKind.Intercept,
        "shields up" => Us.ShieldsRaised,
        "scanned" => Us.Contacts.Any(c => c.Id == Us.Target && c.Scanned),
        "by hand" => Us.Maneuver.Kind == ManeuverKind.Helm && Us.Maneuver.Turn == Vec3.Zero && Us.Turning.Length < 0.4,
        "restarted" => World.Seconds < 5 && !Us.Destroyed,
        _ => throw new ArgumentException($"unknown check {what}")
    };

    private bool Reached(string what) => what == "fight" ? Us.Weapons.Any(w => w.FiringAt is not null) : Us.Destroyed || Them.Destroyed || Us.Surrendered || Them.Surrendered;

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
        // Tabs are not buttons, but are clicked in the same way.
        foreach (var tabs in Visible<TabContainer>())
            for (var i = 0; i < tabs.GetTabCount(); i++)
                if (tabs.GetTabTitle(i) == what)
                {
                    var bar = tabs.GetTabBar();
                    Click(bar.GetGlobalTransformWithCanvas() * bar.GetTabRect(i).GetCenter());
                    if (tabs.CurrentTab != i) throw new InvalidOperationException("the tab did not open");
                    return;
                }
        var button = Visible<Button>().FirstOrDefault(b => b.Text == what || b.AccessibilityName == what)
            ?? throw new InvalidOperationException("there is no such button");
        if (button.Disabled) throw new InvalidOperationException("the button is disabled");
        for (Node? n = button; n is not null; n = n.GetParent()) if (n is ScrollContainer scroll) scroll.EnsureControlVisible(button);
        await Frames(2);
        var pressed = false;
        button.Pressed += () => pressed = true;
        Click(button.GetGlobalTransformWithCanvas() * (button.Size / 2));
        if (!pressed) throw new InvalidOperationException("the click did nothing; something may be covering the button");
    }

    private void Click(Vector2 at)
    {
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        foreach (var down in new[] { true, false })
            GetViewport().PushInput(new InputEventMouseButton
            {
                Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0
            }, true);
    }

    private void Pick(string what)
    {
        var (shown, wanted) = (what.Split('=')[0], what.Split('=')[1]);
        var list = Visible<OptionButton>().First(o => o.Text == shown);
        var index = Enumerable.Range(0, list.ItemCount).First(i => list.GetItemText(i) == wanted);
        list.Select(index);
        list.EmitSignal(OptionButton.SignalName.ItemSelected, index);
    }

    private void SendKey(Key key, bool down) =>
        GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down }, true);

    private async Task See(string what)
    {
        if (shots is null) return;
        await Seconds(1.2); // lets the camera settle
        // Draw now: a hidden window would otherwise never draw another frame.
        RenderingServer.ForceDraw();
        GetViewport().GetTexture().GetImage().SavePng($"{shots}/{name}-{++pictures:00}-{what}.png");
    }

    private IEnumerable<T> Visible<T>() where T : Control =>
        main.FindChildren("*", typeof(T).Name, true, false).OfType<T>().Where(c => c.IsVisibleInTree());

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
