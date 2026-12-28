// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>Reads mission files and says exactly what is wrong with a bad one.</summary>
public static class MissionFile
{
    /// <summary>The word for whichever ship the player commands.</summary>
    public const string PlayerShip = "player";

    /// <summary>Reads a mission and the ships it uses, looking for packages in some
    /// folders.</summary>
    public static (Mission Mission, IReadOnlyDictionary<string, ShipPackage> Packages) Load(string file, IEnumerable<string> packageFolders)
    {
        var name = Path.GetFileName(file);
        var mission = Read(File.ReadAllText(file), name);
        if (mission.Id != Path.GetFileNameWithoutExtension(file)) throw new ContentException(name, [$"id: is \"{mission.Id}\", but the file is \"{name}\""]);
        var packages = new SortedDictionary<string, ShipPackage>(StringComparer.Ordinal);
        var folders = packageFolders.ToList();
        for (var i = 0; i < mission.Ships.Count; i++)
        {
            var ship = mission.Ships[i];
            if (packages.ContainsKey(ship.Package)) continue;
            try { packages[ship.Package] = ShipPackage.Load(folders, ship.Package); }
            catch (ContentException e) { throw new ContentException($"{name}, ships[{i}] \"{ship.Id}\"", [e.Message]); }
        }
        var problems = Check(mission, packages.ToDictionary(p => p.Key, p => p.Value.Ship));
        return problems.Count == 0 ? (mission, packages) : throw new ContentException(name, problems);
    }

    /// <summary>Reads the text of a mission file, without looking for its ships.</summary>
    public static Mission Read(string text, string fileName = "mission.json") => ContentFile.Read<Mission>(text, fileName);

    /// <summary>The mission files in some folders, the earliest folder first.</summary>
    public static IReadOnlyList<string> List(IEnumerable<string> folders) =>
        [.. folders.Where(Directory.Exists).SelectMany(f => Directory.GetFiles(f, "*.json").Order(StringComparer.Ordinal)).DistinctBy(Path.GetFileName)];

