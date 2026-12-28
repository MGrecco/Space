// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace FirstLight.Core;

/// <summary>
/// One session: the world as it is now and the log of every command sent to it.
/// Replaying the log from the start rebuilds the same world.
/// </summary>
public sealed class Session
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly List<ICommand> commands = [];

    public World World { get; } = new();
    public IReadOnlyList<ICommand> Commands => commands;

    /// <summary>Records a command and applies it.</summary>
    public void Send(ICommand command)
    {
        commands.Add(command);
        Reducer.Apply(World, command);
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

    /// <summary>The complete world as text. Equal worlds give equal text.</summary>
    public string DescribeWorld() => JsonSerializer.Serialize(World, Json);
}
