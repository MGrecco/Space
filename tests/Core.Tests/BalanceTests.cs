// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

/// <summary>The numbers that shape the episode: costs, thresholds and limits.</summary>
public class BalanceTests
{
    [Theory]
    [InlineData(StandingOrder.Wake, 5, 240)]
    [InlineData(StandingOrder.Log, 95, 180)]
    public void Logging_the_signal_costs_observation_time(StandingOrder order, int clock, int budget)
    {
        var s = new Session().Do(new SetOrder(order), new BeginWatch()).State;
        Assert.Equal((clock, budget), (s.Clock, s.Budget));
    }

    [Fact]
    public void Shields_first_makes_a_worse_start_with_Hask()
    {
        var hail = Play.ToStandoff().State.Standoff!;
        var shields = Play.ToStandoff(StandingOrder.Shields).State.Standoff!;
        Assert.Equal((20, 35), (hail.Fear, hail.AuricTrust));
        Assert.Equal((40, 20), (shields.Fear, shields.AuricTrust));
    }

    [Fact]
    public void Each_question_costs_15_minutes_and_can_be_asked_once()
    {
        var s = new Session().Do(new BeginWatch(), new ToBriefing(),
            new Ask(Officer.Calder), new Ask(Officer.Calder), new Ask(Officer.Arvo)).State;
        Assert.Equal(225, s.Budget);
        Assert.Contains(Fact.WreckHint, s.Facts);
    }

    [Fact]
    public void Orbit_cannot_reach_the_inner_city()
    {
        var s = Play.ToAway(Plan.Orbit).Do(new Observe(Site.Plaza), new Observe(Site.Market)).State;
        Assert.Equal([Site.Market], s.Observed);
        Assert.Equal(0, s.Exposure);
    }

    [Fact]
    public void Checking_locks_right_guesses_and_clears_wrong_ones()
    {
        var s = Play.ToAway().Do(new Observe(Site.Market),
            new Guess(Glyph.B, Meaning.Share), new Guess(Glyph.D, Meaning.Water), new Check()).State;
        Assert.Equal([Glyph.B], s.Locked);
        Assert.DoesNotContain(Glyph.D, s.Guesses.Keys);
        Assert.Equal(25, s.Language);
    }

    // The next two rules exist but cannot trigger in 0.1 without help: the
    // riskiest possible away work reaches 63.6 (or 42.4 under Vance's rules).
    [Fact]
    public void Strict_rules_pull_the_team_out_at_70_exposure()
    {
        var game = Play.ToAway(Plan.Strict);
        game.State.Exposure = 66;
        game.Do(new Observe(Site.Market), new Observe(Site.Plaza));
        Assert.True(game.State.Extracted);
        Assert.Equal([Site.Market], game.State.Observed);
    }

    [Fact]
    public void The_team_is_seen_at_100_exposure()
    {
        var game = Play.ToAway();
        game.State.Exposure = 94;
        game.Do(new Observe(Site.Market));
        Assert.True(game.State.Seen);
        Assert.Equal(55, game.State.Morale);
    }

    [Fact]
    public void Power_is_limited_to_12_in_total_and_6_per_system()
    {
        var game = Play.ToStandoff().Do(new Power(ShipSystem.Shields, 1));
        Assert.Equal(3, game.State.Standoff!.Power[ShipSystem.Shields]);
        for (var i = 0; i < 4; i++)
            game.Do(new Power(ShipSystem.Comms, -1), new Power(ShipSystem.Tactical, -1), new Power(ShipSystem.Shields, 1));
        Assert.Equal(6, game.State.Standoff.Power[ShipSystem.Shields]);
        Assert.Equal(0, game.State.Standoff.Power[ShipSystem.Comms]);
    }

    [Fact]
    public void The_wreck_is_read_at_T12_with_sensors_at_3()
    {
        Assert.DoesNotContain(Clue.Drive, Play.ToStandoff().Wait(11).State.Clues);
        Assert.Contains(Clue.Drive, Play.ToStandoff().Wait(12).State.Clues);
        Assert.DoesNotContain(Clue.Drive,
            Play.ToStandoff().Do(new Power(ShipSystem.Sensors, -1)).Wait(12).State.Clues);
    }

    [Theory]
    [InlineData(1, 3, false)]
    [InlineData(1, 4, true)]
    [InlineData(2, 3, true)]
    public void Decoding_the_deal_needs_language_or_comms_power(int glyphs, int comms, bool decoded)
    {
        var game = Play.ToAway().Do(new Observe(Site.Market)).Do(new Guess(Glyph.B, Meaning.Share));
        if (glyphs == 2) game.Do(new Guess(Glyph.D, Meaning.City));
        game.Do(new Check(), new LeaveAway());
        if (comms == 4) game.Do(new Power(ShipSystem.Shields, -1), new Power(ShipSystem.Comms, 1));
        Assert.Equal(decoded, game.Wait(24).State.Facts.Contains(Fact.SecretDeal));
    }

    [Fact]
    public void Approaches_open_at_T15()
    {
        Assert.False(Rules.CanDecide(Play.ToStandoff().Wait(14).State, Approach.Hidden).Ok);
        Assert.True(Rules.CanDecide(Play.ToStandoff().Wait(15).State, Approach.Hidden).Ok);
    }

    [Fact]
    public void An_accord_needs_trust_of_40_and_a_refusal_can_be_retried()
    {
        var game = Play.ToStandoff().Do(new Hail(HailTone.Accord));
        Assert.False(game.State.Standoff!.AccordOpen);
        Assert.Equal(55, game.State.Standoff.Face);
        game.Do(new Hail(HailTone.Courteous), new Hail(HailTone.Accord));
        Assert.True(game.State.Standoff.AccordOpen);
    }

    [Fact]
    public void Firing_needs_tactical_power_of_4_and_meets_one_Charter_hold()
    {
        var game = Play.ToStandoff().Do(new SetPosture(3));
        Assert.False(game.State.Standoff!.Hold);
        game.Armed().Do(new SetPosture(3));
        Assert.True(game.State.Standoff.Hold);
        game.Wait(5);
        Assert.Equal(0, game.State.Standoff.Time); // Time stops while the hold waits.
        game.Do(new RespectHold(), new SetPosture(3));
        Assert.Equal(Approach.Force, game.State.Approach);
        Assert.False(game.State.CharterBreach);
    }

    [Theory]
    [InlineData(3, 50)]
    [InlineData(4, 57)]
    public void The_Oath_fires_ten_ticks_after_arming_and_shields_soften_the_blow(int shields, int morale)
    {
        var game = Play.ToStandoff();
        if (shields == 4) game.Do(new Power(ShipSystem.Comms, -1), new Power(ShipSystem.Shields, 1));
        game.Wait(180); // From 10 to 100 at half a point per tick.
        Assert.True(game.State.Standoff!.Armed);
        game.Wait(9);
        Assert.False(game.State.Defensive);
        game.Wait(1);
        Assert.True(game.State.Defensive);
        Assert.Equal(morale, game.State.Morale);
    }
}
