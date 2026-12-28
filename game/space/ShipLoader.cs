// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>
/// Loads ships from their packages while the game runs. Whatever a model brings,
/// it is given the ship shader, so that damage shows on it. A mesh named after a
/// section in ship.json can break off; everything else is the hull.
/// </summary>
public static class ShipLoader
{
    /// <summary>Where packages are looked for: a folder named with --content=, the
    /// player's own folder, and the game's.</summary>
    public static IReadOnlyList<string> Folders() => Folders("packages", "--content=");

    /// <summary>Where mission files are looked for.</summary>
    public static IReadOnlyList<string> MissionFolders() => Folders("missions", "--missions=");

    private static List<string> Folders(string kind, string option)
    {
        var folders = OS.GetCmdlineUserArgs().Where(a => a.StartsWith(option)).Select(a => a[option.Length..]).ToList();
        folders.Add(OS.GetUserDataDir().PathJoin(kind));
        if (OS.HasFeature("editor"))
        {
            var project = ProjectSettings.GlobalizePath("res://").PathJoin("..");
            folders.Add(Path.GetFullPath(project.PathJoin($"content/{kind}")));
            if (kind == "packages") folders.Add(Path.GetFullPath(project.PathJoin("local-test-models")));
        }
        else
        {
            // Beside the program; in a Mac app, among its resources.
            var program = OS.GetExecutablePath().GetBaseDir();
            folders.Add(Path.GetFullPath(program.PathJoin(OS.HasFeature("macos") ? $"../Resources/content/{kind}" : $"content/{kind}")));
        }
        return folders;
    }

    /// <summary>Models come in any units, so each is resized to this reach. Burns,
    /// fires and debris are then in proportion on every ship.</summary>
    public const float Reach = 3.3f;

    /// <summary>The pieces of a ship's model, by name, and the materials they use.</summary>
    public sealed record Model(Dictionary<string, MeshInstance3D> Pieces, List<ShaderMaterial> Materials);

    public static Model Load(ShipPackage package)
    {
        var document = new GltfDocument();
        var state = new GltfState();
        if (document.AppendFromFile(package.ModelPath, state) != Error.Ok || document.GenerateScene(state) is not Node3D scene)
            throw new ContentException($"Package \"{package.Info.Id}\"", ["the model cannot be read as a GLB file"]);

        var sections = (package.Ship.Sections ?? []).Select(s => s.Id).ToHashSet();
        var materials = new Dictionary<Material, ShaderMaterial>();
        var tools = new Dictionary<(string Piece, ShaderMaterial Material), SurfaceTool>();
        var resize = Reach / (float)package.Ship.Radius;
        Gather(scene, new Transform3D(Basis.Identity.Scaled(Vector3.One * resize), Vector3.Zero), "hull");
        scene.Free();
        if (tools.Count == 0) throw new ContentException($"Package \"{package.Info.Id}\"", ["the model has no meshes in it"]);

        var pieces = new Dictionary<string, MeshInstance3D>();
        foreach (var ((piece, material), tool) in tools)
        {
            if (!pieces.TryGetValue(piece, out var mesh)) pieces[piece] = mesh = new MeshInstance3D { Name = piece, Mesh = new ArrayMesh() };
            tool.SetMaterial(material);
            tool.Commit((ArrayMesh)mesh.Mesh);
        }
        foreach (var missing in sections.Where(s => !pieces.ContainsKey(s))) GD.PushWarning($"{package.Info.Id}: the model has no part named \"{missing}\", so that section cannot be seen breaking off.");
        return new Model(pieces, [.. materials.Values]);

        void Gather(Node3D node, Transform3D parent, string piece)
        {
            var here = parent * node.Transform;
            if (sections.Contains(node.Name)) piece = node.Name;
            if (node is MeshInstance3D { Mesh: { } mesh })
                for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                {
                    var source = mesh.SurfaceGetMaterial(i) ?? new StandardMaterial3D();
                    if (!materials.TryGetValue(source, out var material)) materials[source] = material = Dress(source, package.Ship.Look ?? new(), resize);
                    if (!tools.TryGetValue((piece, material), out var tool))
                    {
                        tools[(piece, material)] = tool = new SurfaceTool();
                        tool.Begin(Mesh.PrimitiveType.Triangles);
                    }
                    // Everything is moved into the ship's own space, where damage is placed.
                    tool.AppendFrom(mesh, i, here);
                }
            foreach (var child in node.GetChildren().OfType<Node3D>()) Gather(child, here, piece);
        }
    }

    /// <summary>The ship shader, set up from what the model's own material says.
    /// Materials named "plating" are painted by their vertex colors.</summary>
    private static ShaderMaterial Dress(Material source, LookSpec look, float resize)
    {
        var hull = ShipModels.HullMaterial((float)look.Windows, look.WindowLight, (float)look.Plate * resize);
        if (source is not StandardMaterial3D standard || source.ResourceName.StartsWith("plating")) return hull;
        hull.SetShaderParameter("textured", true);
        hull.SetShaderParameter("skin", standard.AlbedoTexture ?? Plain(standard.AlbedoColor));
        if (standard.EmissionEnabled) hull.SetShaderParameter("lights", standard.EmissionTexture ?? Plain(standard.Emission));
        hull.SetShaderParameter("finish", standard.RoughnessTexture ?? Plain(new Color(0, standard.Roughness, standard.Metallic)));
        return hull;
    }

    private static ImageTexture Plain(Color color)
    {
        var image = Image.CreateEmpty(1, 1, false, Image.Format.Rgb8);
        image.SetPixel(0, 0, color);
        return ImageTexture.CreateFromImage(image);
    }
}
