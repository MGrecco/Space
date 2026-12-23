// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public class GeometryTests
{
    [Fact]
    public void Exact_trigonometry_agrees_with_the_system()
    {
        for (var x = -7.0; x <= 7; x += 0.037)
        {
            Assert.Equal(Math.Sin(x), Exact.Sin(x), 1e-9);
            Assert.Equal(Math.Cos(x), Exact.Cos(x), 1e-9);
            for (var y = -7.0; y <= 7; y += 0.51) Assert.Equal(Math.Atan2(y, x), Exact.Atan2(y, x), 1e-9);
        }
    }

    [Theory]
    [InlineData(0, 0, -1)]
    [InlineData(1, 0, 0)]
    [InlineData(-3, 2, 5)]
    [InlineData(0, 0, 1)]
    public void Facing_a_direction_points_the_bow_that_way_and_keeps_level(double x, double y, double z)
    {
        var direction = new Vec3(x, y, z).Direction();
        var turned = Rotation.Facing(direction);
        Assert.Equal(0, (turned.ToWorld(Vec3.Ahead) - direction).Length, 1e-9);
        Assert.Equal(0, turned.ToWorld(Vec3.Starboard).Y, 1e-9);
        Assert.Equal(0, (turned.ToLocal(turned.ToWorld(new(1, 2, 3))) - new Vec3(1, 2, 3)).Length, 1e-9);
    }
}
