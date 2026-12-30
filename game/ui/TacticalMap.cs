// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>
/// Space seen from outside, in three dimensions or straight from above, with our ship
/// at the origin and bearing 0 at the top until the view is turned. The rings lie at
/// our own height, and a line from each thing down or up to them shows how far above or
/// below us it is. It shows only what our sensors know. The game goes on behind it, and
/// the deck still works. A course can be plotted on it, point by point.
/// </summary>
public partial class TacticalMap : Control
{
    private const float Reach = 24, PointReach = 14; // how near a click must be
    private const double Foresight = 30; // seconds of travel each course line shows
    private const float FromAbove = Mathf.Pi / 2, Lowest = 0.2f, Slanted = 0.62f;
    private static readonly Color CourseColor = new("#ffe08a"), RideColor = new("#a98be8");

    private readonly World world;
    private readonly Tile viewTile, plotTile, followTile, undoTile, clearTile, rideTile;
    private double scale; // pixels in a meter
    private Vector2 look; // how far the view was moved, in pixels
    private float turn, tilt = Slanted; // how the view is turned, and how high it looks from
    private bool dragged;
    private int? held; // a trackpoint being moved, counted from the end of the course
    private Vec3 heldAt;
    private readonly List<Rect2> written = []; // so that no two labels share a place

    public event Action<string>? Chosen;
    public event Action<Vec3>? Steered;

    /// <summary>The course was changed to these points.</summary>
    public event Action<IReadOnlyList<Trackpoint>>? Plotted;

    /// <summary>Follow the course, or stop doing so.</summary>
    public event Action? Followed;

    /// <summary>Ride a current to a place.</summary>
    public event Action<Vec3>? Rode;

    /// <summary>True while a click chooses where to ride a current to.</summary>
    public bool Riding { get; private set; }

    /// <summary>True while each click adds a trackpoint.</summary>
    public bool Plotting { get; private set; }

    public TacticalMap(World world)
    {
        this.world = world;
        Visible = false;
        ClipContents = true;
        AccessibilityName = "TACTICAL MAP";
        viewTile = new("FROM ABOVE", Ui.Twilight, () => { (turn, tilt) = (0, tilt < FromAbove ? FromAbove : Slanted); Fit(); }, height: 34) { AccessibilityName = "MAP VIEW" };
        plotTile = new("PLOT COURSE", CourseColor, () => (Plotting, Riding) = (!Plotting, false), height: 34) { AccessibilityName = "PLOT COURSE" };
        undoTile = new("REMOVE LAST", CourseColor, () => Plotted?.Invoke([.. Us.Route.SkipLast(1)]), height: 34);
        clearTile = new("CLEAR", CourseColor, () => Plotted?.Invoke([]), height: 34);
        followTile = new("FOLLOW COURSE", CourseColor, () => { Plotting = false; Followed?.Invoke(); }, "7", 34) { AccessibilityName = "FOLLOW COURSE" };
        rideTile = new("RIDE A CURRENT", RideColor, ToggleRiding, "8", 34) { AccessibilityName = "RIDE A CURRENT" };
        var row = Ui.Row(5, rideTile, viewTile, plotTile, undoTile, clearTile, followTile);
        AddChild(row);
        (row.AnchorLeft, row.AnchorRight, row.AnchorTop, row.AnchorBottom) = (1, 1, 1, 1);
        (row.OffsetLeft, row.OffsetRight, row.OffsetTop, row.OffsetBottom) = (-900, -10, -44, -10);
    }

    private Ship Us => world.FindShip(Cast.Player)!;

    /// <summary>Everything on sensors now, and ships that have slipped off them.</summary>
    private IEnumerable<(ISpaceObject Thing, Vec3 At, bool Seen)> Known() =>
        Us.Contacts.Select(c => (Thing: world.Find(c.Id)!, At: c.InRange ? world.Find(c.Id)?.Position ?? c.LastSeen : c.LastSeen, c.InRange)).Where(c => c.Thing is not null);

