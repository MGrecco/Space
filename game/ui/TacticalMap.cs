// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>
/// Space seen from above, with bearing 0 at the top, as on the compass. The view
/// follows our ship. It shows only what our sensors know. The game goes on behind it, and
/// the deck still works. Click a contact to target it, right-click to steer, scroll to
/// zoom and drag to look around.
/// </summary>
public partial class TacticalMap : Control
{
    private const float Reach = 24; // how near a click must be
    private const double Foresight = 30; // seconds of travel each course line shows

    private readonly World world;
    private double scale; // pixels in a meter
    private Vector2 look; // how far the view was dragged, in pixels
    private bool dragged;
    private readonly List<Rect2> written = []; // so that no two labels share a place

    public event Action<string>? Chosen;
    public event Action<Vec3>? Steered;

    public TacticalMap(World world)
    {
        this.world = world;
        Visible = false;
        ClipContents = true;
        AccessibilityName = "TACTICAL MAP";
    }

    private Ship Us => world.FindShip(Cast.Player)!;

    /// <summary>Everything on sensors now, and ships that have slipped off them.</summary>
    private IEnumerable<(ISpaceObject Thing, Vec3 At, bool Seen)> Known() =>
        Us.Contacts.Select(c => (Thing: world.Find(c.Id)!, At: c.InRange ? world.Find(c.Id)?.Position ?? c.LastSeen : c.LastSeen, c.InRange)).Where(c => c.Thing is not null);

    /// <summary>Opens or closes it. It opens wide enough to show every contact.</summary>
    public void Toggle()
    {
        Visible = !Visible;
        if (!Visible) return;
        // The part of the view that callouts, drawers and buttons leave free.
        var room = new Rect2(410, 75, Size.X - 410 - 230, Size.Y - 75 - 70);
        var box = new Rect2(-6000, -6000, 12000, 12000);
        foreach (var (thing, at, _) in Known())
        {
            var reach = Vector2.One * (float)thing.Radius;
            box = box.Merge(new(Flat(at - Us.Position) - reach, reach * 2));
        }
        scale = Mathf.Min(room.Size.X / box.Size.X, room.Size.Y / box.Size.Y);
        look = room.GetCenter() - Size / 2 - box.GetCenter() * (float)scale;
    }

    public override void _Process(double delta) { if (Visible) QueueRedraw(); }

