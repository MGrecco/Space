// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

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
            case ["convert", var mod, var output, .. { Length: > 0 } names]: return Convert(mod, output, names);
        }
        Console.Error.WriteLine("""
            Turns Bridge Commander ships into First Light ship packages. The mod folder is
            only read; packages are written to the output folder.

              bc-convert list    <mod folder>                          the ships in a mod
              bc-convert check   <mod folder>                          try to read them all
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