    /// <summary>The course as drawn, with a point being moved where the hand has it.</summary>
    private List<Trackpoint> Points()
    {
        var points = Us.Route.ToList();
        if (held is { } h && h <= points.Count) points[^h] = points[^h] with { At = heldAt };
        return points;
    }

    /// <summary>Opens or closes it. It opens wide enough to show every contact.</summary>
    public void Toggle()
    {
        Visible = !Visible;
        (Plotting, Riding, held) = (false, false, null);
        if (Visible) Fit();
    }

    /// <summary>Begins or stops choosing where to ride to. It looks far enough out to
    /// show every place that is known.</summary>
    public void ToggleRiding()
    {
        (Plotting, Riding) = (false, !Riding);
        if (Riding) Fit(everything: true);
    }

    /// <summary>Stops plotting or riding. False if there was nothing to stop.</summary>
    public bool StopChoosing()
    {
        if (!Plotting && !Riding) return false;
        (Plotting, Riding) = (false, false);
        return true;
    }

    private void Fit(bool everything = false)
    {
        // The part of the view that callouts, drawers and buttons leave free.
        var room = new Rect2(410, 75, Size.X - 410 - 230, Size.Y - 75 - 90);
        var box = new Rect2(-6000, -6000, 12000, 12000);
        foreach (var (at, radius) in Known().Where(k => k.Seen || everything).Select(k => (k.At, k.Thing.Radius)).Concat(Us.Route.Select(p => (p.At, 0.0))))
        {
            var reach = Vector2.One * (float)radius;
            box = box.Merge(new(Flat(at - Us.Position) - reach, reach * 2));
        }
        scale = Mathf.Min(room.Size.X / box.Size.X, room.Size.Y / box.Size.Y);
        look = room.GetCenter() - Size / 2 - box.GetCenter() * (float)scale;
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        var following = Us.Maneuver.Kind == ManeuverKind.Route;
        viewTile.Show(false, true, tilt < FromAbove ? "FROM ABOVE" : "3D VIEW");
        rideTile.Visible = !world.Off.Contains(Addition.Currents);
        rideTile.Show(Riding || Us.Maneuver.Kind == ManeuverKind.Ride, Us.Here, Riding ? "CHOOSE A PLACE" : Us.Charge > 0 ? $"CHARGING {Us.Charge * 100:0}%" : "RIDE A CURRENT");
        plotTile.Show(Plotting, true, Plotting ? "DONE" : "PLOT COURSE");
        undoTile.Show(false, Us.Route.Count > 0);
        clearTile.Show(false, Us.Route.Count > 0);
        followTile.Show(following, Us.Route.Count > 0, following ? "FOLLOWING" : "FOLLOW COURSE");
        QueueRedraw();
    }

    // ---- Between space and the screen ----

    /// <summary>A direction in space as it lies on the screen, before zooming.</summary>
    private Vector2 Flat(Vec3 v)
    {
        var (sin, cos) = (Mathf.Sin(turn), Mathf.Cos(turn));
        double x = v.X * cos - v.Z * sin, z = v.X * sin + v.Z * cos;
        return new((float)x, (float)(z * Mathf.Sin(tilt) - v.Y * Mathf.Cos(tilt)));
    }

    /// <summary>How near the viewer something is; more is nearer.</summary>
    private double Nearness(Vec3 v) => (v.X * Mathf.Sin(turn) + v.Z * Mathf.Cos(turn)) * Mathf.Cos(tilt) + v.Y * Mathf.Sin(tilt);

    private Vector2 Middle => Size / 2 + look;
    public Vector2 PlaceOf(Vec3 at) => Middle + Flat(at - Us.Position) * (float)scale;

    /// <summary>The place under a point on screen, at a given height.</summary>
    private Vec3 Under(Vector2 point, double height)
    {
        var flat = (point - Middle) / (float)scale;
        double x = flat.X, z = (flat.Y + (height - Us.Position.Y) * Mathf.Cos(tilt)) / Mathf.Sin(tilt);
        var (sin, cos) = (Mathf.Sin(turn), Mathf.Cos(turn));
        return new(Us.Position.X + x * cos + z * sin, height, Us.Position.Z - x * sin + z * cos);
    }

