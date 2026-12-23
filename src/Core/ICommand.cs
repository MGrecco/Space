// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>
/// A request to change the game state. Every change goes through a command, so
/// that a recorded list of commands can rebuild a game exactly.
/// </summary>
public interface ICommand;
