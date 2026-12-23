// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace FirstLight.Core.Tests;

public class MissionFileTests
{
    private static readonly Dictionary<string, ShipSpec> Packages = new() { ["meridian"] = Setup.Meridian, ["gilded-oath"] = Setup.Oath };

    /// <summary>The example in the format guide.</summary>
    private static string Example()
    {
        var guide = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "docs", "MISSION-FORMAT.md")).ReplaceLineEndings("\n");
        var start = guide.IndexOf("```json\n", StringComparison.Ordinal) + 8;
        return guide[start..guide.IndexOf("```", start, StringComparison.Ordinal)];
    }

    private static Session Play(Mission mission, Action<Session>? orders = null)
    {
        var session = new Session();
        session.Send(new StartMission(mission, Packages));
        session.Send(new Tick());
        orders?.Invoke(session);
        return session;
    }

    private static string Problems(string from, string to)
    {
        var text = Example();
        Assert.Contains(from, text);
        try
        {
            var mission = MissionFile.Read(text.Replace(from, to), "test.json");
            return string.Join("\n", MissionFile.Check(mission, Packages));
        }
        catch (ContentException e) { return e.Message; }
    }

    [Fact]
    public void The_example_in_the_guide_can_be_played()
    {
        var mission = MissionFile.Read(Example());
        Assert.Empty(MissionFile.Check(mission, Packages));
        var idle = Play(mission);
        idle.Until(() => idle.World.Mission!.Ending is not null, 200);
        Assert.Equal("bad", idle.World.Mission!.Ending);
        var good = Play(mission, s => s.Do(new SetManeuver("us", ManeuverKind.Intercept, "wreck", 5000)).Run(30).Do(new Scan("us", "wreck")));
        good.Until(() => good.World.Mission!.Ending is not null, 60);
        Assert.Equal("good", good.World.Mission!.Ending);
    }

    [Theory]
    [InlineData("\"summary\"", "\"sumary\"", "there is no setting called \"sumary\"")]
    [InlineData("\"title\": \"Watch the Wreck\",", "", "these are missing: \"title\"")]
    [InlineData("\"after\": 120", "\"after\": \"soon\"", "triggers[1].when.after: this value is not of the right kind")]
    [InlineData("\"player\": \"us\"", "\"player\": \"them\"", "player: there is no ship \"them\"")]
    [InlineData("\"end\": \"good\"", "\"end\": \"great\"", "triggers[0] \"found\".do[2].end: there is no ending \"great\" (there is good, bad)")]
    [InlineData("{ \"scan\": \"done\" }", "{ \"scna\": \"done\" }", "triggers[0] \"found\".do[0].objectives: there is no objective \"scna\"")]
    [InlineData("{ \"scan\": \"done\" }", "{ \"scan\": \"finished\" }", "not one of the words allowed here")]
    [InlineData("\"when\": { \"scanned\": \"wreck\" }", "\"when\": { \"scanned\": \"reck\" }", "triggers[0] \"found\".when.scanned: there is no ship or body \"reck\"")]
    [InlineData("\"faction\": \"concord\"", "\"faction\": \"cancord\"", "ships[0] \"us\".faction: there is no faction \"cancord\"")]
    [InlineData("\"radius\": 350", "\"radius\": 0", "bodies[0] \"wreck\".radius: must be more than 0")]
    [InlineData("\"id\": \"late\"", "\"id\": \"found\"", "triggers: the id \"found\" is used 2 times")]
    [InlineData("\"after\": 5, \"end\": \"good\"", "\"after\": 5", "triggers[0] \"found\".do[2]: says nothing to do")]
    [InlineData("\"after\": 5, \"end\": \"good\"", "\"spawn\": \"us\", \"end\": \"good\"", "has more than one thing to do")]
    [InlineData("\"scanned\": \"wreck\" } }", "\"variables\": { \"x\": { \"is\": 1 } } } }", "there is no variable \"x\"")]
    public void Mistakes_are_named_with_their_place(string from, string to, string expected) => Assert.Contains(expected, Problems(from, to));

    [Fact]
    public void A_mistake_in_the_writing_gives_its_line() => Assert.Contains("test.json, line 6", Problems("\"player\": \"us\",", "\"player\": \"us\""));

    [Fact]
    public void Every_mission_in_the_game_is_sound()
    {
        var packages = new[] { Path.Combine(AppContext.BaseDirectory, "packages") };
        var files = MissionFile.List([Path.Combine(AppContext.BaseDirectory, "missions")]);
        Assert.True(files.Count >= 2);
        foreach (var file in files) MissionFile.Load(file, packages);
    }

    private static Session Tow()
    {
        var (mission, _) = MissionFile.Load(Path.Combine(AppContext.BaseDirectory, "missions", "long-tow.json"), [Path.Combine(AppContext.BaseDirectory, "packages")]);
        return Play(mission, s => s.Run(5));
    }

    [Fact]
    public void The_long_tow_can_be_done_in_time()
    {
        var s = Tow();
        Assert.Equal("Patient Hand", s.World.FindShip("hand")!.Spec.Name);
        s.Do(new Hail("meridian", "hand", Gesture.Offer, "offer-tow")).Run(4);
        Assert.Null(s.World.FindShip("hand")!.TowedBy);
        s.Do(new Hail("meridian", "hand", Gesture.Courtesy), new Hail("meridian", "hand", Gesture.Question), new SetManeuver("meridian", ManeuverKind.Intercept, "hand", 2500)).Run(5);
        s.Do(new Hail("meridian", "hand", Gesture.Offer, "offer-tow")).Run(1);
        Assert.Equal("meridian", s.World.FindShip("hand")!.TowedBy);
        s.Until(() => s.World.FindShip("meridian")!.Position.DistanceTo(s.World.FindShip("hand")!.Position) < 4500, 100);
        s.Do(new SetTarget("meridian", "hand"), new OpenFire("meridian", WeaponType.Tractor)).Run(2);
        Assert.True(s.World.FindShip("hand")!.Held);
        s.Do(new SetCourse("meridian", new Vec3(1, 0.3, 1), 0.2));
        s.Until(() => s.World.Mission!.Ending is not null, 400);
        TestContext.Current.TestOutputHelper?.WriteLine($"{s.World.Seconds:0} s, {s.World.FindShip("hand")!.Position.DistanceTo(s.World.Find("wreck")!.Position):0} m");
        Assert.Equal("clear", s.World.Mission!.Ending);
    }

    [Fact]
    public void Doing_nothing_is_too_late()
    {
        var s = Tow();
        s.Until(() => s.World.Mission!.Ending is not null, 400);
        Assert.Equal("too-late", s.World.Mission!.Ending);
    }

    [Fact]
    public void Looking_at_a_ship_is_no_threat_but_aiming_at_it_is()
    {
        var s = Setup.TwoShips(new Vec3(0, 0, -15000));
        s.Do(new SetTarget("us", "them"));
        Assert.Empty(s.Them().Stances);
        s.Do(new SetTarget("us", "them", "bridge"));
        Assert.Equal(1, s.Them().Stances["us"].Seen[Gesture.WeaponsLocked]);
    }
}
