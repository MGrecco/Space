// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
namespace FirstLight.Core;

/// <summary>Things a practiced crew can do that others cannot.</summary>
public enum Drill { HardTurn, ReinforceShield, Overload }

/// <summary>Strike teams from one ship aboard another. If they were sent after a
/// part they wreck it; in any case they fight for the ship.</summary>
public sealed class Boarding(string from, string? part)
{
    public string From { get; } = from;
    public string? Part { get; } = part;
    public double People { get; internal set; }

    /// <summary>How good they are, from their own ship's crew.</summary>
    public double Skill { get; internal set; }
}

/// <summary>The people aboard: what they have learned, what they can do, and how
/// they take or hold a ship.</summary>
public static class Crews
{
    // ---- Experience ----

    /// <summary>How well a crew works: 1 for an average one. Below two fifths of
    /// a full crew there are too few hands, as on a ship that was just taken.</summary>
    public static double Skill(Ship ship)
    {
        var hands = ship.Crew / (0.4 * (ship.Spec.Crew ?? new()).Size);
        return (0.85 + 0.3 * ship.Experience / 100) * Math.Clamp(hands, 0.4, 1) * Morale.Pace(ship);
    }

    /// <summary>In a fight aboard, experience counts for more.</summary>
    private static double Prowess(Ship ship) => 0.6 + 0.8 * ship.Experience / 100;

    public static string Rank(double experience) => experience switch { < 25 => "green", < 50 => "trained", < 75 => "seasoned", _ => "veteran" };

    /// <summary>A crew learns from what it comes through.</summary>
    internal static void Learn(Ship? ship, double amount)
    {
        if (ship is { Spec.Original: null }) ship.Experience = Math.Min(100, ship.Experience + amount);
    }

    /// <summary>For each drill: the experience it takes, how long it lasts, and
    /// how long before it can be done again, in seconds.</summary>
    public static (double Needs, double Lasts, double Again) Of(Drill drill) => drill switch
    {
        Drill.HardTurn => (30, 6, 60),
        Drill.ReinforceShield => (50, 0, 90),
        _ => (75, 8, 120)
    };

    /// <summary>True if a crew has learned a drill.</summary>
    public static bool Knows(Ship ship, Drill drill) => ship.Spec.Original is null && ship.Experience >= Of(drill).Needs;

    public static bool Doing(World w, Ship ship, Drill drill) => w.Time < ship.drillUntil[(int)drill];

    /// <summary>Seconds until a drill can be done again.</summary>
    public static double RestLeft(World w, Ship ship, Drill drill) => Math.Max(0, (ship.drillReady[(int)drill] - w.Time) * World.Step);

    internal static string? Do(World w, Ship ship, Drill drill)
    {
        var (needs, lasts, rest) = Of(drill);
        if (ship.Spec.Original is not null) return "ships of the original game have no such drill";
        if (ship.Experience < needs) return $"that takes a {Rank(needs)} crew";
        if (RestLeft(w, ship, drill) > 0) return "the crew needs a moment before doing that again";
        if (drill == Drill.ReinforceShield && Reinforce(w, ship) is { } reason) return reason;
        ship.drillUntil[(int)drill] = w.Time + (int)(lasts * World.TicksPerSecond);
        ship.drillReady[(int)drill] = w.Time + (int)(rest * World.TicksPerSecond);
        w.Report(EventKind.DrillDone, ship.Id, detail: drill.ToString());
        return null;
    }

    private const double Shifted = 0.15;

    /// <summary>Moves some of every other shield to the one facing the target.</summary>
    private static string? Reinforce(World w, Ship ship)
    {
        if (!ship.ShieldsRaised || !ship.CanShield) return "the shields are not up";
        if (w.Find(ship.Target) is not { } target) return "no target";
        var side = (int)Combat.FacingOf(ship.Attitude.ToLocal(target.Position - ship.Position).Direction(Vec3.Ahead));
        var room = ship.Spec.Shields.Strength[(Facing)side] - ship.shields[side];
        if (room <= 0) return "that shield is already at full strength";
        double spare = 0;
        for (var i = 0; i < ship.shields.Length; i++) if (i != side) spare += ship.shields[i] * Shifted;
        if (spare <= 0) return "there is nothing to spare";
        var share = Math.Min(1, room / spare);
        for (var i = 0; i < ship.shields.Length; i++) if (i != side) ship.shields[i] *= 1 - Shifted * share;
        ship.shields[side] += spare * share;
        if (ship.shields[side] >= ship.Spec.Shields.Strength[(Facing)side] * 0.1) ship.shieldsDown[side] = false;
        return null;
    }

    // ---- Boarding ----

    /// <summary>How far a strike team can cross, how many go at once, and the
    /// seconds before the next can follow.</summary>
    public const double Reach = 5000;
    public const int TeamSize = 12;
    private const double Between = 5;

    /// <summary>The share of a crew that takes up arms to defend its ship.</summary>
    private const double UnderArms = 0.22;

    /// <summary>Strike teams are trained for this; a crew member is not.</summary>
    private const double TeamEdge = 2;

    /// <summary>Losses a second for each fighter on the other side.</summary>
    private const double Fierceness = 0.015;

    /// <summary>Those who can fight for their own ship: some of the crew, and any
    /// strike teams still at home. Sending teams away leaves it weaker.</summary>
    public static double Defenders(Ship ship) => Math.Max(0, ship.Crew - ship.StrikeTeam) * UnderArms + ship.StrikeTeam;