    private Vec3 Level(Vec3 at) => at with { Y = Us.Position.Y };

    // ---- The mouse ----

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion { ButtonMask: var buttons } motion when (buttons & (MouseButtonMask.Left | MouseButtonMask.Right | MouseButtonMask.Middle)) != 0:
                dragged |= motion.Relative.Length() > 1.5f;
                if (!dragged) break;
                if (held is not null)
                {
                    // Along its own level, or with Shift straight up and down.
                    if (!motion.ShiftPressed) heldAt = Under(PlaceOf(heldAt) + motion.Relative, heldAt.Y);
                    else heldAt = heldAt with { Y = heldAt.Y - motion.Relative.Y / (scale * Mathf.Max(Mathf.Cos(tilt), 0.4f)) };
                }
                else if ((buttons & MouseButtonMask.Left) == 0) look += motion.Relative;
                else
                {
                    turn = Mathf.Wrap(turn - motion.Relative.X * 0.006f, -Mathf.Pi, Mathf.Pi);
                    tilt = Mathf.Clamp(tilt + motion.Relative.Y * 0.006f, Lowest, FromAbove);
                }
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } left:
                dragged = false;
                held = PointAt(left.Position);
                if (held is { } h) heldAt = Us.Route[^h].At;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left:
                if (held is not null)
                {
                    // Dragging moves a point; a click changes how the ship gets there.
                    if (Riding && !dragged) Go(left.Position);
                    else if (dragged && held <= Us.Route.Count) Plotted?.Invoke(Points());
                    else if (!world.Off.Contains(Addition.Currents) && held is { } same && same <= Us.Route.Count) Plotted?.Invoke([.. Us.Route.Select((p, i) => i == Us.Route.Count - same ? p with { Ride = !p.Ride } : p)]);
                    held = null;
                }
                else if (dragged) break;
                else if (Riding) Go(left.Position);
                // A new point keeps the height of the one before it.
                else if (Plotting || left.ShiftPressed) Plotted?.Invoke([.. Us.Route, Under(left.Position, Us.Route.Count > 0 ? Us.Route[^1].At.Y : Us.Position.Y)]);
                else if (At(left.Position) is { Seen: true } found) Chosen?.Invoke(found.Thing.Id);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right or MouseButton.Middle, Pressed: true }: dragged = false; break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } right:
                if (dragged) break;
                if (PointAt(right.Position) is { } gone) Plotted?.Invoke([.. Us.Route.Where((_, i) => i != Us.Route.Count - gone)]);
                // Toward a contact, up or down as well; toward empty space, level.
                else Steered?.Invoke((At(right.Position) is { } goal ? goal.At : Under(right.Position, Us.Position.Y)) - Us.Position);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } wheel: Zoom(1.1, wheel.Position); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } wheel: Zoom(1 / 1.1, wheel.Position); break;
            case InputEventMagnifyGesture pinch: Zoom(pinch.Factor, pinch.Position); break;
            case InputEventPanGesture pan: Zoom(1 - pan.Delta.Y * 0.03, pan.Position); break;
            default: return;
        }
        AcceptEvent();
    }

    private void Go(Vector2 point)
    {
        Riding = false;
        Rode?.Invoke(Goal(point));
    }

    /// <summary>Where a click would ride to: a trackpoint, just short of a contact, or
    /// empty space at our own height.</summary>
    private Vec3 Goal(Vector2 point)
    {
        if (PointAt(point) is { } marked) return Us.Route[^marked].At;
        if (At(point) is not { } there) return Under(point, Us.Position.Y);
        var shortOf = there.Thing is Body body ? Currents.Calm(body) + 3000 : 12000;
        return there.At + (Us.Position - there.At).Direction(Vec3.Up) * shortOf;
    }

    /// <summary>What riding to the place under the pointer would take, or why it cannot
    /// be done.</summary>
    private void Preview(Ship us)
    {
        var point = GetLocalMousePosition();
        if (!new Rect2(0, 0, Size.X, Size.Y - 52).HasPoint(point)) return;
        var to = Goal(point);
        var distance = us.Position.DistanceTo(to);
        var why = Currents.WhyNot(world, us, to);
        var color = why is null ? RideColor.Lightened(0.25f) : Ui.Alarm;
        var (battery, charging, crossing, miss) = Currents.Estimate(us, distance);
        DrawDashedLine(Middle, PlaceOf(to), color with { A = 0.8f }, 1.6f, 10);
        Stem(to, color);
        written.Add(new(PlaceOf(to) - Vector2.One * 8, Vector2.One * 16));
        Ring(to, Math.Max(miss, 6 / scale), color, 32, 1.4f);
        Label(PlaceOf(to), Mathf.Max(8, (float)(miss * scale)), why is null ? $"{distance / 1000:0} km in about {charging + crossing:0} s" : $"Not here: {why}",
            why is null ? $"{battery * 100:0}% of the battery, within {Markers.Kilometers(miss)}" : $"{distance / 1000:0} km", color);
    }

    /// <summary>Zooms about the pointer, so that what is under it stays there.</summary>
    private void Zoom(double by, Vector2 about)
    {
        var next = Math.Clamp(scale * by, 0.0005, 0.2);
        look = about - Size / 2 - (about - Middle) * (float)(next / scale);
        scale = next;
    }

    /// <summary>The trackpoint under a point on screen, counted from the end, since
    /// those at the start are left behind as the ship flies.</summary>
    private int? PointAt(Vector2 point) =>
        Us.Route.Select((p, i) => (Back: (int?)(Us.Route.Count - i), Distance: PlaceOf(p.At).DistanceTo(point))).Where(p => p.Distance < PointReach).OrderBy(p => p.Distance).Select(p => p.Back).FirstOrDefault();

    private (ISpaceObject Thing, Vec3 At, bool Seen)? At(Vector2 point)
    {
        // Ships first: one in front of a moon is what was meant.
        var near = Known().Select(k => (Known: k, Distance: PlaceOf(k.At).DistanceTo(point)))
            .Where(k => k.Distance < Math.Max(Reach, k.Known.Thing.Radius * scale))
            .OrderBy(k => k.Known.Thing is Ship ? 0 : k.Distance < Reach ? 1 : 2).ThenBy(k => k.Distance).ToList();
        return near.Count > 0 ? near[0].Known : null;
    }

    // ---- Drawing ----

    public override void _Draw()
    {
        DrawRect(new(Vector2.Zero, Size), Ui.Abyss with { A = 0.985f });
        var us = Us;
        if (us.Destroyed) return;
        written.Clear();
        written.Add(new(Middle - Vector2.One * 16, Vector2.One * 32));
        written.Add(new(new Vector2(0, Size.Y - 52), new Vector2(Size.X, 52)));
        Circles(us);
        var labels = new List<(Vector2 At, float Size, string Name, string Note, Color Color, int Rank)>();
        foreach (var (thing, at, seen) in Known().OrderBy(k => k.Thing is Ship ? 1 : 0).ThenBy(k => Nearness(k.At - us.Position)))
        {
            var chosen = us.Target == thing.Id;
            var ship = thing as Ship;
            var color = chosen ? Ui.Alarm : thing is Rock ? Markers.RockColor : ship is null ? Ui.Dim : ship.Faction == us.Faction ? Ui.Current : Ui.Twilight;
            if (!seen || ship is { Destroyed: true }) color = color with { A = 0.5f };
            var place = PlaceOf(at);
            var size = 10f;
            if (thing is Rock rock)
            {
                size = Ball(at, thing.Radius, color);
                Stem(at, color);
                if (seen) Drift(rock, chosen ? color : Markers.RockColor);
            }
            else if (ship is null) size = Ball(at, thing.Radius, color);
            else
            {
                Stem(at, color);
                if (seen) { Course(at, ship.Velocity, color); Arrowhead(at, ship.Attitude, color); }
                else DrawArc(place, 7, 0, Mathf.Tau, 24, color, 1.2f, true);
            }
            if (chosen) DrawArc(place, size + 6, 0, Mathf.Tau, 48, color, 1.6f, true);

            var gap = Markers.Kilometers(us.Position.DistanceTo(at) - thing.Radius);
            var note = !seen ? $"{(thing is Body { Charted: true } ? "on the chart" : "last seen here")}, {gap}" : gap + (thing is Rock moving && Markers.Fate(world, moving) is { } fate ? $", {fate}" : Height(at, ", "));
            labels.Add((place, size, Callouts.Name(world, thing.Id), note, color, chosen ? 0 : ship is null && thing is not Rock ? 3 : 1));
            if (ship is not null) written.Add(new(place - Vector2.One * 14, Vector2.One * 28));
        }
        labels.AddRange(Plot(us));

        var middle = Middle;
        if (us.Maneuver.Kind == ManeuverKind.Course)
            DrawDashedLine(middle, middle + Flat(us.Maneuver.Heading) * (float)(400000 * scale), Ui.Current with { A = 0.35f }, 1, 8);
        Course(us.Position, us.Velocity, Ui.Current);
        Arrowhead(us.Position, us.Attitude, Ui.Current, 1.25f);
        if (Riding) Preview(us);
        foreach (var (at, size, name, note, color, _) in labels.OrderBy(l => l.Rank)) Label(at, size, name, note, color);
        Scales(us);
        Write(new(18, Size.Y - 34), Riding ? "Click a place to ride a current there" : Plotting ? $"Click: add a trackpoint   {(world.Off.Contains(Addition.Currents) ? "" : "Click one: fly there or ride a current   ")}Drag one: move it" : "Click: target   Right-click: steer   Shift-click: add a trackpoint", Riding ? RideColor.Lightened(0.3f) : Plotting ? CourseColor : Ui.Dim, 13);
        Write(new(18, Size.Y - 14), Riding ? "Scroll: zoom out for places further away   Esc: never mind" : Plotting ? "Shift and drag one: raise or lower it   Right-click one: remove it   Esc: done" : "Drag: turn   Right-drag: move   Scroll: zoom   Tab: close", Riding ? RideColor.Lightened(0.3f) : Plotting ? CourseColor : Ui.Dim, 13);
    }

    /// <summary>Where a rock will go if no one stops it, and a cross where it strikes.</summary>
    private void Drift(Rock rock, Color color)
    {
        var fate = Rocks.FateOf(world, rock);
        var end = PlaceOf(rock.Position + rock.Velocity * (fate?.Seconds ?? 300));
        if (end.DistanceTo(PlaceOf(rock.Position)) < 4) return;
        DrawDashedLine(PlaceOf(rock.Position), end, color with { A = 0.8f }, 1.5f, 6);
        if (fate is not { Strikes: true }) return;
        foreach (var arm in new[] { new Vector2(6, 6), new Vector2(6, -6) }) DrawLine(end - arm, end + arm, Ui.Alarm, 2, true);
    }

    private string Height(Vec3 at, string before = "")
    {
        var height = at.Y - Us.Position.Y;
        return Math.Abs(height) < 500 ? "" : $"{before}{Markers.Kilometers(Math.Abs(height))} {(height > 0 ? "above" : "below")}";
    }

    /// <summary>The course: a line from trackpoint to trackpoint, each with its number,
    /// height and how long it will take to get there.</summary>
    private IEnumerable<(Vector2, float, string, string, Color, int)> Plot(Ship us)
    {
        var points = Points();
        var following = us.Maneuver.Kind == ManeuverKind.Route;
        var (from, time) = (us.Position, 0.0);
        var pace = (us.Spec.Engines?.MaxSpeed ?? 0) * us.Effect(PowerSystem.Engines) * us.RouteSpeed;
        for (var i = 0; i < points.Count; i++)
        {
            var ((at, ride), place) = (points[i], PlaceOf(points[i].At));
            var distance = from.DistanceTo(at);
            var trouble = ride ? Currents.WhyNotFrom(world, from, at) : null;
            var color = trouble is not null ? Ui.Alarm : ride ? RideColor.Lightened(0.25f) : CourseColor;
            if (following && !ride) DrawLine(PlaceOf(from), place, color with { A = 0.85f }, 1.8f, true);
            else DrawDashedLine(PlaceOf(from), place, color with { A = following ? 0.9f : 0.6f }, 1.4f, ride ? 14 : 7);
            Stem(at, color);
            var size = held == points.Count - i ? 9f : 6.5f;
            DrawPrimitive([place + Vector2.Up * size, place + Vector2.Right * size, place + Vector2.Down * size, place + Vector2.Left * size], [color, color, color, color], []);
            written.Add(new(place - Vector2.One * 8, Vector2.One * 16));
            var (battery, charging, crossing, _) = Currents.Estimate(us, distance);
            time += ride ? charging + crossing : pace > 1 ? distance / pace : double.PositiveInfinity;
            from = at;
            var note = trouble is not null ? $"will be flown: {trouble}" : $"{(double.IsFinite(time) ? $"about {(int)time / 60}:{(int)time % 60:00}" : "engines out")}{(ride ? $", by current, {battery * 100:0}% of the battery" : "")}{Height(at, ", ")}";
            yield return (place, 7, $"{i + 1}", note, color, 2);
        }
    }

    /// <summary>A line to our own level, with a mark where it meets it.</summary>
    private void Stem(Vec3 at, Color color)
    {
        var (top, foot) = (PlaceOf(at), PlaceOf(Level(at)));
        if (top.DistanceTo(foot) < 4) return;
        DrawLine(top, foot, color with { A = color.A * 0.45f }, 1, true);
        Ring(Level(at), 5 / scale, color with { A = color.A * 0.6f }, 16);
    }

    /// <summary>A moon or a wreck, with its equator so that it looks round.</summary>
    private float Ball(Vec3 at, double radius, Color color)
    {
        var (place, size) = (PlaceOf(at), Mathf.Max(4, (float)(radius * scale)));
        if (size < 12) Stem(at, color);
        DrawCircle(place, size, Ui.Abyss.Lerp(color, 0.2f) with { A = 0.85f * color.A });
        DrawArc(place, size, 0, Mathf.Tau, 64, color, 1.2f, true);
        if (size > 12 && tilt < FromAbove)
            foreach (var turned in new[] { -0.5, 0, 0.5 })
                Ring(at + Vec3.Up * (radius * turned), radius * Math.Sqrt(1 - turned * turned), color with { A = 0.3f * color.A }, 48, nearHalf: true);
        return size;
    }

    /// <summary>A level circle in space.</summary>
    private void Ring(Vec3 middle, double radius, Color color, int sides = 128, float width = 1, bool nearHalf = false)
    {
        var line = new List<Vector2>();
        for (var i = 0; i <= sides; i++)
        {
            // The near half of a ball's circles runs along the lower edge of the view.
            var angle = (nearHalf ? Mathf.Pi : Mathf.Tau) * i / sides - (nearHalf ? turn : 0);
            line.Add(PlaceOf(middle + new Vec3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius));
        }
        DrawPolyline([.. line], color, width, true);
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
        // Written toward the contact, so that it is plain whose label it is.
        var side = chosen.End.X <= at.X ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        DrawString(font, chosen.Position + new Vector2(0, 14), name, side, box.X, 15, color);
        DrawString(font, chosen.Position + new Vector2(0, 30), note, side, box.X, 12, color with { A = color.A * 0.8f });
    }

    /// <summary>A small label that gives way to anything already written there.</summary>
    private void Mark(Vector2 at, string text, Color color)
    {
        var box = new Rect2(at - new Vector2(0, 11), ThemeDB.FallbackFont.GetStringSize(text, fontSize: 11));
        if (!new Rect2(Vector2.Zero, Size).Encloses(box) || written.Any(w => w.Intersects(box))) return;
        written.Add(box);
        Write(at, text, color, 11);
    }

    private static Vec3 Toward(double bearing) => new(Mathf.Sin(Mathf.DegToRad((float)bearing)), 0, -Mathf.Cos(Mathf.DegToRad((float)bearing)));

    /// <summary>What the circles mean, written last.</summary>
    private void Scales(Ship us)
    {
        var step = RingStep;
        foreach (var (range, name, color) in Reaches(us))
            foreach (var bearing in new[] { 145, 215, 110, 250, 180, 70, 290, 35, 325 })
            {
                var before = written.Count;
                if (range * scale > 12) Mark(PlaceOf(us.Position + Toward(bearing) * range) + new Vector2(4, 12), name, color with { A = 0.85f });
                if (written.Count > before) break;
            }
        for (var i = 1; i <= 8; i++) Mark(PlaceOf(us.Position + Toward(0) * (step * i)) + new Vector2(4, -4), $"{step * i / 1000:0} km", Ui.Dim with { A = 0.75f });
        for (var bearing = 0; bearing < 360; bearing += 30)
            Mark(PlaceOf(us.Position + Toward(bearing) * (step * 2.5)) + new Vector2(3, -3), $"{bearing:000}", Ui.Dim with { A = 0.55f });
    }

    /// <summary>How far our working weapons and our scans reach.</summary>
    private static IEnumerable<(double Range, string Name, Color Color)> Reaches(Ship us)
    {
        foreach (var (type, name) in new[] { (WeaponType.Beam, "beams"), (WeaponType.Pulse, "pulse guns"), (WeaponType.Torpedo, "torpedoes") })
            if (us.Weapons.Where(w => w.Works && w.Spec.Type == type).Select(w => w.Spec.Range).DefaultIfEmpty(0).Max() is > 0 and var range) yield return (range, name, Ui.Alarm);
        yield return (us.Spec.Sensors.ScanRange, "scan", new Color("#a98be8"));
    }

    /// <summary>Rings at round distances, bearings, and what is within reach, all at
    /// our own height.</summary>
    private void Circles(Ship us)
    {
        var step = RingStep;
        for (var i = 1; i <= 8; i++) Ring(us.Position, step * i, Ui.Line with { A = 0.75f });
        for (var bearing = 0; bearing < 360; bearing += 30)
            DrawLine(PlaceOf(us.Position + Toward(bearing) * step), PlaceOf(us.Position + Toward(bearing) * (step * 8)), Ui.Line with { A = 0.3f }, 1, true);
        foreach (var (range, _, color) in Reaches(us)) Ring(us.Position, range, color with { A = 0.45f }, width: 1.2f);
    }

    /// <summary>Where a ship will be if it goes on as it is.</summary>
    private void Course(Vec3 from, Vec3 velocity, Color color)
    {
        var (start, end) = (PlaceOf(from), PlaceOf(from + velocity * Foresight));
        if (start.DistanceTo(end) < 3) return;
        DrawLine(start, end, color with { A = 0.6f }, 1.4f, true);
        DrawCircle(end, 2.5f, color);
    }

    /// <summary>A ship: an arrowhead turned in space as the ship is.</summary>
    private void Arrowhead(Vec3 at, Rotation attitude, Color color, float size = 1)
    {
        var middle = PlaceOf(at);
        Vector2 Corner(double x, double y, double z) => middle + Flat(attitude.ToWorld(new Vec3(x, y, z))) * size;
        var (nose, left, right, tail, fin) = (Corner(0, 0, -13), Corner(-8, 0, 8), Corner(8, 0, 8), Corner(0, 0, 4), Corner(0, 5, 7));
        var dark = color.Darkened(0.35f);
        DrawPrimitive([nose, left, tail], [color, color, color], []);
        DrawPrimitive([nose, right, tail], [dark, dark, dark], []);
        DrawPolyline([nose, left, tail, right, nose], color, 1, true);
        DrawLine(tail, fin, color, 1.5f, true);
    }

    private void Write(Vector2 at, string text, Color color, int size) => DrawString(ThemeDB.FallbackFont, at, text, fontSize: size, modulate: color);
}
