// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>Placeholder first scene: shows that the game can reach the core.</summary>
public partial class Main : Control
{
    public override void _Ready()
    {
        var text = $"First Light (core {CoreInfo.Version})";
        GetNode<Label>("Title").Text = text;
        GD.Print(text);
    }
}
