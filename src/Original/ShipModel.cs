// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.RegularExpressions;
using FirstLight.Core;

namespace FirstLight.Original;

/// <summary>The model of one ship, turned our way and in the units of the scripts,
/// with what was read, what went wrong and what was left out.</summary>
public sealed class ShipModel
{
    /// <summary>Model files are a hundred times larger than the units the scripts
    /// and the game use. Measured over a whole mod.</summary>
    private const float ModelToScript = 0.01f;

    private readonly List<string> read = [], problems = [], skipped = [];
    private readonly string file;
    private byte[]? glb;

    private ShipModel(string file)
    {
        this.file = file;
        Nif = new NifFile(File.ReadAllBytes(file));
        Pieces = Named([.. Nif.Pieces().Select(Place)]);
        if (Pieces.Count == 0) throw new InvalidDataException("the model has no shapes that can be read. " + string.Join(" ", Nif.Notes.Take(3)));
    }

    public static ShipModel Read(string file) => new(file);

    public NifFile Nif { get; }
    public List<Piece> Pieces { get; }

    /// <summary>The model with its pictures as a GLB file. The pictures take a moment,
    /// so this is only done when asked for.</summary>
    public byte[] Glb => glb ??= Pack();

    /// <summary>What was read, what to check, and what was left out.</summary>
    public (IReadOnlyList<string> Read, IReadOnlyList<string> Problems, IReadOnlyList<string> Skipped) Notes
    {
        get { _ = Glb; return (read, problems, skipped); }
    }

    private byte[] Pack()
    {
        var (skins, skinOf) = Skins(file, Pieces, read, problems, skipped);
        read.Insert(0, $"The model: {Pieces.Count} parts, {Pieces.Sum(p => p.Corners.Length / 3):N0} triangles.");
        return GlbFile.Write(Pieces, skins, skinOf);
    }

    /// <summary>From +y ahead and +z up to our -z ahead and +y up.</summary>
    private static Vector3 Turned(Vector3 v) => new(v.X, v.Z, -v.Y);
    public static Vec3 Ours(Vector3 v) => new(Math.Round(v.X, 4), Math.Round(v.Z, 4), Math.Round(-v.Y, 4) + 0.0);

    /// <summary>A name as a short id, in small letters with dashes.</summary>
    public static string Slug(string name) => Regex.Replace(Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    private static Piece Place(Piece p) => p with
    {
        Points = [.. p.Points.Select(v => Turned(v * ModelToScript))], Normals = [.. p.Normals.Select(Turned)]
    };

    private static List<Piece> Named(List<Piece> pieces)
    {
        var used = new Dictionary<string, int>();
        return [.. pieces.Select(p =>
        {
            var name = Slug(p.Name) is { Length: > 0 } slug ? slug : "part";
            used[name] = used.GetValueOrDefault(name) + 1;
            return p with { Name = used[name] == 1 ? name : $"{name}-{used[name]}" };
        })];
    }

    private static (List<Skin>, List<int>) Skins(string modelFile, List<Piece> pieces, List<string> read, List<string> problems, List<string> skipped)
    {
        var skins = new List<Skin>();
        var known = new Dictionary<string, int>();
        var skinOf = new List<int>();
        var shiny = 0;
        foreach (var piece in pieces)
        {
            var key = piece.Texture?.ToLowerInvariant() ?? $"color {piece.Color}";
            if (!known.TryGetValue(key, out var index))
            {
                known[key] = index = skins.Count;
                var picture = piece.Texture is null ? null : Find(modelFile, piece.Texture, problems);
                if (piece.Texture is not null && picture is null) problems.Add($"The picture {piece.Texture} was not found or could not be read; that part is a plain color.");
                // The pictures named _glow hold the paint, with how much each spot
                // glows in their alpha.
                var glows = picture is { UsesAlpha: true } && piece.Texture!.Contains("_glow", StringComparison.OrdinalIgnoreCase);
                var shine = piece.Texture is null ? null : Find(modelFile, Regex.Replace(piece.Texture, @"(_glow)?(\.\w+)$", "_specular$2", RegexOptions.IgnoreCase), problems);
                if (shine is not null) shiny++;
                skins.Add(new($"skin-{index + 1}", piece.Color, picture?.ToPng(),
                    glows ? picture!.Select((r, g, b, a) => ((byte)(r * a / 255), (byte)(g * a / 255), (byte)(b * a / 255))).ToPng() : null,
                    shine?.Select((r, g, b, _) => { var s = Math.Max(r, Math.Max(g, b)); return ((byte)0, (byte)(215 - s * 0.55), (byte)(50 + s * 0.4)); }).ToPng()));
            }
            skinOf.Add(index);
            if (piece.Detail is not null && !skipped.Any(l => l.StartsWith("Second textures"))) skipped.Add("Second textures laid over the first (light maps or detail).");
        }
        read.Add($"{skins.Count(s => s.Paint is not null)} textures, {skins.Count(s => s.Lights is not null)} with glowing windows and lights, {shiny} with shine maps.");
        return (skins, skinOf);
    }

    private static Picture? Find(string modelFile, string name, List<string> problems)
    {
        var folder = Path.GetDirectoryName(modelFile)!;
        // The largest copy is best; mods keep them in folders by quality.
        var file = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f).Equals(Path.GetFileName(name.Replace('\\', '/')), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
        if (file is null) return null;
        try { return Picture.ReadTga(File.ReadAllBytes(file)); }
        catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException)
        {
            problems.Add($"{Path.GetFileName(file)}: {e.Message}");
            return null;
        }
    }

    /// <summary>The points of a beam bank. The original describes a bank as part of
    /// an oval around its position: as long as SetLength toward its front, as wide
    /// as SetWidth to its side, and open as far as its arc.</summary>
    public static List<Vector3> Strip(Hardpoint h, Vector3 ahead, Vector3 up)
    {
        var (wide, length) = ((float)h.Number("SetWidth"), (float)h.Number("SetLength"));
        if (Math.Max(wide, length) < 0.03) return [h.Position];
        var (from, to) = h.Arc("SetArcWidthAngles");
        var side = Vector3.Cross(ahead, up);
        var count = (int)Math.Clamp((to - from) / 30, 2, 12) * 2; // even, so that there is a middle
        return [.. Enumerable.Range(0, count + 1).Select(i => (from + (to - from) * i / count) * Math.PI / 180)
            .Select(angle => h.Position + ahead * length * (float)Math.Cos(angle) + side * wide * (float)Math.Sin(angle))];
    }
}
