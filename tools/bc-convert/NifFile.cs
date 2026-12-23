// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;

namespace FirstLight.BcConvert;

/// <summary>One textured piece of a model, already moved to its place on the ship.</summary>
internal sealed record Piece(string Name, Vector3[] Points, Vector3[] Normals, Vector2[] Uvs, int[] Corners, string? Texture, string? Detail, Vector3 Color);

/// <summary>
/// Reads the NIF files Bridge Commander uses, format version 3.1. A file is a list
/// of records, each with its type, a number other records refer to it by, and its
/// fields. Records that do not matter for the shape are skipped and reported.
/// </summary>
internal sealed class NifFile
{
    private readonly byte[] data;
    private int at;
    private readonly Dictionary<uint, object> records = [];
    private uint root;

    /// <summary>Kinds of record that were skipped, and how many.</summary>
    public SortedDictionary<string, int> Skipped { get; } = new(StringComparer.Ordinal);
    public List<string> Notes { get; } = [];

    private sealed record Node(string Name, Matrix4x4 Place, uint[] Properties, uint[] Children, uint Shape = 0);
    private sealed record Shape(Vector3[] Points, Vector3[] Normals, Vector2[][] Uvs, int[] Corners);
    private sealed record TextureLink(uint Image);
    private sealed record MultiTexture(uint[] Images);
    private sealed record Image(string? File);
    private sealed record Paint(Vector3 Color);

    public NifFile(byte[] data)
    {
        this.data = data;
        var header = Encoding.Latin1.GetString(data, 0, Math.Min(data.Length, 64));
        if (!header.StartsWith("NetImmerse File Format, Version 3.1\n"))
            throw new InvalidDataException($"this is not a NIF 3.1 file; it begins \"{header.Split('\n')[0]}\"");
        for (var lines = 0; lines < 4; at++) if (data[at] == '\n') lines++;
        while (at < data.Length)
        {
            var start = at;
            var type = Text();
            if (type == "End Of File") break;
            if (type == "Top Level Object") { type = Text(); root = BitConverter.ToUInt32(data, at); }
            Record(type, start);
        }
    }

    private void Record(string type, int start)
    {
        var begin = at;
        var id = UInt();
        try
        {
            object? record = type switch
            {
                "NiNode" => ReadNode(),
                "NiTriShape" => ReadShape(),
                "NiTriShapeData" => ReadShapeData(),
                "NiTextureProperty" => ReadTexture(),
                "NiMultiTextureProperty" => ReadMultiTexture(),
                "NiImage" => ReadImage(),
                "NiMaterialProperty" => ReadMaterial(),
                "NiTextureModeProperty" => Pass(4 + 4 + 4 + 2 + 4),
                "NiVertexColorProperty" => Pass(4 + 4 + 4 + 2 + 8),
                "NiZBufferProperty" => Pass(4 + 4 + 4 + 2),
                "NiAlphaProperty" => Pass(4 + 4 + 4 + 2 + 1),
                _ => null
            };
            if (record is not null && AtRecord()) { records[id] = record; return; }
            if (record is not null) throw new InvalidDataException("it did not end where the next record begins");
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            Notes.Add($"A {type} record at byte {start} could not be read ({e.Message}).");
        }
        Skipped[type] = Skipped.GetValueOrDefault(type) + 1;
        at = begin;
        while (at < data.Length && !AtRecord()) at++;
    }

    /// <summary>True if a record of any kind begins here.</summary>
    private bool AtRecord()
    {
        if (at == data.Length) return true;
        if (at + 8 > data.Length) return false;
        var length = BitConverter.ToInt32(data, at);
        if (length is < 5 or > 40 || at + 4 + length > data.Length) return false;
        var name = data.AsSpan(at + 4, length);
        if (name.SequenceEqual("End Of File"u8)) return true;
        if (!name.StartsWith("Ni"u8) || name[2] is < (byte)'A' or > (byte)'Z') return false;
        foreach (var c in name) if (!char.IsAsciiLetterOrDigit((char)c)) return false;
        return true;
    }

    // ---- Records ----

    /// <summary>The start of a node or shape: name, place and properties.</summary>
    private (string Name, Matrix4x4 Place, uint[] Properties) ReadPlaced()
    {
        var name = Text();
        at += 8; // extra data, controller
        at += 2; // flags
        var move = Vector();
        var r = Floats(9);
        var scale = Float();
        Vector(); // velocity
        var properties = Links();
        if (UInt() != 0) throw new InvalidDataException("it has a bounding volume, which is not supported");
        // Rows and columns: the file stores the matrix for column vectors.
        var turn = new Matrix4x4(r[0], r[3], r[6], 0, r[1], r[4], r[7], 0, r[2], r[5], r[8], 0, 0, 0, 0, 1);
        return (name, Matrix4x4.CreateScale(scale) * turn * Matrix4x4.CreateTranslation(move), properties);
    }

    private Node ReadNode()
    {
        var (name, place, properties) = ReadPlaced();
        var children = Links();
        Links(); // lights that shine on it
        return new(name, place, properties, children);
    }

    private Node ReadShape()
    {
        var (name, place, properties) = ReadPlaced();
        return new(name, place, properties, [], UInt());
    }

