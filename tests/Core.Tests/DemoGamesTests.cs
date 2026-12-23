// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>
/// Replays games recorded from the browser demo's own code (see
/// scripts/record-demo.js) and checks that the core ends in the same state,
/// down to every line of text.
/// </summary>
public class DemoGamesTests
{
    // Set FIRSTLIGHT_DEMO_GAMES to check a larger recording.
    private static readonly string[] Lines = File.ReadAllLines(
        Environment.GetEnvironmentVariable("FIRSTLIGHT_DEMO_GAMES")
        ?? Path.Combine(AppContext.BaseDirectory, "demo-games.jsonl"));

    [Fact]
    public void Recorded_games_end_in_the_same_state()
    {
        Assert.True(Lines.Length > 1);
        for (var i = 1; i < Lines.Length; i++)
        {
            using var game = JsonDocument.Parse(Lines[i]);
            var recorded = Session.Load(game.RootElement.GetProperty("commands").GetRawText());

            var session = new Session();
            var options = new List<object>();
            foreach (var command in recorded.Commands)
            {
                if (command is Execute && session.State.Scene == Scene.Execute)
                    options.Add(Rules.ExecutionOptions(session.State)
                        .Select(o => new { id = Name(o.Id), title = o.Title, text = o.Text, why = o.Blocked }));
                session.Send(command);
            }
            AssertSame(game.RootElement.GetProperty("options"), options, $"game {i} options");
            AssertSame(game.RootElement.GetProperty("state"), DemoView(session.State), $"game {i} state");
        }
    }

    [Fact]
    public void Data_tables_match_the_demo()
    {
        using var tables = JsonDocument.Parse(Lines[0]);
        AssertSame(tables.RootElement, new
        {
            OFFICERS = Data.Officers.ToDictionary(o => Name(o.Key), o => new { name = o.Value.Name, role = o.Value.Role }),
            CLUES = Data.Clues.ToDictionary(c => Name(c.Key).ToLowerInvariant(), c => c.Value),
            GLYPHS = Data.Glyphs.ToDictionary(g => g.Key.ToString(),
                g => new { shape = g.Value.Shape, color = g.Value.Color, truth = Name(g.Value.Truth) }),
            SITES = Data.Sites.ToDictionary(s => Name(s.Key), s => WithoutNulls(new()
            {
                ["name"] = s.Value.Name, ["cost"] = s.Value.Cost, ["risk"] = s.Value.Risk, ["close"] = s.Value.Close,
                ["fact"] = s.Value.Fact is { } f ? Name(f) : null,
                ["phrase"] = s.Value.Phrase.Select(g => g.ToString()), ["context"] = s.Value.Context
            })),
            PROPOSALS = Data.Proposals.ToDictionary(p => Name(p.Key), p => new
            {
                by = Name(p.Value.By), title = p.Value.Title, info = p.Value.Info, risk = p.Value.Risk,
                text = p.Value.Text, objector = Name(p.Value.Objector), objection = p.Value.Objection
            }),
            APPROACH_MULT = Data.Proposals.ToDictionary(p => Name(p.Key), p => p.Value.ExposureFactor),
            ASKS = Data.Answers.ToDictionary(a => Name(a.Key), a => new { fact = Name(a.Value.Fact), text = a.Value.Text }),
        }, "data tables");
    }

    /// <summary>The core's state, laid out the way the demo lays out its own.</summary>
    private static object DemoView(GameState s) => new
    {
        scene = Name(s.Scene),
        clock = s.Clock,
        orders = new { signal = Name(s.SignalOrder), vessel = Name(s.VesselOrder), sensors = Name(s.SensorOrder).ToLowerInvariant() },
        trust = s.Trust.ToDictionary(t => Name(t.Key), t => t.Value),
        morale = s.Morale,
        clues = s.Clues.Select(c => Name(c).ToLowerInvariant()),
        facts = Names(s.Facts),
        log = s.Log.Select(l => new { t = l.Time, text = l.Text }),
        asked = Names(s.Asked),
        budget = s.Budget,
        approach = s.Plan is { } plan ? Name(plan) : null,
        exposure = s.Exposure,
        seen = s.Seen,
        extracted = s.Extracted,
        observed = s.Observed.Select(Name),
        guess = s.Guesses.ToDictionary(g => g.Key.ToString(), g => Name(g.Value)),
        locked = s.Locked.Select(g => g.ToString()),
        lang = s.Language,
        st = s.Standoff is { } st ? new
        {
            t = st.Time,
            power = st.Power.ToDictionary(p => Name(p.Key), p => p.Value),
            posture = st.Posture,
            fear = st.Fear,
            atrust = st.AuricTrust,
            face = st.Face,
            dravec = st.Dravec,
            hails = Names(st.Hails),
            accordOpen = st.AccordOpen,
            hold = st.Hold,
            holdUsed = st.HoldUsed,
            armed = st.Armed,
            armedT = st.ArmedTime,
            warnedSensors = st.WarnedSensors,
            partial = st.PartialDecode,
            decided = st.Decided,
            events = st.Events.Select(e => new
            {
                t = e.Time, who = e.Who, text = e.Text, kind = e.Kind == EventKind.Normal ? "" : Name(e.Kind)
            })
        } : null,
        plan = s.Approach is { } approach ? Name(approach) : null,
        defensive = s.Defensive,
        exec = s.Execution is { } execution ? Name(execution) : null,
        charterBreach = s.CharterBreach,
        ending = s.Ending is { } e ? new
        {
            title = e.Title, seliri = e.Seliri, auric = e.Auric, charter = e.Charter, wreck = e.Wreck, crew = e.Crew
        } : null,
        decisions = s.Decisions,
        available = new[] { Approach.Hidden, Approach.Sanctioned, Approach.Expose, Approach.Accord }
            .Select(a => Rules.CanDecide(s, a).Why)
    };

    private static string Name<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    private static IEnumerable<string> Names<T>(IEnumerable<T> values) where T : struct, Enum =>
        values.Select(Name).Order(StringComparer.Ordinal);

    private static Dictionary<string, object?> WithoutNulls(Dictionary<string, object?> values) =>
        values.Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value);

    private static void AssertSame(JsonElement expected, object actual, string what)
    {
        var json = JsonSerializer.SerializeToElement(actual);
        if (JsonElement.DeepEquals(expected, json)) return;
        if (expected.ValueKind == JsonValueKind.Object)
            foreach (var property in expected.EnumerateObject())
                if (!json.TryGetProperty(property.Name, out var value) || !JsonElement.DeepEquals(property.Value, value))
                    Assert.Fail($"{what}, {property.Name}:\n demo {property.Value}\n core {value}");
        Assert.Fail($"{what}:\n demo {expected}\n core {json}");
    }
}
