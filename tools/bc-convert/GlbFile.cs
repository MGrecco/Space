// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;

namespace FirstLight.BcConvert;

/// <summary>How a piece is painted: its color, and pictures as PNG files.</summary>
internal sealed record Skin(string Name, Vector3 Color, byte[]? Paint, byte[]? Lights, byte[]? Finish);

/// <summary>Writes a GLB file: a description in JSON, then all the numbers and
/// pictures it refers to.</summary>
internal static class GlbFile
{
    public static byte[] Write(IReadOnlyList<Piece> pieces, IReadOnlyList<Skin> skins, IReadOnlyList<int> skinOf)
    {
        using var body = new MemoryStream();
        JsonArray views = [], accessors = [], meshes = [], nodes = [], materials = [], images = [], textures = [];

        int View(byte[] bytes)
        {
            while (body.Length % 4 != 0) body.WriteByte(0);
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = body.Length, ["byteLength"] = bytes.Length });
            body.Write(bytes);
            return views.Count - 1;
        }
        int Accessor(byte[] bytes, int count, int type, string shape, JsonObject? limits = null)
        {
            var accessor = limits ?? [];
            accessor["bufferView"] = View(bytes);
            (accessor["componentType"], accessor["count"], accessor["type"]) = (type, count, shape);
            accessors.Add(accessor);
            return accessors.Count - 1;
        }
        JsonObject Texture(byte[] png)
        {
            images.Add(new JsonObject { ["bufferView"] = View(png), ["mimeType"] = "image/png" });
            textures.Add(new JsonObject { ["source"] = images.Count - 1 });
            return new JsonObject { ["index"] = textures.Count - 1 };
        }

        foreach (var skin in skins)
        {
            var surface = new JsonObject { ["baseColorFactor"] = new JsonArray(skin.Paint is null ? skin.Color.X : 1, skin.Paint is null ? skin.Color.Y : 1, skin.Paint is null ? skin.Color.Z : 1, 1) };
            if (skin.Paint is not null) surface["baseColorTexture"] = Texture(skin.Paint);
            (surface["metallicFactor"], surface["roughnessFactor"]) = skin.Finish is null ? (0.35, 0.5) : (1, 1);
            if (skin.Finish is not null) surface["metallicRoughnessTexture"] = Texture(skin.Finish);
            var material = new JsonObject { ["name"] = skin.Name, ["pbrMetallicRoughness"] = surface };
            if (skin.Lights is not null) (material["emissiveTexture"], material["emissiveFactor"]) = (Texture(skin.Lights), new JsonArray(1, 1, 1));
            materials.Add(material);
        }
        for (var i = 0; i < pieces.Count; i++)
        {
            var p = pieces[i];
            var (least, most) = (p.Points.Aggregate(Vector3.Min), p.Points.Aggregate(Vector3.Max));
            var limits = new JsonObject { ["min"] = new JsonArray(least.X, least.Y, least.Z), ["max"] = new JsonArray(most.X, most.Y, most.Z) };
            var attributes = new JsonObject
            {
                ["POSITION"] = Accessor(Bytes(p.Points.SelectMany(v => new[] { v.X, v.Y, v.Z })), p.Points.Length, 5126, "VEC3", limits),
                ["NORMAL"] = Accessor(Bytes(p.Normals.SelectMany(v => new[] { v.X, v.Y, v.Z })), p.Normals.Length, 5126, "VEC3"),
                ["TEXCOORD_0"] = Accessor(Bytes(p.Uvs.SelectMany(v => new[] { v.X, v.Y })), p.Uvs.Length, 5126, "VEC2"),
            };
            var corners = Accessor([.. p.Corners.SelectMany(c => BitConverter.GetBytes((uint)c))], p.Corners.Length, 5125, "SCALAR");
            meshes.Add(new JsonObject { ["name"] = p.Name, ["primitives"] = new JsonArray(new JsonObject { ["attributes"] = attributes, ["indices"] = corners, ["material"] = skinOf[i] }) });
            nodes.Add(new JsonObject { ["name"] = p.Name, ["mesh"] = i });
        }
        while (body.Length % 4 != 0) body.WriteByte(0);
        var json = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "First Light bc-convert" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray([.. Enumerable.Range(0, nodes.Count).Select(i => (JsonNode)i)]) }),
            ["nodes"] = nodes, ["meshes"] = meshes, ["materials"] = materials, ["accessors"] = accessors, ["bufferViews"] = views,
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = body.Length }),
        };
        if (images.Count > 0) (json["images"], json["textures"]) = (images, textures);

        var text = Encoding.UTF8.GetBytes(json.ToJsonString());
        text = [.. text, .. Enumerable.Repeat((byte)' ', (4 - text.Length % 4) % 4)];
        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write("glTF"u8);
        writer.Write(2);
        writer.Write((int)(12 + 8 + text.Length + 8 + body.Length));
        writer.Write(text.Length);
        writer.Write("JSON"u8);
        writer.Write(text);
        writer.Write((int)body.Length);
        writer.Write("BIN\0"u8);
        writer.Write(body.ToArray());
        return file.ToArray();
    }

    private static byte[] Bytes(IEnumerable<float> numbers) => [.. numbers.SelectMany(BitConverter.GetBytes)];
}
