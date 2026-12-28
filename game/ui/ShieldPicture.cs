// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>A ship's shields and hull at a glance: seen from above, with the
/// upper and lower shields as bars beside it.</summary>
public partial class ShieldPicture : Control
{
    private Ship? ship;

    public ShieldPicture() => CustomMinimumSize = new(122, 104);

    public void Show(Ship? shown)
    {
        ship = shown;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (ship is null) return;
        // Drawn at 150 by 128, then fitted to the room there is.
        DrawSetTransform(Vector2.Zero, 0, Vector2.One * Mathf.Min(Size.X / 150, Size.Y / 128));
        var c = new Vector2(62, 64);
        // Arcs run clockwise from starboard, as angles do on screen.
        foreach (var (side, middle) in new[] { (Facing.Front, -90f), (Facing.Right, 0f), (Facing.Rear, 90f), (Facing.Left, 180f) })
            DrawArc(c, 52, Mathf.DegToRad(middle - 40), Mathf.DegToRad(middle + 40), 20, Shade(side), 7, true);
        Bar(new(132, 14), Facing.Top);
        Bar(new(132, 70), Facing.Bottom);

        var hull = (float)(ship.Hull / ship.Spec.Hull);
        Vector2[] outline = [c + new Vector2(0, -34), c + new Vector2(13, 6), c + new Vector2(9, 32), c + new Vector2(-9, 32), c + new Vector2(-13, 6)];
        DrawColoredPolygon(outline, Health(hull) with { A = 0.75f });
    }

    private void Bar(Vector2 at, Facing side)
    {
        var part = Share(side);
        DrawRect(new(at, 9, 44), Ui.Line);
        DrawRect(new(at.X, at.Y + 44 * (1 - part), 9, 44 * part), Shade(side));
    }

    private float Share(Facing side) =>
        ship!.Spec.Shields.Strength[side] > 0 ? (float)(ship.Shields[(int)side] / ship.Spec.Shields.Strength[side]) : 0;

    private Color Shade(Facing side)
    {
        if (ship!.ShieldsDown[(int)side]) return Ui.Alarm with { A = 0.5f };
        var color = Health(Share(side));
        return ship.ShieldsRaised ? color : color with { A = 0.25f };
    }

    public static Color Health(float share) =>
        share > 0.5f ? Ui.Twilight.Lerp(Ui.Current, (share - 0.5f) * 2) : Ui.Alarm.Lerp(Ui.Twilight, share * 2);
}