    private static Vector2 Flat(Vec3 v) => new((float)v.X, (float)v.Z);
    private Vector2 Middle => Size / 2 + look;
    public Vector2 PlaceOf(Vec3 at) => Middle + Flat(at - Us.Position) * (float)scale;

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion { ButtonMask: var held } motion when (held & MouseButtonMask.Left) != 0:
                dragged |= motion.Relative.Length() > 1.5f;
                if (dragged) look += motion.Relative;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left:
                if (left.Pressed) dragged = false;
                else if (!dragged && At(left.Position) is { Seen: true } found) Chosen?.Invoke(found.Thing.Id);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } right:
                // Toward a contact, up or down as well; toward empty space, level.
                var flat = (right.Position - Middle) / (float)scale;
                Steered?.Invoke(At(right.Position) is { } goal ? goal.At - Us.Position : new Vec3(flat.X, 0, flat.Y));
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } wheel: Zoom(1.1, wheel.Position); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } wheel: Zoom(1 / 1.1, wheel.Position); break;
            case InputEventMagnifyGesture pinch: Zoom(pinch.Factor, pinch.Position); break;
            case InputEventPanGesture pan: Zoom(1 - pan.Delta.Y * 0.03, pan.Position); break;
            default: return;
        }
        AcceptEvent();
    }

    /// <summary>Zooms about the pointer, so that what is under it stays there.</summary>
    private void Zoom(double by, Vector2 about)
    {
        var next = Math.Clamp(scale * by, 0.0005, 0.2);
        look = about - Size / 2 - (about - Middle) * (float)(next / scale);
        scale = next;
    }

    private (ISpaceObject Thing, Vec3 At, bool Seen)? At(Vector2 point)
    {
        // Ships first: one in front of a moon is what was meant.
        var near = Known().Select(k => (Known: k, Distance: PlaceOf(k.At).DistanceTo(point)))
            .Where(k => k.Distance < Math.Max(Reach, k.Known.Thing.Radius * scale))
            .OrderBy(k => k.Known.Thing is Ship ? 0 : 1).ThenBy(k => k.Distance).ToList();
        return near.Count > 0 ? near[0].Known : null;
    }

    public override void _Draw()
    {
        DrawRect(new(Vector2.Zero, Size), Ui.Abyss with { A = 0.985f });
        var us = Us;
        if (us.Destroyed) return;
        written.Clear();
        written.Add(new(Middle - Vector2.One * 16, Vector2.One * 32));
        Circles(us);
        var labels = new List<(Vector2 At, float Size, string Name, string Note, Color Color, int Rank)>();
        foreach (var (thing, at, seen) in Known().OrderBy(k => k.Thing is Ship ? 1 : 0))
        {
            var chosen = us.Target == thing.Id;
            var ship = thing as Ship;
            var color = chosen ? Ui.Alarm : ship is null ? Ui.Dim : ship.Faction == us.Faction ? Ui.Current : Ui.Twilight;
            if (!seen || ship is { Destroyed: true }) color = color with { A = 0.5f };
            var place = PlaceOf(at);
            var size = 10f;
            if (ship is null)
            {
                size = Mathf.Max(4, (float)(thing.Radius * scale));
                DrawCircle(place, size, color with { A = 0.18f });
                DrawArc(place, size, 0, Mathf.Tau, 64, color, 1.2f, true);
            }
            else if (seen)
            {
                Course(place, ship.Velocity, color);
                Arrowhead(place, ship.Bow, color);
            }
            else DrawArc(place, 7, 0, Mathf.Tau, 24, color, 1.2f, true);
            if (chosen) DrawArc(place, size + 6, 0, Mathf.Tau, 48, color, 1.6f, true);

            var height = at.Y - us.Position.Y;
            var gap = Markers.Kilometers(us.Position.DistanceTo(at) - thing.Radius);
            var note = !seen ? $"last seen here, {gap}" : Math.Abs(height) < 500 ? gap : $"{gap}, {Markers.Kilometers(Math.Abs(height))} {(height > 0 ? "above" : "below")}";
            labels.Add((place, size, Callouts.Name(world, thing.Id), note, color, chosen ? 0 : ship is null ? 2 : 1));
            if (ship is not null) written.Add(new(place - Vector2.One * 14, Vector2.One * 28));
        }
        foreach (var (at, size, name, note, color, _) in labels.OrderBy(l => l.Rank)) Label(at, size, name, note, color);
        Scales(us);

        var middle = Middle;
        if (us.Maneuver.Kind == ManeuverKind.Course)
            DrawDashedLine(middle, middle + Flat(us.Maneuver.Heading).Normalized() * Size.Length(), Ui.Current with { A = 0.35f }, 1, 8);
        Course(middle, us.Velocity, Ui.Current);
        Arrowhead(middle, us.Bow, Ui.Current, 1.25f);
        Write(new(18, Size.Y - 16), "Click: target   Right-click: steer   Scroll: zoom   Drag: move   Tab: close", Ui.Dim, 13);
        Write(new(18, Size.Y - 36), $"Lines show the next {Foresight:0} seconds at this speed", Ui.Dim, 13);
    }

    /// <summary>The distance between rings: the smallest round one that keeps them
    /// well apart.</summary>
    private double RingStep => Enumerable.Range(3, 5).SelectMany(p => new[] { 1, 2, 5 }.Select(n => n * Math.Pow(10, p))).First(s => s * scale > 85 || s >= 5e7);

    /// <summary>A name and a note beside a contact, on whichever side is free.</summary>
    private void Label(Vector2 at, float size, string name, string note, Color color)
    {
        var font = ThemeDB.FallbackFont;
        var box = new Vector2(Mathf.Max(font.GetStringSize(name, fontSize: 15).X, font.GetStringSize(note, fontSize: 12).X), 34);
        var gap = size + 10;
        Vector2[] places = [new(gap, -box.Y / 2), new(-gap - box.X, -box.Y / 2), new(-box.X / 2, gap), new(-box.X / 2, -gap - box.Y), new(gap, gap / 2), new(-gap - box.X, gap / 2), new(gap, -gap / 2 - box.Y), new(-gap - box.X, -gap / 2 - box.Y)];
        var free = places.Select(p => new Rect2(at + p, box)).Where(r => !written.Any(w => w.Intersects(r))).Take(1).ToList();
        var chosen = free.Count > 0 ? free[0] : new Rect2(at + places[0], box);
        written.Add(chosen);
        Write(chosen.Position + new Vector2(0, 14), name, color, 15);
        Write(chosen.Position + new Vector2(0, 30), note, color with { A = color.A * 0.8f }, 12);
    }

    /// <summary>A small label that gives way to anything already written there.</summary>
    private void Mark(Vector2 at, string text, Color color)
    {
        var box = new Rect2(at - new Vector2(0, 11), ThemeDB.FallbackFont.GetStringSize(text, fontSize: 11));
        if (!new Rect2(Vector2.Zero, Size).Encloses(box) || written.Any(w => w.Intersects(box))) return;
        written.Add(box);
        Write(at, text, color, 11);
    }

    /// <summary>What the circles mean, written last.</summary>
    private void Scales(Ship us)
    {
        var (middle, step) = (Middle, RingStep);
        foreach (var (range, name, color) in Reaches(us))
            foreach (var turn in new[] { 0.6f, -0.6f, 1.2f, -1.2f, 0, 1.9f, -1.9f, 2.5f, -2.5f })
            {
                var before = written.Count;
                if (range * scale > 12) Mark(middle + Vector2.Down.Rotated(turn) * (float)(range * scale) + new Vector2(4, 12), name, color with { A = 0.85f });
                if (written.Count > before) break;
            }
        for (var i = 1; i <= 8; i++) Mark(middle + new Vector2(4, -(float)(step * i * scale) - 4), $"{step * i / 1000:0} km", Ui.Dim with { A = 0.75f });
        for (var bearing = 0; bearing < 360; bearing += 30)
            Mark(middle + Vector2.Up.Rotated(Mathf.DegToRad(bearing)) * (float)(step * 2.5 * scale) + new Vector2(3, -3), $"{bearing:000}", Ui.Dim with { A = 0.55f });
    }

    /// <summary>How far our working weapons and our scans reach.</summary>
    private static IEnumerable<(double Range, string Name, Color Color)> Reaches(Ship us)
    {
        foreach (var (type, name) in new[] { (WeaponType.Beam, "beams"), (WeaponType.Pulse, "pulse guns"), (WeaponType.Torpedo, "torpedoes") })
            if (us.Weapons.Where(w => w.Works && w.Spec.Type == type).Select(w => w.Spec.Range).DefaultIfEmpty(0).Max() is > 0 and var range) yield return (range, name, Ui.Alarm);
        yield return (us.Spec.Sensors.ScanRange, "scan", new Color("#a98be8"));
    }

    /// <summary>Rings at round distances, bearings, and what is within reach.</summary>
    private void Circles(Ship us)
    {
        var (middle, step) = (Middle, RingStep);
        for (var i = 1; i <= 8; i++)
        {
            var r = (float)(step * i * scale);
            DrawArc(middle, r, 0, Mathf.Tau, 128, Ui.Line with { A = 0.75f }, 1, true);
        }
        for (var bearing = 0; bearing < 360; bearing += 30)
        {
            var way = Vector2.Up.Rotated(Mathf.DegToRad(bearing));
            DrawLine(middle + way * (float)(step * scale), middle + way * (float)(step * 8 * scale), Ui.Line with { A = 0.3f }, 1, true);
        }
        foreach (var (range, _, color) in Reaches(us)) DrawArc(middle, (float)(range * scale), 0, Mathf.Tau, 128, color with { A = 0.45f }, 1.2f, true);
    }

    private void Course(Vector2 from, Vec3 velocity, Color color)
    {
        var way = Flat(velocity) * (float)(Foresight * scale);
        if (way.Length() < 3) return;
        DrawLine(from, from + way, color with { A = 0.6f }, 1.4f, true);
        DrawCircle(from + way, 2.5f, color);
    }

    private void Arrowhead(Vector2 at, Vec3 bow, Color color, float size = 1)
    {
        var way = Flat(bow);
        way = way.Length() < 0.01f ? Vector2.Up : way.Normalized();
        var side = way.Orthogonal();
        DrawColoredPolygon([at + way * 11 * size, at - way * 7 * size + side * 7 * size, at - way * 3 * size, at - way * 7 * size - side * 7 * size], color);
    }

    private void Write(Vector2 at, string text, Color color, int size) => DrawString(ThemeDB.FallbackFont, at, text, fontSize: size, modulate: color);
}