    private Shape ReadShapeData()
    {
        var count = UShort();
        var points = UInt() != 0 ? Vectors(count) : throw new InvalidDataException("the shape has no points");
        var normals = UInt() != 0 ? Vectors(count) : [];
        at += 16; // middle and radius
        if (UInt() != 0) at += count * 16; // vertex colors
        var sets = UShort() & 63;
        UInt(); // whether there are any
        var uvs = new Vector2[sets][];
        for (var s = 0; s < sets; s++) uvs[s] = [.. Enumerable.Range(0, count).Select(_ => new Vector2(Float(), Float()))];
        var triangles = UShort();
        var corners = new int[UInt()];
        if (corners.Length != triangles * 3) throw new InvalidDataException("the triangle counts disagree");
        for (var i = 0; i < corners.Length; i++) corners[i] = UShort();
        for (int g = 0, groups = UShort(); g < groups; g++)
        {
            var members = UShort(); // read first: it moves the position itself
            at += members * 2;
        }
        if (corners.Any(c => c >= count)) throw new InvalidDataException("a triangle uses a point that does not exist");
        return new(points, normals, uvs, corners);
    }

    private TextureLink ReadTexture()
    {
        Text();
        at += 10;
        return new(UInt());
    }

    private MultiTexture ReadMultiTexture()
    {
        Text();
        at += 10;
        var images = new uint[UInt()];
        for (var i = 0; i < images.Length; i++)
        {
            if (UInt() == 0) continue;
            images[i] = UInt();
            at += 4 + 4 + 4 + 6; // clamp, filter, uv set, and three settings
        }
        return new(images);
    }

    private Image ReadImage()
    {
        if (data[at++] != 0) { var file = Text(); at += 8; return new(file); }
        at += 12;
        return new((string?)null);
    }

    private Paint ReadMaterial()
    {
        Text();
        at += 10;
        Vector();
        var color = Vector();
        at += 32;
        return new(color);
    }

    private object Pass(int bytes)
    {
        // The name is first and may be of any length; the size given allows for none.
        var name = BitConverter.ToInt32(data, at);
        at += bytes + name;
        return this;
    }

    // ---- What the model contains ----

    public List<Piece> Pieces()
    {
        var pieces = new List<Piece>();
        Walk(root, Matrix4x4.Identity, []);
        return pieces;

        void Walk(uint id, Matrix4x4 parent, uint[] inherited)
        {
            if (!records.TryGetValue(id, out var record) || record is not Node node) return;
            var place = node.Place * parent;
            uint[] properties = [.. node.Properties, .. inherited]; // the nearest one counts
            if (node.Shape != 0 && records.GetValueOrDefault(node.Shape) is Shape shape && shape.Corners.Length > 0)
            {
                var found = properties.Select(p => records.GetValueOrDefault(p)).ToList();
                string? File(uint image) => (records.GetValueOrDefault(image) as Image)?.File;
                var multi = found.OfType<MultiTexture>().FirstOrDefault()?.Images.Select(File).OfType<string>().ToList();
                var texture = found.OfType<TextureLink>().Select(t => File(t.Image)).FirstOrDefault(f => f is not null) ?? multi?.FirstOrDefault();
                Matrix4x4.Invert(place, out var back);
                var forNormals = Matrix4x4.Transpose(back);
                var points = shape.Points.Select(p => Vector3.Transform(p, place)).ToArray();
                var normals = shape.Normals.Length > 0 ? shape.Normals.Select(n => Vector3.Normalize(Vector3.TransformNormal(n, forNormals))).ToArray() : Flat(points, shape.Corners);
                pieces.Add(new(node.Name, points, normals, shape.Uvs.Length > 0 ? shape.Uvs[0] : new Vector2[points.Length], shape.Corners,
                    texture, multi?.FirstOrDefault(m => m != texture), found.OfType<Paint>().FirstOrDefault()?.Color ?? Vector3.One));
            }
            foreach (var child in node.Children) Walk(child, place, properties);
        }
    }

    private static Vector3[] Flat(Vector3[] points, int[] corners)
    {
        var normals = new Vector3[points.Length];
        for (var i = 0; i < corners.Length; i += 3)
        {
            var n = Vector3.Cross(points[corners[i + 1]] - points[corners[i]], points[corners[i + 2]] - points[corners[i]]);
            for (var k = 0; k < 3; k++) normals[corners[i + k]] += n;
        }
        return [.. normals.Select(n => n.LengthSquared() > 0 ? Vector3.Normalize(n) : Vector3.UnitZ)];
    }

    // ---- Fields ----

    private uint UInt() { at += 4; return BitConverter.ToUInt32(data, at - 4); }
    private ushort UShort() { at += 2; return BitConverter.ToUInt16(data, at - 2); }
    private float Float() { at += 4; return BitConverter.ToSingle(data, at - 4); }
    private float[] Floats(int count) => [.. Enumerable.Range(0, count).Select(_ => Float())];
    private Vector3 Vector() => new(Float(), Float(), Float());
    private Vector3[] Vectors(int count) => [.. Enumerable.Range(0, count).Select(_ => Vector())];
    private uint[] Links() => UInt() is < 100000 and var count ? [.. Enumerable.Range(0, (int)count).Select(_ => UInt())] : throw new InvalidDataException("a list is impossibly long");

    private string Text()
    {
        var length = BitConverter.ToInt32(data, at);
        if (length < 0 || length > 4096 || at + 4 + length > data.Length) throw new InvalidDataException("a name is impossibly long");
        at += 4 + length;
        return Encoding.Latin1.GetString(data, at - length, length);
    }
}
