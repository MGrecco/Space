// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace FirstLight.Core;

/// <summary>
/// One game: its current state and the log of every command sent to it.
/// Replaying the log from the start rebuilds the same state.
/// </summary>
public sealed class Session
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly List<ICommand> commands = [];

    public GameState State { get; } = new();
    public IReadOnlyList<ICommand> Commands => commands;

    /// <summary>Records a command and applies it. Commands the rules do not
    /// allow at this moment are recorded but change nothing.</summary>
    public void Send(ICommand command)
    {
        commands.Add(command);
        Reducer.Apply(State, command);
    }

    public static Session Replay(IEnumerable<ICommand> commands)
    {
        var session = new Session();
        foreach (var command in commands) session.Send(command);
        return session;
    }

    public string SaveCommands() => JsonSerializer.Serialize(commands, Json);

    public static Session Load(string savedCommands) =>
        Replay(JsonSerializer.Deserialize<List<ICommand>>(savedCommands, Json)!);

    /// <summary>The complete state as text. Equal states give equal text.</summary>
    public string DescribeState() => JsonSerializer.Serialize(State, Json);
}
