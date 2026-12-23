// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

// The touch controls of the command deck. Each station has its own color.
// Shapes are flat with one cut corner; a lit tile is something in effect now.

/// <summary>One command: a flat block of its station's color. Lit when what it
/// stands for is in effect.</summary>
public partial class Tile : BaseButton
{
    private readonly Color color;
    private readonly string key;
    private string title;
    private bool lit;

    public Tile(string title, Color color, Action press, string key = "", float height = 40)
    {
        (this.title, this.color, this.key) = (title, color, key);
        AccessibilityName = title;
        CustomMinimumSize = new(40, height);
        ClipContents = true;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        FocusMode = FocusModeEnum.None; // keys belong to the ship, not to the last button
        Pressed += press;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        ButtonDown += QueueRedraw;
        ButtonUp += QueueRedraw;
    }

    public void Show(bool lit, bool able = true, string? title = null)
    {
        if (this.lit == lit && Disabled == !able && (title is null || title == this.title)) return;
        (this.lit, Disabled) = (lit, !able);
        if (title is not null) this.title = title;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var fill = Disabled ? color with { A = 0.07f } : lit ? color : color with { A = IsHovered() ? 0.42f : 0.22f };
        if (ButtonPressed || GetDrawMode() == DrawMode.Pressed) fill = color.Lightened(0.3f);
        DrawColoredPolygon(Deck.Cut(new(Vector2.Zero, Size)), Ui.Hull with { A = 0.88f }); // readable over anything
        DrawColoredPolygon(Deck.Cut(new(Vector2.Zero, Size)), fill);
        var ink = Disabled ? color with { A = 0.35f } : lit ? Ui.Abyss : color.Lightened(0.45f);
        var room = Size.X - 15;
        var (size, lines) = Fit(room);
        var height = Ui.Bold.GetHeight(size);
        var y = (Size.Y - height * lines) / 2 + Ui.Bold.GetAscent(size);
        DrawMultilineString(Ui.Bold, new(8, y), title, HorizontalAlignment.Left, room, size, lines, ink);
        if (key != "") DrawString(ThemeDB.FallbackFont, new(0, 11), key, HorizontalAlignment.Right, Size.X - 4, 9, ink with { A = ink.A * 0.75f });
    }

    /// <summary>The largest type that shows the whole title in the room there is.</summary>
    private (int Size, int Lines) Fit(float room)
    {
        var words = title.Split(' ');
        for (var size = 14; size > 9; size--)
        {
            if (Ui.Bold.GetStringSize(title, fontSize: size).X <= room) return (size, 1);
            if (words.Length > 1 && Size.Y > 32 && words.All(w => Ui.Bold.GetStringSize(w, fontSize: size).X <= room)
                && Ui.Bold.GetMultilineStringSize(title, HorizontalAlignment.Left, room, size).Y <= Ui.Bold.GetHeight(size) * 2.1f) return (size, 2);
        }
        return (9, words.Length > 1 && Size.Y > 28 ? 2 : 1);
    }
}

/// <summary>The compass: our bow, the course ordered, and the target. Press
/// anywhere on it to steer that way.</summary>
public partial class Compass : Control
{
    private Ship? us;
    private Vec3? ordered, target;

    /// <summary>The bearing pressed, in degrees clockwise from north.</summary>
    public event Action<double>? Steered;

    public Compass()
    {
        CustomMinimumSize = new(140, 140);
        TooltipText = "Press to steer that way";
    }

    public void Show(Ship ship, Vec3? ordered, Vec3? target)
    {
        (us, this.ordered, this.target) = (ship, ordered, target);
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } press) return;
        var d = press.Position - Size / 2;
        if (d.Length() < 8) return;
        Steered?.Invoke((Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Y)) + 360) % 360);
        AcceptEvent();
    }

    public override void _Draw()
    {
        if (us is null) return;
        var c = Size / 2;
        var r = Mathf.Min(c.X, c.Y) - 4;
        DrawCircle(c, r, Ui.Twilight with { A = 0.10f }, antialiased: true);
        DrawArc(c, r, 0, Mathf.Tau, 64, Ui.Twilight with { A = 0.5f }, 1.5f, true);
        for (var degrees = 0; degrees < 360; degrees += 30)
        {
            var way = Way(degrees);
            DrawLine(c + way * r, c + way * (r - (degrees % 90 == 0 ? 10 : 5)), Ui.Twilight, 1.5f, true);
            if (degrees % 90 == 0) DrawString(ThemeDB.FallbackFont, c + way * (r - 20) + new Vector2(-9, 4), $"{degrees:000}", fontSize: 10, modulate: Ui.Dim);
        }
        if (ordered is { } course) DrawDashedLine(c, c + Way(Bearing(course)) * (r - 4), Ui.Twilight, 1.5f, 5);
        if (target is { } foe)
        {
            var way = Way(Bearing(foe));
            DrawColoredPolygon([c + way * (r - 2), c + way * (r - 14) + way.Orthogonal() * 7, c + way * (r - 14) - way.Orthogonal() * 7], Ui.Alarm);
        }
        var bow = Way(Bearing(us.Bow));
        var side = bow.Orthogonal();
        DrawColoredPolygon([c + bow * 30, c - bow * 14 + side * 10, c - bow * 8, c - bow * 14 - side * 10], Ui.Current);
    }

    private static Vector2 Way(double degrees) => Vector2.Up.Rotated(Mathf.DegToRad((float)degrees));
    public static double Bearing(Vec3 d) => (Exact.Degrees(Exact.Atan2(d.X, -d.Z)) + 360) % 360;
}