    /// <summary>Everything wrong with a mission, each with the place to look.</summary>
    public static IReadOnlyList<string> Check(Mission m, IReadOnlyDictionary<string, ShipSpec> packages)
    {
        var problems = new List<string>();
        var (bodies, orders, objectives, topics, holds, talks) = (m.Bodies ?? [], m.StandingOrders ?? [], m.Objectives ?? [], m.Topics ?? [], m.Holds ?? [], m.Conversations ?? []);
        var replies = talks.SelectMany(t => t.Parts).SelectMany(p => p.Replies ?? []).Select(r => r.Id).ToList();
        var shipIds = m.Ships.Select(s => s.Id).ToHashSet();
        var places = shipIds.Concat(bodies.Select(b => b.Id)).ToHashSet();
        var ended = false;

        Unique("ships and bodies", m.Ships.Select(s => s.Id).Concat(bodies.Select(b => b.Id)));
        Unique("factions", m.Factions.Select(f => f.Id));
        Unique("triggers", m.Triggers.Select(t => t.Id));
        Unique("topics and replies", topics.Select(t => t.Id).Concat(replies));
        Unique("conversations", talks.Select(t => t.Id));
        Unique("endings", m.Endings.Select(e => e.Id));
        Unique("objectives", objectives.Select(o => o.Id));
        Unique("standingOrders", orders.Select(o => o.Id));
        Unique("holds", holds.Select(h => h.Id));
        Require(!places.Contains(PlayerShip), "ships", $"\"{PlayerShip}\" means the ship the player commands, so nothing can have it as an id");
        Require(m.Ships.Any(s => s.Id == m.Player && !s.Later), "player", $"there is no ship \"{m.Player}\" that is there from the start");

        for (var i = 0; i < bodies.Count; i++)
        {
            var (b, at) = (bodies[i], $"bodies[{i}] \"{bodies[i].Id}\"");
            Require(b.Radius > 0, $"{at}.radius", "must be more than 0");
            Require(b.Mass is null or > 0, $"{at}.mass", "must be more than 0 tonnes");
            Require(b.Strength is null or > 0, $"{at}.strength", "must be more than 0");
            Require(b.Flaw is null or { Length: > 0 }, $"{at}.flaw", "must point somewhere, such as [0, 1, 0]");
            Require(!b.Adrift || !b.Charted, $"{at}.charted", "only something that stays in place can be charted");
            Require(b.ScanWithin is null or > 0, $"{at}.scanWithin", "must be more than 0 meters");
            Require(b.Near is null || bodies.Take(i).Any(o => o.Id == b.Near), $"{at}.near", $"there is no body \"{b.Near}\" listed before this one");
        }
        for (var i = 0; i < m.Ships.Count; i++)
        {
            var (s, at) = (m.Ships[i], $"ships[{i}] \"{m.Ships[i].Id}\"");
            Known(m.Factions.Select(f => f.Id), s.Faction, $"{at}.faction", "faction");
            Require(s.Near is null || bodies.Any(b => b.Id == s.Near) || m.Ships.Take(i).Any(o => o.Id == s.Near), $"{at}.near", $"there is no body, or ship listed before this one, called \"{s.Near}\"");
            Require(s.Heading is not { Length: < 1e-6 }, $"{at}.heading", "must point somewhere");
            Require(s.Hull is > 0 and <= 1, $"{at}.hull", "must be more than 0 and at most 1");
            Require(s.Order is null || s.Id != m.Player, $"{at}.order", "the player flies this ship, so it cannot have an order");
            if (s.Order?.Target is { } target) Object(target, $"{at}.order.target");
            foreach (var part in s.Out ?? []) HasPart(s.Id, part, $"{at}.out");
        }
        for (var i = 0; i < orders.Count; i++) Require(orders[i].Options.Count >= 2, $"standingOrders[{i}] \"{orders[i].Id}\".options", "needs at least two");
        for (var i = 0; i < topics.Count; i++)
        {
            var (t, at) = (topics[i], $"topics[{i}] \"{topics[i].Id}\"");
            if (t.To is not null) Ship(t.To, $"{at}.to");
            Require(!Enum.TryParse<Gesture>(t.Id, true, out _), $"{at}.id", "is the name of a tone; choose another");
            Require(t.Tone <= Gesture.Demand, $"{at}.tone", "must be courtesy, question, request, offer, warning or demand");
            If(t.When, $"{at}.when");
        }
        for (var i = 0; i < holds.Count; i++)
        {
            var (h, at) = (holds[i], $"holds[{i}] \"{holds[i].Id}\"");
            Ship(h.Against, $"{at}.against");
            If(h.When, $"{at}.when");
            Do(h.OnRespect, $"{at}.onRespect");
            Do(h.OnOverride, $"{at}.onOverride");
        }
        for (var i = 0; i < talks.Count; i++)
        {
            var (t, at) = (talks[i], $"conversations[{i}] \"{talks[i].Id}\"");
            if (t.With is not null) Ship(t.With, $"{at}.with");
            Require(t.Parts.Count > 0, $"{at}.parts", "is empty, so no one would say anything");
            Unique($"{at}.parts", t.Parts.Select(p => p.Id));
            for (var j = 0; j < t.Parts.Count; j++)
            {
                var (p, here) = (t.Parts[j], $"{at}.parts[{j}] \"{t.Parts[j].Id}\"");
                for (var k = 0; k < p.Lines.Count; k++) If(p.Lines[k].When, $"{here}.lines[{k}].when");
                Require(p.Patience is null or > 0, $"{here}.patience", "must be more than 0 seconds");
                Require(p.Patience is null == p.Silence is null, here, "\"patience\" and \"silence\" go together");
                if (p.To is not null) Known(t.Parts.Select(x => x.Id), p.To, $"{here}.to", "part of this conversation");
                Require(p.Lines.Count > 0 || p.Replies is { Count: > 0 }, here, "has no lines and no replies");
                if (p.Silence is { } silence) Known((p.Replies ?? []).Select(r => r.Id), silence, $"{here}.silence", "reply here");
                for (var k = 0; k < (p.Replies?.Count ?? 0); k++)
                {
                    var (r, spot) = (p.Replies![k], $"{here}.replies[{k}] \"{p.Replies[k].Id}\"");
                    if (r.To is not null) Known(t.Parts.Select(x => x.Id), r.To, $"{spot}.to", "part of this conversation");
                    Require(!Enum.TryParse<Gesture>(r.Id, true, out _), $"{spot}.id", "is the name of a tone; choose another");
                    Require(r.Tone is null or <= Gesture.Demand, $"{spot}.tone", "must be courtesy, question, request, offer, warning or demand");
                    If(r.When, $"{spot}.when");
                    Do(r.Do, $"{spot}.do");
                }
            }
        }
        for (var i = 0; i < (m.Counsel?.Count ?? 0); i++) If(m.Counsel![i].When, $"counsel[{i}] \"{m.Counsel[i].Who}\".when");
        for (var i = 0; i < m.Triggers.Count; i++)
        {
            var (t, at) = (m.Triggers[i], $"triggers[{i}] \"{m.Triggers[i].Id}\"");
            If(t.When, $"{at}.when");
            Require(t.Every is null or > 0, $"{at}.every", "must be more than 0 seconds");
            Require(t.Do.Count > 0, $"{at}.do", "is empty, so nothing would happen");
            Do(t.Do, $"{at}.do");
        }
        for (var i = 0; i < m.Endings.Count; i++)
            for (var j = 0; j < m.Endings[i].Lines.Count; j++) If(m.Endings[i].Lines[j].When, $"endings[{i}] \"{m.Endings[i].Id}\".lines[{j}].when");
        Require(ended, "triggers", "none of them has an \"end\" action, so the mission could never end");
        return problems;

        void Do(IReadOnlyList<MissionAction>? actions, string at)
        {
            for (var i = 0; i < (actions?.Count ?? 0); i++)
            {
                var (a, here) = (actions![i], $"{at}[{i}]");
                var what = new object?[] { a.Say, a.Report, a.Objectives, a.Set, a.Add, a.Spawn, a.Order, a.Stance, a.Shields, a.Tow, a.Talk, a.End, a.Currents }.Count(x => x is not null);
                Require(what == 1, here, what == 0 ? "says nothing to do" : "has more than one thing to do; give each its own { }");
                Require(a.After >= 0, $"{here}.after", "cannot be negative");
                foreach (var id in a.Objectives?.Keys ?? []) Known(objectives.Select(o => o.Id), id, $"{here}.objectives", "objective");
                foreach (var name in (a.Set?.Keys ?? []).Concat(a.Add?.Keys ?? [])) Variable(name, here);
                if (a.Spawn is { } spawn) Require(m.Ships.Any(s => s.Id == spawn && s.Later) || bodies.Any(b => b.Id == spawn && b.Later), $"{here}.spawn", $"there is no ship or body \"{spawn}\" with \"later\": true");
                if (a.Order is { } o)
                {
                    Ship(o.Ship, $"{here}.order.ship");
                    Require(o.Ship != PlayerShip && o.Ship != m.Player, $"{here}.order.ship", "the player flies this ship, so it cannot be given an order");
                    if (o.Target is not null) Object(o.Target, $"{here}.order.target");
                    Require(o.Target is not null || o.Kind == OrderKind.Hold, $"{here}.order.target", $"is needed for \"{Lower(o.Kind)}\"");
                }
                if (a.Stance is { } c) Ship(c.Of, $"{here}.stance.of");
                if (a.Shields is { } s) Ship(s.Ship, $"{here}.shields.ship");
                if (a.Tow is { } t) { Ship(t.Ship, $"{here}.tow.ship"); if (t.By is not null) Ship(t.By, $"{here}.tow.by"); }
                if (a.Talk is { } talk) Known(talks.Select(x => x.Id), talk, $"{here}.talk", "conversation");
                if (a.End is { } end) { Known(m.Endings.Select(e => e.Id), end, $"{here}.end", "ending"); ended = true; }
            }
        }

        void If(Condition? c, string at)
        {
            if (c is null) return;
            for (var i = 0; i < (c.All?.Count ?? 0); i++) If(c.All![i], $"{at}.all[{i}]");
            for (var i = 0; i < (c.Any?.Count ?? 0); i++) If(c.Any![i], $"{at}.any[{i}]");
            If(c.Not, $"{at}.not");
            if (c.Fired is { } fired) Known(m.Triggers.Select(t => t.Id), fired, $"{at}.fired", "trigger");
            if (c.Since is { } since) Known(m.Triggers.Select(t => t.Id), since.Trigger, $"{at}.since.trigger", "trigger");
            if (c.Distance is { } d)
            {
                Object(d.From, $"{at}.distance.from");
                Object(d.To, $"{at}.distance.to");
                Require(d.Under is not null || d.Over is not null, $"{at}.distance", "needs \"under\" or \"over\", in meters");
            }
            if (c.Scanned is { } scanned) Object(scanned, $"{at}.scanned");
            if (c.Sees is { } sees) Object(sees, $"{at}.sees");
            if (c.Said is { } said) Known(topics.Select(t => t.Id).Concat(replies), said, $"{at}.said", "topic or reply");
            if (c.Talking is { } talking) Known(talks.Select(t => t.Id).Concat(talks.SelectMany(t => t.Parts.Select(p => $"{t.Id}.{p.Id}"))), talking, $"{at}.talking", "conversation or part");
            if (c.Hailed is { } h) Ship(h.To, $"{at}.hailed.to");
            if (c.Answered is { } a) Ship(a.From, $"{at}.answered.from");
            if (c.Attacked is { } k) { Ship(k.Ship, $"{at}.attacked.ship"); if (k.By is not null) Ship(k.By, $"{at}.attacked.by"); }
            if (c.Event?.Ship is { } es) Object(es, $"{at}.event.ship");
            if (c.Ship is { } s) Ship(s.Id, $"{at}.ship.id");
            if (c.Part is { } p) HasPart(p.Ship, p.Id, $"{at}.part");
            if (c.Power is { } q) Ship(q.Ship, $"{at}.power.ship");
            if (c.Speed is { } pace) Ship(pace.Ship, $"{at}.speed.ship");
            if (c.Stance is { } view) Ship(view.Of, $"{at}.stance.of");
            if (c.Escalation is { } e) Ship(e.With, $"{at}.escalation.with");
            foreach (var name in c.Variables?.Keys ?? []) Variable(name, $"{at}.variables");
            foreach (var (id, option) in c.StandingOrders ?? new Dictionary<string, string>())
                if (Known(orders.Select(o => o.Id), id, $"{at}.standingOrders", "standing order"))
                    Known(orders.First(o => o.Id == id).Options.Select(o => o.Id), option, $"{at}.standingOrders.{id}", "option");
            foreach (var id in c.Objectives?.Keys ?? []) Known(objectives.Select(o => o.Id), id, $"{at}.objectives", "objective");
        }

        void Ship(string id, string at) { if (id != PlayerShip) Known(shipIds, id, at, "ship"); }
        void Object(string id, string at)
        {
            // The pieces of a rock are not there yet, but can be waited for.
            var whole = id;
            while (whole.Length > 2 && whole[^2] == '-' && whole[^1] is >= '1' and <= '3' && !places.Contains(whole)) whole = whole[..^2];
            if (id != PlayerShip && !(whole != id && bodies.Any(b => b.Id == whole && b.Adrift))) Known(places, id, at, "ship or body");
        }
        void Variable(string name, string at) => Known(m.Variables?.Keys ?? [], name, at, "variable");
        void HasPart(string ship, string part, string at)
        {
            Ship(ship, at);
            if (m.Ships.FirstOrDefault(s => s.Id == (ship == PlayerShip ? m.Player : ship)) is { } place && packages.TryGetValue(place.Package, out var spec))
                Known(spec.Subsystems.Select(p => p.Id).Concat(spec.Weapons.Select(w => w.Id)), part, at, $"part of {spec.Name}");
        }
        bool Known(IEnumerable<string> all, string id, string at, string kind)
        {
            var list = all.ToList();
            if (list.Contains(id)) return true;
            problems.Add($"{at}: there is no {kind} \"{id}\"{(list.Count == 0 ? "" : $" (there is {string.Join(", ", list.Take(12))})")}");
            return false;
        }
        void Unique(string where, IEnumerable<string> ids)
        {
            foreach (var twice in ids.GroupBy(id => id).Where(g => g.Count() > 1)) problems.Add($"{where}: the id \"{twice.Key}\" is used {twice.Count()} times");
        }
        void Require(bool ok, string at, string problem) { if (!ok) problems.Add($"{at}: {problem}"); }
        static string Lower(object value) => value.ToString()!.ToLowerInvariant();
    }
}
