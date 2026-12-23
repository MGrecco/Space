// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public class ReplayTests
{
    private static Session FullGame() => Play.WithSecret(Site.Market, Site.Plaza)
        .Do(new Hail(HailTone.Claim), new SetPosture(1), new Power(ShipSystem.Shields, -1), new Guess(Glyph.A, null))
        .Do(new Decide(Approach.Expose), new Execute(Execution.Open), new ToTag());

    [Fact]
    public void Replaying_the_log_rebuilds_the_same_state()
    {
        var game = FullGame();
        Assert.Equal(game.DescribeState(), Session.Replay(game.Commands).DescribeState());
    }

    [Fact]
    public void A_saved_log_loads_into_the_same_state()
    {
        var game = FullGame();
        var loaded = Session.Load(game.SaveCommands());
        Assert.Equal(game.Commands, loaded.Commands);
        Assert.Equal(game.DescribeState(), loaded.DescribeState());
    }

    [Fact]
    public void The_state_description_covers_every_part_of_the_state()
    {
        var text = FullGame().DescribeState();
        foreach (var property in typeof(GameState).GetProperties().Concat(typeof(Standoff).GetProperties()))
            Assert.Contains($"\"{property.Name}\":", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Refused_commands_are_logged_but_change_nothing()
    {
        var game = new Session();
        var before = game.DescribeState();
        game.Do(new Tick(), new Execute(Execution.Open), new Ask(Officer.Ilsk), new OverrideHold());
        Assert.Equal(before, game.DescribeState());
        Assert.Equal(4, game.Commands.Count);
    }
}