/// <summary>An upright scale that is set by pressing or dragging on it.</summary>
public partial class Scale : Control
{
    private readonly string title;
    private readonly Color color;
    private readonly double least, most, step;
    private readonly string unit;
    private double set, actual;
    private bool dragging;

    public event Action<double>? Chosen;

    /// <summary>Set shows as a line and actual as the filled part.</summary>
    public Scale(string title, Color color, double least, double most, double step, string unit = "%")
    {
        (this.title, this.color, this.least, this.most, this.step, this.unit) = (title, color, least, most, step, unit);
        CustomMinimumSize = new(50, 120);
        SizeFlagsVertical = SizeFlags.ExpandFill;
        AccessibilityName = title;
        TooltipText = $"{title}: press or drag to set";
    }

    public void Show(double set, double actual)
    {
        (this.set, this.actual) = (set, actual);
        QueueRedraw();
    }

    private Rect2 Track => new(8, 20, Size.X - 16, Size.Y - 40);

    /// <summary>Where on the control a value is, for the automatic player.</summary>
    public Vector2 PlaceOf(double value) => new(Size.X / 2, Height(value));

    private float Height(double value) => Track.End.Y - Track.Size.Y * (float)((value - least) / (most - least));

    public override void _GuiInput(InputEvent e)
    {
        Vector2? at = null;
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } press)
        {
            dragging = press.Pressed;
            if (press.Pressed) at = press.Position;
        }
        else if (e is InputEventMouseMotion move && dragging) at = move.Position;
        if (at is not { } place) return;
        AcceptEvent();
        var value = least + (most - least) * Mathf.Clamp((Track.End.Y - place.Y) / Track.Size.Y, 0, 1);
        value = Math.Clamp(Math.Round(value / step) * step, least, most);
        if (Math.Abs(value - set) < step / 2) return;
        set = value;
        Chosen?.Invoke(value);
    }

    public override void _Draw()
    {
        var track = Track;
        DrawRect(track, color with { A = 0.14f });
        var zero = Height(Math.Max(least, Math.Min(0, most)));
        var top = Height(Math.Clamp(actual, least, most));
        DrawRect(new(track.Position.X, Math.Min(zero, top), track.Size.X, Math.Abs(zero - top)), color with { A = 0.75f });
        for (var v = least; v <= most + 0.001; v += (most - least) / 5)
            DrawLine(new(track.Position.X, Height(v)), new(track.Position.X + 5, Height(v)), Ui.Abyss, 1);
        DrawRect(new(track.Position.X - 4, Height(set) - 1.5f, track.Size.X + 8, 3), Ui.Ink);
        DrawString(Ui.Bold, new(0, 13), title, HorizontalAlignment.Center, Size.X, 11, color.Lightened(0.35f));
        DrawString(ThemeDB.FallbackFont, new(0, Size.Y - 5), $"{set:0}{unit}", HorizontalAlignment.Center, Size.X, 12, Ui.Ink);
    }
}

/// <summary>One line of status with a light: green works, amber is waiting or
/// weak, red is out.</summary>
public partial class Lamp : Control
{
    private readonly string name;
    private string state = "";
    private Color color = Ui.Current;

    public Lamp(string name)
    {
        this.name = name;
        CustomMinimumSize = new(60, 19);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Show(string state, Color color)
    {
        if (this.state == state && this.color == color && color != Ui.Alarm) return;
        (this.state, this.color) = (state, color);
        QueueRedraw();
    }

    public override void _Draw()
    {
        // Red lamps blink, so that a loss is hard to miss.
        var bad = color == Ui.Alarm;
        var bright = !bad || Time.GetTicksMsec() % 1000 < 600;
        if (bad) DrawRect(new(0, 1, Size.X, Size.Y - 2), Ui.Alarm with { A = bright ? 0.28f : 0.12f });
        DrawRect(new(2, 4, 5, Size.Y - 8), bright ? color : color with { A = 0.3f });
        // The name shrinks if it would run into the state.
        var room = Size.X - 24 - Ui.Bold.GetStringSize(state, fontSize: 12).X;
        var type = 12;
        while (type > 9 && ThemeDB.FallbackFont.GetStringSize(name, fontSize: type).X > room) type--;
        DrawString(ThemeDB.FallbackFont, new(13, 14), name, HorizontalAlignment.Left, Mathf.Max(room, 20), type, Ui.Ink);
        DrawString(Ui.Bold, new(0, 14), state, HorizontalAlignment.Right, Size.X - 5, 12, color.Lightened(0.15f));
    }
}

/// <summary>A station's place on the deck: a colored spine with its name, and its
/// controls beside it.</summary>
public partial class Station : Container
{
    private const float Spine = 26, Gap = 8;
    private readonly string name;
    private readonly Color color;

    public Station(string name, Color color, float width, Control content)
    {
        (this.name, this.color) = (name, color);
        CustomMinimumSize = new(width, 0);
        SizeFlagsVertical = SizeFlags.Fill;
        AddChild(content);
    }

    public override void _Notification(int what)
    {
        if (what != NotificationSortChildren) return;
        FitChildInRect(GetChild<Control>(0), new(Spine + Gap, Gap, Size.X - Spine - Gap * 2, Size.Y - Gap * 2));
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawColoredPolygon(Deck.Cut(new(Vector2.Zero, Size), 16), Ui.Hull with { A = 0.92f });
        DrawColoredPolygon([Vector2.Zero, new(Spine, 0), new(Spine, Size.Y), new(16, Size.Y), new(0, Size.Y - 16)], color);
        DrawSetTransform(new(Spine - 8, Size.Y - 20), -Mathf.Pi / 2);
        DrawString(Ui.Bold, Vector2.Zero, name, fontSize: 14, modulate: Ui.Abyss);
        DrawSetTransform(Vector2.Zero);
    }
}
