// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using FirstLight.Core;
using FirstLight.Original;

namespace FirstLight.BcConvert;

internal static class Program
{
    private static int Main(string[] arguments)
    {
        switch (arguments)
        {
            case ["check", var mod]: return Check(mod);
            case ["list", var mod]:
                foreach (var ship in ModShip.Find(mod)) Console.WriteLine(ship.Name);
                return 0;
            case ["report", var folder, var name]:
                var game = new GameFolders([folder]);
                if (game.Ship(name) is not { } found) { Console.Error.WriteLine($"{name}: there is no such ship. \"bc-convert list\" shows them."); return 1; }
                Console.Write(SettingsReport.Write(TrueShip.Read(game, found)));
                return 0;
            case ["duel", var folder, .. { Length: > 1 } pair]: return Duel(new GameFolders([folder]), pair);
            case ["true", var folder]: return ReadAll(new GameFolders([folder]));
            case ["convert", var mod, var output, .. { Length: > 0 } names]: return Convert(mod, output, names);
        }
        Console.Error.WriteLine("""
            Turns Bridge Commander ships into First Light ship packages. The mod folder is
            only read; packages are written to the output folder.

              bc-convert list    <mod folder>                          the ships in a mod
              bc-convert check   <mod folder>                          try to read them all
              bc-convert report  <mod folder> <ship>                   each setting, used or not
              bc-convert true    <mod folder>                          read them all as the engine does
              bc-convert duel    <mod folder> <ship> <ship> ...        let pairs fight, and say how it went
              bc-convert convert <mod folder> <output folder> <ship>... convert some
            """);
        return 2;
    }

    private static int Convert(string mod, string output, string[] names)
    {
        if (Path.GetFullPath(output).StartsWith(Path.GetFullPath(mod))) { Console.Error.WriteLine("The output folder cannot be inside the mod folder."); return 2; }
        var ships = ModShip.Find(mod);
        var failed = 0;
        foreach (var name in names)
        {
            if (ships.Find(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } ship)
            {
                Console.Error.WriteLine($"{name}: there is no such ship in this mod. \"bc-convert list\" shows them.");
                failed++;
                continue;
            }
            try { Console.WriteLine($"{ship.Name}: written to {new Converter(mod, ship).Convert(output)}"); }
            catch (Exception e) when (e is InvalidDataException or IOException or FormatException)
            {
                Console.Error.WriteLine($"{ship.Name}: {e.Message}");
                failed++;
            }
        }
        return failed == 0 ? 0 : 1;
    }

    /// <summary>Each two ships named fight by themselves, for ten minutes at most.</summary>
    private static int Duel(GameFolders game, string[] names)
    {
        foreach (var pair in names.Chunk(2).Where(p => p.Length == 2))
        {
            if (pair.Select(game.Ship).ToList() is not [{ } a, { } b]) { Console.Error.WriteLine($"{string.Join(" or ", pair)}: there is no such ship."); return 1; }
            var session = new Session();
            foreach (var addition in Enum.GetValues<Addition>()) session.Send(new TurnOff(addition));
            foreach (var side in new[] { "a", "b" })
                session.Send(new AddFaction(new Faction(side, side, new Shift(0, 0, 0), new Dictionary<Gesture, Shift>(), Shame: 100, Discipline: 100)));
            session.Send(new AddShip("a", TrueShip.Read(game, a).Spec, "a", Vec3.Zero, Vec3.Ahead, new Order(OrderKind.Attack, "b")));
            session.Send(new AddShip("b", TrueShip.Read(game, b).Spec, "b", new Vec3(0, 1500, -26000), new Vec3(0, 0, 1), new Order(OrderKind.Attack, "a")));
            var world = session.World;
            if (world.Ships.Count < 2) { Console.WriteLine($"{a.Name} - {b.Name}: refused. {world.Events[^1].Detail}"); continue; }
            Ship first = world.Ships[0], second = world.Ships[1];
            while (world.Seconds < 600 && !first.Destroyed && !second.Destroyed && !first.Surrendered && !second.Surrendered) session.Send(new Tick());
            double Dealt(EventKind kind, Ship to) => world.Events.Where(e => e.Kind == kind && e.Ship == to.Id).Sum(e => e.Amount);
            Console.WriteLine($"{a.Name} - {b.Name}: {world.Seconds:0} s. " + string.Join("; ", new[] { first, second }.Select(s =>
                $"{(s.Destroyed ? "LOST" : s.Surrendered ? "gave up" : "afloat")} hull {s.Hull / s.Spec.Hull * 100:0}%, took {Dealt(EventKind.ShieldHit, s):0} on shields and {Dealt(EventKind.HullHit, s):0} on the hull, battery {s.Battery / Math.Max(1, s.Spec.Power.Battery) * 100:0}%, supply {s.Supply:0.00}, parts lost {s.Parts.Count(p => p.Destroyed)}/{s.Parts.Count()}")));
        }
        return 0;
    }

