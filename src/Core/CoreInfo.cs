// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Identifies the simulation core to the game and to tools.</summary>
public static class CoreInfo
{
    public static string Version { get; } =
        typeof(CoreInfo).Assembly.GetName().Version!.ToString(3);
}
