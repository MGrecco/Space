// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;

namespace FirstLight.Game;

/// <summary>Builds ship parts from outlines and cross-sections. Everything is in
/// the ship's own units, so damage can be placed on any part of it.</summary>
public sealed class MeshBuilder
{
    private readonly SurfaceTool tool = new();
    private Color paint = Colors.White;
    private Vector2 finish = new(0, 1);

    public MeshBuilder() => tool.Begin(Mesh.PrimitiveType.Triangles);

    /// <summary>Sets the paint for what follows, how strongly it glows, and
    /// whether it is laid in plates.</summary>
    public MeshBuilder Paint(string color, float glow = 0, float plated = 1)
    {
        paint = new Color(color).SrgbToLinear();
        finish = new(glow, plated);
        return this;
    }

    /// <summary>One cross-section of a hull: where along the ship, its size, how
    /// high it sits, its shape (2 is an ellipse, more is boxier), and how far to
    /// starboard of the middle it is.</summary>
    public readonly record struct Ring(float Z, float Wide, float High, float Lift = 0, float Shape = 2, float Side = 0);

    /// <summary>A hull skinned over cross-sections from bow to stern. Flat gives
    /// it hard edges, as cast armor has.</summary>
    public MeshBuilder Hull(int sides, bool flat, params Ring[] rings)
    {
        var points = rings.Select(r => Enumerable.Range(0, sides).Select(i =>
        {
            var angle = Mathf.Tau * (i + 0.5f) / sides;
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            var power = 2 / r.Shape;
            return new Vector3(Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), power) * r.Wide + r.Side, Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), power) * r.High + r.Lift, r.Z);
        }).ToArray()).ToArray();

        Vector3 Smooth(int ring, int side)
        {
            var along = points[Math.Min(ring + 1, rings.Length - 1)][side] - points[Math.Max(ring - 1, 0)][side];
            var around = points[ring][(side + 1) % sides] - points[ring][(side + sides - 1) % sides];
            var normal = along.Cross(around).Normalized();
            var outward = points[ring][side] - new Vector3(rings[ring].Side, rings[ring].Lift, points[ring][side].Z);
            return normal.Dot(outward) < 0 ? -normal : normal;
        }

        for (var r = 0; r < rings.Length - 1; r++)
            for (var i = 0; i < sides; i++)
            {
                var j = (i + 1) % sides;
                Vector3 a = points[r][i], b = points[r][j], c = points[r + 1][j], d = points[r + 1][i];
                if (flat) Quad(a, b, c, d, new Vector3((rings[r].Side + rings[r + 1].Side) / 2, (rings[r].Lift + rings[r + 1].Lift) / 2, (rings[r].Z + rings[r + 1].Z) / 2));
                else
                {
                    Vector3 na = Smooth(r, i), nb = Smooth(r, j), nc = Smooth(r + 1, j), nd = Smooth(r + 1, i);
                    Triangle(a, b, c, na, nb, nc);
                    Triangle(a, c, d, na, nc, nd);
                }
            }
        foreach (var (ring, way) in new[] { (0, Vector3.Forward), (rings.Length - 1, Vector3.Back) })
            for (var i = 1; i < sides - 1; i++) Triangle(points[ring][0], points[ring][i], points[ring][i + 1], way, way, way);
        return this;
    }

    /// <summary>A slab cut to an outline, with beveled edges. The outline is drawn
    /// in x and y; the slab is centered on z and then moved into place.</summary>
    public MeshBuilder Slab(Vector2[] outline, float thick, float bevel, Transform3D place)
    {
        var middle = outline.Aggregate((a, b) => a + b) / outline.Length;
        var inner = outline.Select(p => p + (middle - p).Normalized() * Mathf.Min(bevel, p.DistanceTo(middle) * 0.5f)).ToArray();
        var half = thick / 2;
        var core = place * new Vector3(middle.X, middle.Y, 0);
        var faces = Geometry2D.TriangulatePolygon(inner);
        foreach (var side in new[] { -1f, 1f })
        {
            var way = (place.Basis * new Vector3(0, 0, side)).Normalized();
            Vector3 Inner(int i) => place * new Vector3(inner[i].X, inner[i].Y, side * half);
            for (var i = 0; i < faces.Length; i += 3) Triangle(Inner(faces[i]), Inner(faces[i + 1]), Inner(faces[i + 2]), way, way, way);
            for (var i = 0; i < outline.Length; i++)
            {
                var j = (i + 1) % outline.Length;
                Quad(Inner(i), Inner(j), Edge(j, side), Edge(i, side), core);
            }
        }
        for (var i = 0; i < outline.Length; i++)
        {
            var j = (i + 1) % outline.Length;
            Quad(Edge(i, -1), Edge(j, -1), Edge(j, 1), Edge(i, 1), core);
        }
        return this;

        Vector3 Edge(int i, float side) => place * new Vector3(outline[i].X, outline[i].Y, side * Mathf.Max(half - bevel, half * 0.3f));
    }

    public MeshBuilder Box(Vector3 at, Vector3 size, Basis? turn = null, float bevel = 0.02f)
    {
        float x = size.X / 2, y = size.Y / 2;
        return Slab([new(-x, -y), new(x, -y), new(x, y), new(-x, y)], size.Z, Mathf.Min(bevel, Mathf.Min(size.X, Mathf.Min(size.Y, size.Z)) * 0.3f), new(turn ?? Basis.Identity, at));
    }

    /// <summary>A round bar, cone or ring of pipe between two points.</summary>
    public MeshBuilder Rod(Vector3 from, Vector3 to, float start, float end, int sides = 12, bool capped = true)
    {
        var way = (to - from).Normalized();
        var x = way.Cross(Mathf.Abs(way.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
        var y = way.Cross(x);
        for (var i = 0; i < sides; i++)
        {
            Vector3 a = Around(i), b = Around(i + 1);
            Triangle(from + a * start, from + b * start, to + b * end, a, b, b);
            Triangle(from + a * start, to + b * end, to + a * end, a, b, a);
            if (!capped) continue;
            Triangle(from, from + a * start, from + b * start, -way, -way, -way);
            Triangle(to, to + a * end, to + b * end, way, way, way);
        }
        return this;

        Vector3 Around(int i) => x * Mathf.Cos(Mathf.Tau * i / sides) + y * Mathf.Sin(Mathf.Tau * i / sides);
    }

    public MeshBuilder Ball(Vector3 at, float radius, int sides = 20)
    {
        for (var v = 0; v < sides / 2; v++)
            for (var u = 0; u < sides; u++)
            {
                Vector3 a = On(u, v), b = On(u + 1, v), c = On(u + 1, v + 1), d = On(u, v + 1);
                Triangle(at + a * radius, at + b * radius, at + c * radius, a, b, c);
                Triangle(at + a * radius, at + c * radius, at + d * radius, a, c, d);
            }
        return this;

        Vector3 On(int u, int v)
        {
            float a = Mathf.Tau * u / sides, b = Mathf.Pi * v / (sides / 2);
            return new(Mathf.Cos(a) * Mathf.Sin(b), Mathf.Cos(b), Mathf.Sin(a) * Mathf.Sin(b));
        }
    }

    public MeshInstance3D Finish(string name, Material material) => new() { Name = name, Mesh = tool.Commit(), MaterialOverride = material };

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside)
    {
        var normal = (c - a).Cross(d - b).Normalized();
        if (normal.Dot((a + b + c + d) / 4 - inside) < 0) normal = -normal;
        Triangle(a, b, c, normal, normal, normal);
        Triangle(a, c, d, normal, normal, normal);
    }

    private void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
    {
        // The engine shows the side from which the corners run clockwise.
        if ((b - a).Cross(c - a).Dot(na + nb + nc) > 0) (b, c, nb, nc) = (c, b, nc, nb);
        foreach (var (point, normal) in new[] { (a, na), (b, nb), (c, nc) })
        {
            tool.SetColor(paint);
            tool.SetUV(finish);
            tool.SetUV2(finish);
            tool.SetNormal(normal);
            tool.AddVertex(point);
        }
    }
}