    /// <summary>Reads every ship the way the engine does, numbers and all.</summary>
    private static int ReadAll(GameFolders game)
    {
        int good = 0, bad = 0;
        var problems = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var source in game.Ships)
        {
            try
            {
                var ship = TrueShip.Read(game, source);
                if (ShipFile.Check(ship.Spec) is { Count: > 0 } wrong) { bad++; Console.WriteLine($"{source.Name}: {string.Join("; ", wrong)}"); }
                else good++;
                foreach (var problem in ship.Problems) problems[problem] = problems.GetValueOrDefault(problem) + 1;
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or FormatException)
            {
                bad++;
                Console.WriteLine($"{source.Name}: {e.Message}");
            }
        }
        foreach (var (problem, count) in problems.OrderByDescending(p => p.Value)) Console.WriteLine($"{count,5}  {problem}");
        Console.WriteLine($"{good} ships can be used, {bad} cannot.");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>Reads every ship in a mod without writing anything, and says how it went.</summary>
    private static int Check(string mod)
    {
        int good = 0, bad = 0;
        var skipped = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var scales = new SortedDictionary<float, int>();
        foreach (var ship in ModShip.Find(mod))
        {
            try
            {
                var nif = new NifFile(File.ReadAllBytes(ship.ModelFile));
                var pieces = nif.Pieces();
                if (pieces.Count == 0) throw new InvalidDataException("it has no shapes. " + string.Join(" ", nif.Notes.Take(2)));
                good++;
                foreach (var (kind, count) in nif.Skipped) skipped[kind] = skipped.GetValueOrDefault(kind) + count;
                foreach (var note in nif.Notes) Console.WriteLine($"{ship.Name}: {note}");
                if (ship.HardpointFile is null) continue;
                var weapons = HardpointScript.Read(File.ReadAllText(ship.HardpointFile)).Where(h => h.Kind is "Phaser" or "PulseWeapon" or "TorpedoTube").Select(h => h.Position).ToList();
                if (weapons.Count < 4) continue;
                var points = pieces.SelectMany(p => p.Points).ToArray();
                if (points.Length > 4000) points = [.. points.Where((_, i) => i % (points.Length / 4000 + 1) == 0)];
                var best = Enumerable.Range(0, 81).Select(i => MathF.Pow(10, -3 + i / 20f)).MinBy(s => ModShip.Misfit(points, weapons, s));
                scales[MathF.Round(best, 4)] = scales.GetValueOrDefault(MathF.Round(best, 4)) + 1;
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException)
            {
                bad++;
                Console.WriteLine($"{ship.Name}: {e.Message}");
            }
        }
        Console.WriteLine($"{good} models read, {bad} not.");
        Console.WriteLine($"Skipped records: {string.Join(", ", skipped.Select(s => $"{s.Key} {s.Value}"))}");
        Console.WriteLine($"Best scale from model to script: {string.Join(", ", scales.Select(s => $"{s.Key}: {s.Value}"))}");
        return bad == 0 ? 0 : 1;
    }
}
