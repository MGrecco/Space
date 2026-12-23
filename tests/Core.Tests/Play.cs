// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core.Tests;

/// <summary>Short cuts for playing the episode up to the moment a test is about.</summary>
internal static class Play
{
    public static Session Do(this Session session, params ICommand[] commands)
    {
        foreach (var command in commands) session.Send(command);
        return session;
    }

    public static Session Wait(this Session session, int ticks)
    {
        for (var i = 0; i < ticks; i++) session.Send(new Tick());
        return session;
    }

    public static Session ToAway(Plan plan = Plan.Away, params StandingOrder[] orders)
    {
        var session = new Session();
        foreach (var order in orders) session.Send(new SetOrder(order));
        return session.Do(new BeginWatch(), new ToBriefing(), new ChooseProposal(plan));
    }

    public static Session ToStandoff(params StandingOrder[] orders) =>
        ToAway(Plan.Orbit, orders).Do(new LeaveAway());

    public static readonly ICommand[] RightGuesses =
        [.. Data.Glyphs.Select(g => new Guess(g.Key, g.Value.Truth))];

    /// <summary>Observes the sites, decodes what they show, and waits for the secret deal.</summary>
    public static Session WithSecret(params Site[] sites) =>
        ToAway().Do([.. sites.Select(s => new Observe(s))]).Do(RightGuesses)
            .Do(new Check(), new LeaveAway()).Wait(24);

    public static Session WithAccord() =>
        ToStandoff().Do(new Hail(HailTone.Courteous), new Hail(HailTone.Accord)).Wait(15)
            .Do(new Decide(Approach.Accord));

    public static Session Armed(this Session session) =>
        session.Do(new Power(ShipSystem.Comms, -1), new Power(ShipSystem.Tactical, 1));
}
