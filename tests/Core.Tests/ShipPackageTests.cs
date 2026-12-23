// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public sealed class ShipPackageTests : IDisposable
{
    private static readonly string Shipped = Path.Combine(AppContext.BaseDirectory, "packages");
    private readonly string folder = Directory.CreateTempSubdirectory("first-light-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>Works on a copy of the game's own packages.</summary>
    public ShipPackageTests()
    {
        foreach (var file in Directory.GetFiles(Shipped, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(folder, Path.GetRelativePath(Shipped, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }

    private void Change(string file, string from, string to)
    {
        var path = Path.Combine(folder, file);
        var text = File.ReadAllText(path);
        Assert.Contains(from, text);
        File.WriteAllText(path, text.Replace(from, to));
    }

    [Theory]
    [InlineData("meridian", "Meridian")]
    [InlineData("gilded-oath", "Gilded Oath")]
    public void The_games_own_ships_load_with_their_models(string id, string name)
    {
        var package = ShipPackage.Load([Shipped], id);
        Assert.Equal(name, package.Ship.Name);
        Assert.Equal("glTF"u8.ToArray(), File.ReadAllBytes(package.ModelPath)[..4]);
        // Every section has a part of the model to break off.
        var model = File.ReadAllText(package.ModelPath, System.Text.Encoding.Latin1);
        Assert.All(package.Ship.Sections!, s => Assert.Contains($"\"{s.Id}\"", model));
    }

    [Fact]
    public void Replacing_a_packages_files_replaces_the_ship()
    {
        File.Copy(Path.Combine(folder, "gilded-oath/ship.json"), Path.Combine(folder, "meridian/ship.json"), overwrite: true);
        File.Copy(Path.Combine(folder, "gilded-oath/gilded-oath.glb"), Path.Combine(folder, "meridian/gilded-oath.glb"));
        Assert.Equal("Gilded Oath", ShipPackage.Load([folder], "meridian").Ship.Name);
    }

    [Fact]
    public void The_first_folder_that_has_a_package_wins()
    {
        Change("meridian/ship.json", "\"name\": \"Meridian\"", "\"name\": \"My Meridian\"");
        Assert.Equal("My Meridian", ShipPackage.Load([folder, Shipped], "meridian").Ship.Name);
        Assert.Equal(["gilded-oath", "meridian"], ShipPackage.List([folder, Shipped, "/no/such/folder"]));
    }

    [Theory]
    [InlineData("package.json", "\"ship\"", "\"planet\"", "not \"ship\"")]
    [InlineData("package.json", "\"id\": \"meridian\"", "\"id\": \"other\"", "the folder is \"meridian\"")]
    [InlineData("package.json", "\"dependencies\": {}", "\"dependencies\": { \"sails\": \"1.0.0\" }", "needs the package \"sails\"")]
    [InlineData("ship.json", "\"meridian.glb\"", "\"../gilded-oath/gilded-oath.glb\"", "in the package folder")]
    [InlineData("ship.json", "\"meridian.glb\"", "\"gone.glb\"", "gone.glb is missing")]
    public void A_broken_package_says_what_is_wrong(string file, string from, string to, string problem)
    {
        Change($"meridian/{file}", from, to);
        Assert.Contains(problem, Assert.Throws<ContentException>(() => ShipPackage.Load([folder], "meridian")).Message);
    }

    [Fact]
    public void A_missing_package_says_where_it_was_looked_for() =>
        Assert.Contains(folder, Assert.Throws<ContentException>(() => ShipPackage.Load([folder], "nobody")).Message);
}
