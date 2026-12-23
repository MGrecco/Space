// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public class CoreSetupTests
{
    [Fact]
    public void Core_has_no_engine_references()
    {
        var references = typeof(ICommand).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, r =>
            r.Name!.Contains("Godot", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Core_reports_its_version()
    {
        Assert.Equal("0.1.0", CoreInfo.Version);
    }
}