    /// <summary>What stops a strike team from crossing, or null.</summary>
    public static string? WhyNotBoard(World w, Ship ship)
    {
        if (w.off.Contains(Addition.Boarding)) return "boarding is switched off";
        if (w.FindShip(ship.Target) is not { Destroyed: false } target || !ship.Sees(target.Id)) return "no ship to board";
        if (target.Faction == ship.Faction) return "that ship is on our side";
        if (ship.StrikeTeam < 1) return "no strike teams are left";
        if (w.Time < ship.NextTeamAt) return "the next team is getting ready";
        if (ship.Position.DistanceTo(target.Position) - target.Radius > Reach) return "too far for a strike team";
        if (Combat.ShieldBetween(target, ship.Position)) return "their shield is in the way";
        return null;
    }

    internal static string? Board(World w, Ship ship)
    {
        if (WhyNotBoard(w, ship) is { } reason) return reason;
        var target = w.FindShip(ship.Target)!;
        var party = target.boarders.Find(b => b.From == ship.Id && b.Part == ship.TargetPart);
        if (party is null) target.boarders.Add(party = new(ship.Id, ship.TargetPart));
        var people = Math.Min(TeamSize, ship.StrikeTeam);
        party.Skill = Prowess(ship);
        party.People += people;
        ship.StrikeTeam -= people;
        ship.Crew -= people;
        ship.NextTeamAt = w.Time + (int)(Between * World.TicksPerSecond);
        Morale.Lose(w, target, ship.Id, Morale.Boarders);
        w.Report(EventKind.Boarded, target.Id, ship.Id, ship.TargetPart, people);
        Comms.React(w, target, ship, Gesture.Attack);
        Pilot.Provoke(target, ship);
        return null;
    }

    /// <summary>Fighting aboard. Numbers decide most of it, so a large crew takes
    /// a small one far more easily than the other way around.</summary>
    internal static void FightAboard(World w, Ship ship)
    {
        if (ship.boarders.Count == 0) return;
        var defenders = ship.Surrendered ? 0 : Defenders(ship);
        var skill = Prowess(ship);
        foreach (var party in ship.boarders)
        {
            var share = party.People / ship.boarders.Sum(b => b.People);
            var hurt = party.People * party.Skill * TeamEdge * Fierceness * World.Step;
            party.People -= defenders * share * skill * Fierceness * World.Step;
            // Those who fight are part of the crew, strike teams at home first of all.
            if (defenders > 0) ship.StrikeTeam = Math.Max(0, ship.StrikeTeam - hurt * ship.StrikeTeam / defenders);
            if (ship.Crew > 0) Morale.Hurt(w, ship, party.From, 0, Math.Min(1, hurt / ship.Crew));
            ship.Crew = Math.Max(ship.StrikeTeam, ship.Crew - hurt);
            if (party.Part is not null && ship.Parts.FirstOrDefault(p => p.Id == party.Part) is { Destroyed: false } part)
                Combat.Hurt(w, ship, party.From, part, Math.Max(0, party.People) * 4 * World.Step, disabling: part is Subsystem { Spec.Critical: true });
        }
        foreach (var lost in ship.boarders.Where(b => b.People < 1).ToList())
        {
            ship.boarders.Remove(lost);
            w.Report(EventKind.BoardersLost, ship.Id, lost.From);
            if (w.FindShip(lost.From) is { } sender) Morale.Lose(w, sender, ship.Id, Morale.Boarders * 2);
            Learn(ship, 2);
        }
        // A crew that is outnumbered this badly lays down its arms.
        foreach (var party in ship.boarders)
        {
            if (Defenders(ship) * skill > party.People * party.Skill * 0.35 && !ship.Surrendered) continue;
            Take(w, ship, party);
            return;
        }
    }

    /// <summary>A ship changes hands. The strike team becomes its crew.</summary>
    private static void Take(World w, Ship ship, Boarding party)
    {
        var captor = w.FindShip(party.From);
        if (captor is null) return;
        (ship.Faction, ship.Captor, ship.Captain) = (captor.Faction, captor.Id, null);
        (ship.Surrendered, ship.ShieldsRaised, ship.Retreating) = (false, false, false);
        (ship.Target, ship.TargetPart, ship.Scanning, ship.Crew) = (null, null, null, party.People);
        (ship.Doubt, ship.Unrest, ship.StrikeTeam) = (0, 0, 0);
        (ship.Morale, ship.Shaken, ship.TowedBy) = (captor.Morale, false, null);
        ship.firing.Clear();
        ship.boarders.Clear();
        (ship.Order, ship.OrderDone, ship.Maneuver) = (new Order(OrderKind.Hold), false, new(ManeuverKind.FullStop));
        foreach (var other in w.ships) if (other.Target == ship.Id && other.Faction == ship.Faction) other.firing.Clear();
        Learn(captor, 5);
        w.Report(EventKind.Captured, ship.Id, captor.Id);
    }

    /// <summary>True if a captain would think it worth sending a team across:
    /// the target is worn down, and the teams should win. The square roots are
    /// there because every fighter who falls is replaced from the crew, so
    /// strength in numbers counts for more than skill.</summary>
    internal static bool WorthBoarding(Ship ship, Ship target) =>
        target.boarders.Exists(b => b.From == ship.Id) || target.Hull < target.Spec.Hull * 0.5
        && ship.StrikeTeam * Math.Sqrt(UnderArms * TeamEdge * Prowess(ship)) > Defenders(target) * Math.Sqrt(Prowess(target));
}
