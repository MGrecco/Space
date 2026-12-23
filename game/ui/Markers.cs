// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>Brackets around everything on sensors, with names and distances, and
/// arrows at the edge for what is out of view.</summary>
public partial class Markers(SpaceView space, World world) : Control
{
    private const float Reach = 34; // how near a click must be

    public override void _Process(double delta) => QueueRedraw();

    /// <summary>What is under a point on screen, if anything.</summary>
    public string? At(Vector2 point) =>
        Contacts().Select(c => (c.Id, Distance: OnScreen(c) is { } at ? at.DistanceTo(point) : float.MaxValue))
            .Where(c => c.Distance < Reach).OrderBy(c => c.Distance).Select(c => c.Id).FirstOrDefault();

    private IEnumerable<ISpaceObject> Contacts()
    {
        var us = world.FindShip(Sandbox.Player)!;
        return us.Contacts.Where(c => c.InRange).Select(c => world.Find(c.Id)).OfType<ISpaceObject>();
    }

    private Vector2? OnScreen(ISpaceObject thing) =>
        space.PlaceOf(thing.Id) is { } at && !space.Camera.IsPositionBehind(at) ? space.Camera.UnprojectPosition(at) : null;

    public override void _Draw()
    {
        var us = world.FindShip(Sandbox.Player)!;
        if (us.Destroyed) return;
        var font = ThemeDB.FallbackFont;
        foreach (var thing in Contacts())
        {
            var chosen = us.Target == thing.Id;
            var color = thing is Ship ? Ui.Twilight : Ui.Dim;
            if (chosen) color = Ui.Alarm;
            var label = $"{Callouts.Name(world, thing.Id)}  {Kilometers(us.Position.DistanceTo(thing.Position) - thing.Radius)}";
            var frame = GetRect().Grow(-46);
            frame.End = frame.End with { Y = frame.End.Y - StationPanels.Height };
            if (OnScreen(thing) is { } at && frame.HasPoint(at))
            {
                var distance = Mathf.Max(space.PlaceOf(thing.Id)!.Value.DistanceTo(space.Camera.Position), 0.1f);
                var half = Mathf.Clamp((float)thing.Radius / SpaceView.MetersPerUnit / distance * Size.Y, 12, 90);
                if (chosen || thing.Radius < 1000) Bracket(at, half, color, chosen ? 2 : 1);
                DrawString(font, at + new Vector2(half + 8, 4), label, fontSize: 14, modulate: color);
            }
            else if (chosen || thing is Ship) Arrow(thing, frame, color, label, font);
        }
    }

    private void Bracket(Vector2 c, float r, Color color, float width)
    {
        foreach (var (x, y) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
        {
            var corner = c + new Vector2(x, y) * r;
            DrawPolyline([corner - new Vector2(0, y * r * 0.4f), corner, corner - new Vector2(x * r * 0.4f, 0)], color, width, true);
        }
    }

    private void Arrow(ISpaceObject thing, Rect2 frame, Color color, string label, Font font)
    {
        // Which way to turn to see it, as seen from the camera.
        var local = space.Camera.ToLocal(space.PlaceOf(thing.Id) ?? Vector3.Zero);
        var direction = new Vector2(local.X, -local.Y);
        direction = direction.Length() < 0.001f ? Vector2.Down : direction.Normalized();
        var middle = frame.GetCenter();
        var k = Mathf.Min(frame.Size.X / 2 / Mathf.Max(Mathf.Abs(direction.X), 0.001f), frame.Size.Y / 2 / Mathf.Max(Mathf.Abs(direction.Y), 0.001f));
        var tip = middle + direction * k;
        var across = direction.Orthogonal() * 8;
        DrawColoredPolygon([tip, tip - direction * 16 + across, tip - direction * 16 - across], color);
        var width = font.GetStringSize(label, fontSize: 14).X;
        var at = tip - direction * 30 + new Vector2(direction.X > 0 ? -width : 0, 5);
        DrawString(font, at, label, fontSize: 14, modulate: color);
    }

    public static string Kilometers(double meters) => $"{Math.Max(0, meters) / 1000:0.0} km";
}
