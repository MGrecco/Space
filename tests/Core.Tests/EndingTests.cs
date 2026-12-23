// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>Reaches every ending by playing, never by setting state directly,
/// apart from the one marked below.</summary>
public class EndingTests
{
    private static void AssertEnds(Session session, Execution choice, string title)
    {
        session.Do(new Execute(choice));
        Assert.Equal(Scene.Resolution, session.State.Scene);
        Assert.Equal(title, session.State.Ending!.Title);
        session.Do(new ToTag());
        Assert.Equal(Scene.Tag, session.State.Scene);
        Assert.Contains(Clue.Dropout, session.State.Clues);
    }

    [Theory]
    [InlineData(Approach.Hidden, Execution.Scan, "The Long Watch", true)]
    [InlineData(Approach.Hidden, Execution.Watch, "The Long Watch", false)]
    [InlineData(Approach.Sanctioned, Execution.Chorus, "First Light", true)]
    [InlineData(Approach.Sanctioned, Execution.Ithren, "A Second Patron", true)]
    public void Quiet_and_sanctioned_endings(Approach approach, Execution choice, string title, bool wreck)
    {
        var session = Play.ToStandoff().Wait(15).Do(new Decide(approach));
        AssertEnds(session, choice, title);
        Assert.Equal(wreck, session.State.Clues.Contains(Clue.Logs));
    }

    [Theory]
    [InlineData(Execution.Open, "The Truth in the Light")]
    [InlineData(Execution.Evidence, "The Quiet Truth")]
    public void Expose_endings(Execution choice, string title) =>
        AssertEnds(Play.WithSecret(Site.Market, Site.Rooftop).Do(new Decide(Approach.Expose)), choice, title);

    [Fact]
    public void Evidence_after_high_exposure_ends_in_Shadows_on_Shadows()
    {
        var session = Play.WithSecret(Site.Market, Site.Rooftop, Site.Plaza, Site.Envoy);
        Assert.Equal(63.6m, session.State.Exposure);
        AssertEnds(session.Do(new Decide(Approach.Expose)), Execution.Evidence, "Shadows on Shadows");
    }

    [Theory]
    [InlineData(Execution.Neither, "The Quiet Ally")]
    [InlineData(Execution.Shared, "The Pragmatic Trade")]
    [InlineData(Execution.Withdraw, "The Margrave's Debt")]
    public void Accord_endings(Execution choice, string title) => AssertEnds(Play.WithAccord(), choice, title);

    [Fact]
    public void Firing_first_ends_in_A_Show_of_Force_and_a_breach()
    {
        var session = Play.ToStandoff().Armed().Do(new SetPosture(3), new OverrideHold());
        AssertEnds(session, Execution.Disable, "A Show of Force");
        Assert.StartsWith("Formally breached", session.State.Ending!.Charter);
    }

    [Theory]
    [InlineData(Execution.Return, "Fire Over Orr")]
    [InlineData(Execution.Retreat, "Withdrawal Under Fire")]
    public void Drifting_until_the_Oath_fires(Execution choice, string title)
    {
        var session = Play.ToStandoff().Wait(400);
        Assert.True(session.State.Defensive);
        AssertEnds(session, choice, title);
    }

    // No sequence of commands can reach this in 0.1: exposure cannot get to 100.
    [Fact]
    public void Being_seen_changes_First_Light()
    {
        var session = Play.ToStandoff().Wait(15).Do(new Decide(Approach.Sanctioned));
        session.State.Seen = true;
        AssertEnds(session, Execution.Chorus, "First Light");
        Assert.Contains("already knows strangers watched", session.State.Ending!.Seliri);
    }
}
