// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public class ShipFileTests
{
    private static readonly string Text = File.ReadAllText(Setup.PackageFile("meridian"));

    [Fact]
    public void The_games_own_ships_are_valid()
    {
        Assert.Equal("Meridian", Setup.Meridian.Name);
        Assert.Equal("Gilded Oath", Setup.Oath.Name);
    }

    [Theory]
    [InlineData("\"scale\": 120", "\"scale\": 0", "scale: must be more than 0")]
    [InlineData("\"mass\"", "\"mas\"", "mas")]
    [InlineData("\"kind\": \"power\"", "\"kind\": \"powr\"", "line 2")]
    [InlineData("\"position\": [0, 0, 0.8]", "\"position\": [0, 0]", "expected three numbers")]
    [InlineData("\"id\": \"tube-bow\"", "\"id\": \"plant\"", "the id \"plant\" is used 2 times")]
    [InlineData("\"duration\": 1.2, ", "", "weapons[0] \"beam-dorsal\".duration: must be more than 0")]
    [InlineData("\"kind\": \"sensors\"", "\"kind\": \"bridge\"", "needs at least one of kind \"sensors\"")]
    [InlineData("\"parts\": [\"drive-keel\", \"beam-keel\"]", "\"parts\": [\"plant\"]", "is critical, so it cannot be in a section")]
    [InlineData("\"parts\": [\"drive-keel\", \"beam-keel\"]", "\"parts\": [\"rudder\"]", "there is no subsystem or weapon \"rudder\"")]
    [InlineData("\"up\": 90", "\"up\": 95", "down and up must be from 0 to 90")]
    public void Mistakes_are_explained(string from, string to, string problem)
    {
        var at = Text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(at >= 0);
        var error = Assert.Throws<ContentException>(() => ShipFile.Read(Text[..at] + to + Text[(at + from.Length)..], "ship.json"));
        Assert.Contains(problem, error.Message);
    }

    [Fact]
    public void All_problems_are_reported_together()
    {
        var error = Assert.Throws<ContentException>(() => ShipFile.Read(Text.Replace("\"scale\": 120", "\"scale\": -1").Replace("\"hull\": 3708", "\"hull\": 0")));
        Assert.Equal(2, error.Problems.Count);
    }
}
