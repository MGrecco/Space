// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FirstLight.Core;

namespace FirstLight.BcConvert;

/// <summary>Turns one Bridge Commander ship into a ship package and a report.</summary>
internal sealed class Converter(string mod, ModShip source)
{
    /// <summary>Model files are a hundred times larger than the units the scripts
    /// and the game use. Measured over a whole mod.</summary>
    private const float ModelToScript = 0.01f;

    // How the original's numbers become ours. These are starting points for
    // tuning, chosen so that a typical converted ship is a fair match for the
    // ships that come with this game.
    private const double MetersPerUnit = 300, Speed = 95, Push = 32, Turn = 0.35, TurnPush = 0.22;
    private const double Strength = 0.62, ShieldRecharge = 0.30, BeamDamage = 0.085, ShotDamage = 0.10, TorpedoDamage = 0.30, Repairs = 0.6;

    /// <summary>The least damage a second, as a share of the hull.</summary>
    private const double LeastBite = 0.018;

    /// <summary>How hard a tractor beam pulls for each tonne of its own ship.</summary>
    private const double PullPerTonne = 167;

    /// <summary>Each side of a firing arc is opened by this many degrees. The
    /// original's arcs are narrow, and suit the way its captains fly.</summary>
    private const double Wider = 20;

    private readonly List<string> clean = [], check = [], lost = [];

    /// <summary>Writes package.json, ship.json, the model and REPORT.md to a folder.</summary>
    public string Convert(string output)
    {
        var id = Slug(source.Name);
        var folder = Path.Combine(output, id);
        Directory.CreateDirectory(folder);

        var nif = new NifFile(File.ReadAllBytes(source.ModelFile));
        var pieces = nif.Pieces().Select(Place).ToList();
        if (pieces.Count == 0) throw new InvalidDataException("the model has no shapes that can be read. " + string.Join(" ", nif.Notes.Take(3)));
        var (skins, skinOf) = Skins(pieces);
        pieces = Named(pieces);
        File.WriteAllBytes(Path.Combine(folder, $"{id}.glb"), GlbFile.Write(pieces, skins, skinOf));
        clean.Add($"The model: {pieces.Count} parts, {pieces.Sum(p => p.Corners.Length / 3):N0} triangles.");
        foreach (var (kind, count) in nif.Skipped)
            lost.Add(kind switch
            {
                "NiFlipController" => $"{count} animated texture{(count == 1 ? "" : "s")}: only the first picture is shown.",
                _ when kind.EndsWith("Light") => $"{count} light{(count == 1 ? "" : "s")} built into the model ({kind}). The game lights ships itself.",
                _ => $"{count} {kind} record{(count == 1 ? "" : "s")}."
            });
        foreach (var note in nif.Notes) check.Add(note);

        var points = pieces.SelectMany(p => p.Points).ToArray();
        var ship = Describe(id, points);
        var problems = ShipFile.Check(ship);
        foreach (var problem in problems) check.Add($"ship.json is not valid yet: {problem}");
        File.WriteAllText(Path.Combine(folder, "ship.json"), JsonSerializer.Serialize(ship, Json) + "\n");
        File.WriteAllText(Path.Combine(folder, "package.json"),
            JsonSerializer.Serialize(new PackageInfo(id, "0.1.0", "ship", new Dictionary<string, string>()), Json) + "\n");
        File.WriteAllText(Path.Combine(folder, "REPORT.md"), Report(ship, pieces));
        return folder;
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    // ---- The model ----

    /// <summary>From +y ahead and +z up to our -z ahead and +y up.</summary>
    private static Vector3 Turned(Vector3 v) => new(v.X, v.Z, -v.Y);
    private static Vec3 Ours(Vector3 v) => new(Math.Round(v.X, 4), Math.Round(v.Z, 4), Math.Round(-v.Y, 4) + 0.0);

    private static Piece Place(Piece p) => p with
    {
        Points = [.. p.Points.Select(v => Turned(v * ModelToScript))], Normals = [.. p.Normals.Select(Turned)]
    };

    private static List<Piece> Named(List<Piece> pieces)
    {
        var used = new Dictionary<string, int>();
        return [.. pieces.Select(p =>
        {
            var name = Slug(p.Name) is { Length: > 0 } slug ? slug : "part";
            used[name] = used.GetValueOrDefault(name) + 1;
            return p with { Name = used[name] == 1 ? name : $"{name}-{used[name]}" };
        })];
    }

    private (List<Skin>, List<int>) Skins(List<Piece> pieces)
    {
        var skins = new List<Skin>();
        var known = new Dictionary<string, int>();
        var skinOf = new List<int>();
        var shiny = 0;
        foreach (var piece in pieces)
        {
            var key = piece.Texture?.ToLowerInvariant() ?? $"color {piece.Color}";
            if (!known.TryGetValue(key, out var index))
            {
                known[key] = index = skins.Count;
                var picture = piece.Texture is null ? null : Picture(piece.Texture);
                if (piece.Texture is not null && picture is null) check.Add($"The picture {piece.Texture} was not found or could not be read; that part is a plain color.");
                // The pictures named _glow hold the paint, with how much each spot
                // glows in their alpha.
                var glows = picture is { UsesAlpha: true } && piece.Texture!.Contains("_glow", StringComparison.OrdinalIgnoreCase);
                var shine = piece.Texture is null ? null : Picture(Regex.Replace(piece.Texture, @"(_glow)?(\.\w+)$", "_specular$2", RegexOptions.IgnoreCase));
                if (shine is not null) shiny++;
                skins.Add(new($"skin-{index + 1}", piece.Color, picture?.ToPng(),
                    glows ? picture!.Select((r, g, b, a) => ((byte)(r * a / 255), (byte)(g * a / 255), (byte)(b * a / 255))).ToPng() : null,
                    shine?.Select((r, g, b, _) => { var s = Math.Max(r, Math.Max(g, b)); return ((byte)0, (byte)(215 - s * 0.55), (byte)(50 + s * 0.4)); }).ToPng()));
            }
            skinOf.Add(index);
            if (piece.Detail is not null && !lost.Any(l => l.StartsWith("Second textures"))) lost.Add("Second textures laid over the first (light maps or detail).");
        }
        clean.Add($"{skins.Count(s => s.Paint is not null)} textures, {skins.Count(s => s.Lights is not null)} with glowing windows and lights, {shiny} with shine maps.");
        return (skins, skinOf);
    }

    private Picture? Picture(string name)
    {
        var folder = Path.GetDirectoryName(source.ModelFile)!;
        // The largest copy is best; mods keep them in folders by quality.
        var file = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f).Equals(Path.GetFileName(name.Replace('\\', '/')), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
        if (file is null) return null;
        try { return BcConvert.Picture.ReadTga(File.ReadAllBytes(file)); }
        catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException)
        {
            check.Add($"{Path.GetFileName(file)}: {e.Message}");
            return null;
        }
    }

    // ---- The description ----

    private ShipSpec Describe(string id, Vector3[] points)
    {
        var radius = Math.Round(points.Max(p => p.Length()), 3);
        var script = source.HardpointFile is null ? [] : HardpointScript.Read(File.ReadAllText(source.HardpointFile));
        if (script.Count == 0) check.Add("There is no hardpoint script, so everything but the model is made up. Edit ship.json.");
        Hardpoint? First(string kind) => script.Find(h => h.Kind == kind);
        var ids = new HashSet<string>();
        string Id(string name)
        {
            var slug = Slug(name);
            for (var n = 2; !ids.Add(slug); n++) slug = $"{Slug(name)}-{n}";
            return slug;
        }

        var parts = new List<SubsystemSpec>();
        void Part(Hardpoint h, SubsystemKind kind, bool critical = false) => parts.Add(new(Id(h.Name), h.Name, kind, Ours(h.Position),
            Round(Math.Max(h.Number("SetMaxCondition", 1000) * Strength, 50)), Math.Clamp(1 - h.Number("SetDisabledPercentage", 0.5), 0.1, 0.9), critical));

        var hulls = script.Where(h => h.Kind == "Hull").ToList();
        var hull = hulls.Find(h => h.Number("SetCritical") != 0) ?? hulls.FirstOrDefault();
        foreach (var h in script)
            switch (h.Kind)
            {
                case "Power": Part(h, SubsystemKind.Power, critical: true); break;
                case "Shield": Part(h, SubsystemKind.Shields); break;
                case "Sensor": Part(h, SubsystemKind.Sensors); break;
                case "RepairSubsystem": Part(h, SubsystemKind.Repair); break;
                case "Hull" when h != hull && h.Name.Contains("bridge", StringComparison.OrdinalIgnoreCase): Part(h, SubsystemKind.Bridge); break;
                case "Engine" when h.Settings.TryGetValue("SetEngineType", out var type) && type[^1][0].EndsWith("EP_IMPULSE"): Part(h, SubsystemKind.Engines); break;
            }
        if (First("WeaponSystem") is { } control) Part(control, SubsystemKind.WeaponControl);
        // What the game needs but a script may not have.
        foreach (var (kind, name) in new[] { (SubsystemKind.Power, "Power plant"), (SubsystemKind.Shields, "Shield emitter"), (SubsystemKind.Sensors, "Sensors") })
            if (!parts.Any(p => p.Kind == kind))
            {
                parts.Add(new(Id(name), name, kind, Vec3.Zero, 500, Critical: kind == SubsystemKind.Power));
                check.Add($"The script has no {name.ToLowerInvariant()}, so one was made up in the middle of the ship.");
            }

        var drive = First("ImpulseEngine");
        EngineSpec? engines = null;
        if (drive is not null && drive.Number("SetMaxSpeed") > 0)
        {
            engines = new(Round(drive.Number("SetMaxSpeed") * Speed), Round(Math.Max(drive.Number("SetMaxAccel") * Push, 20)),
                Math.Round(Math.Clamp(Deg(drive.Number("SetMaxAngularVelocity")) * Turn, 3, 40), 1), Math.Round(Math.Clamp(Deg(drive.Number("SetMaxAngularAccel")) * TurnPush, 2, 40), 1));
            if (!parts.Any(p => p.Kind == SubsystemKind.Engines))
            {
                Part(drive, SubsystemKind.Engines);
                check.Add("The script gives no engine positions; the plume comes from the middle of the engine system.");
            }
        }
        else lost.Add("It has no sublight engines, so it is a station that stays put.");

        var shields = First("Shield");
        FacingValues Sides(string setting, double share)
        {
            double Side(string name) => Math.Round((shields?.Side(setting, name) ?? 1000) * share, 2);
            return new(Side("FRONT_SHIELDS"), Side("REAR_SHIELDS"), Side("TOP_SHIELDS"), Side("BOTTOM_SHIELDS"), Side("LEFT_SHIELDS"), Side("RIGHT_SHIELDS"));
        }
        double Draw(string kind) => script.Where(h => h.Kind == kind).Sum(h => h.Number("SetNormalPowerPerSecond"));
        var (plant, sensors, repair) = (First("Power"), First("Sensor"), First("RepairSubsystem"));
        var mass = Round(Math.Max(First("Ship")?.Number("SetMass") ?? 100, 1) * 10000);
        var strong = Round((hull?.Number("SetMaxCondition") ?? 8000) * Strength);
        var weapons = Weapons(script, radius, mass, Id);
        weapons = Bite(weapons, strong);
        // The scripts do not say how many are aboard, so the size of the hull decides.
        var crew = (int)Math.Clamp(strong * 0.07, 12, 2000);
        check.Add($"The mod does not say how large the crew is; {crew} was guessed from the hull. See \"crew\" in ship.json.");
        clean.Add($"{parts.Count} subsystems and {weapons.Count} weapons, with their positions{(engines is null ? "" : ", engines and turning")}, six shields and power.");
        foreach (var (kind, what) in new[] { ("CloakingSubsystem", "a cloak"), ("ObjectEmitter", "shuttle and probe bays"), ("BlinkingLight", "blinking lights"), ("PositionOrientation", "camera positions") })
            if (script.Count(h => h.Kind == kind) is > 0 and var count) lost.Add($"{char.ToUpperInvariant(what[0])}{what[1..]} ({count}): this game has no such thing yet.");
        if (script.Any(h => h.Kind == "Engine" && h.Settings.TryGetValue("SetEngineType", out var t) && t[^1][0].EndsWith("EP_WARP"))) lost.Add("Faster-than-light engines: this game has no such thing yet.");

        return new ShipSpec(source.Name, "Converted ship", $"{id}.glb", MetersPerUnit, radius,
            mass, strong,
            new(Math.Max(plant?.Number("SetPowerOutput") ?? 100, 1), plant?.Number("SetMainBatteryLimit") ?? 3000,
                new(Draw("ImpulseEngine"), Draw("Shield"), Draw("Sensor"), script.Where(h => h.Kind is "WeaponSystem" or "TorpedoSystem" && !h.Name.Contains("tractor", StringComparison.OrdinalIgnoreCase)).Sum(h => h.Number("SetNormalPowerPerSecond")))),
            engines, new(Sides("SetMaxShields", Strength), Sides("SetShieldChargePerSecond", ShieldRecharge), "#7fb8ff"),
            new(Round(Math.Clamp((sensors?.Number("SetBaseSensorRange") ?? 1000) * 120, 40000, 250000)), 40000, 8),
            new((int)Math.Clamp(repair?.Number("SetNumRepairTeams") ?? 2, 0, 6), Math.Round(Math.Clamp((repair?.Number("SetMaxRepairPoints") ?? 10) * Repairs, 2, 30), 1)),
            parts, weapons, Look: new(), Crew: new(crew, crew / 5), Size: Size());

        // Width, height and length around the middle, as the game's collisions see it.
        Vec3 Size()
        {
            double Span(Func<Vector3, float> of) => Math.Round(Math.Max(0.05, points.Max(of) - points.Min(of)), 2);
            return new(Span(p => p.X), Span(p => p.Y), Span(p => p.Z));
        }
    }

    /// <summary>The points of a beam bank. The original describes a bank as part of
    /// an oval around its position: as long as SetLength toward its front, as wide
    /// as SetWidth to its side, and open as far as its arc.</summary>
    private static List<Vector3> Strip(Hardpoint h, Vector3 ahead, Vector3 up)
    {
        var (wide, length) = ((float)h.Number("SetWidth"), (float)h.Number("SetLength"));
        if (Math.Max(wide, length) < 0.03) return [h.Position];
        var (from, to) = h.Arc("SetArcWidthAngles");
        var side = Vector3.Cross(ahead, up);
        var count = (int)Math.Clamp((to - from) / 30, 2, 12) * 2; // even, so that there is a middle
        return [.. Enumerable.Range(0, count + 1).Select(i => (from + (to - from) * i / count) * Math.PI / 180)
            .Select(angle => h.Position + ahead * length * (float)Math.Cos(angle) + side * wide * (float)Math.Sin(angle))];
    }

    private List<WeaponSpec> Weapons(List<Hardpoint> script, double radius, double mass, Func<string, string> id)
    {
        var weapons = new List<WeaponSpec>();
        var beams = script.Where(h => h.Kind == "Phaser").ToList();
        // Ships with many emitters share out about six emitters' worth. Emitters
        // fire in turn, so beyond eleven, more of them add angles but no strength.
        var share = Math.Min(1, 6.0 / Math.Clamp(beams.Count, 1, 11));
        // Shots whose script is missing match the ship's beams.
        var main = beams.Select(h => h.Colors.GetValueOrDefault("SetOuterShellColor")).FirstOrDefault(c => c is not null);
        foreach (var h in script.Where(h => h.Kind is "Phaser" or "PulseWeapon" or "TractorBeam"))
        {
            var beam = h.Kind == "Phaser";
            var aim = h.Directions.TryGetValue("SetOrientation", out var set) && set.Length == 2 ? set : [Vector3.UnitY, Vector3.UnitZ];
            var (side, rise) = (h.Arc("SetArcWidthAngles"), h.Arc("SetArcHeightAngles"));
            // Ships here circle each other, and a beam that only sees ahead hardly fires.
            var least = beam ? 60 : 0;
            var arc = new ArcSpec(Limit(Math.Max(Wider - side.From, least), 180), Limit(Math.Max(side.To + Wider, least), 180), Limit(Wider - rise.From, 90), Limit(rise.To + Wider, 90));
            var strength = Round(Math.Max(h.Number("SetMaxCondition", 800) * Strength, 50));
            var works = Math.Clamp(1 - h.Number("SetDisabledPercentage", 0.5), 0.1, 0.9);
            if (h.Kind == "TractorBeam")
            {
                // It pulls in proportion to its own ship, as those of our ships do.
                weapons.Add(new(id(h.Name), Plain(h.Name), WeaponType.Tractor, Ours(h.Position), strength, Ours(aim[0]), Ours(aim[1]), arc,
                    Round(Math.Clamp(h.Number("SetMaxDamageDistance", 100) * 60, 3000, 8000)), 0, 1, works,
                    Pull: Math.Round(mass * PullPerTonne * Math.Clamp(h.Number("SetMaxDamage", 80) / 80, 0.5, 2))));
                continue;
            }
            // The middle of the strip is where the bank itself can be hit.
            var strip = beam ? Strip(h, aim[0], aim[1]) : [h.Position];
            var color = beam ? h.Colors.GetValueOrDefault("SetOuterShellColor") : ShotColor(h, "SetModuleName");
            // A beam from a strip that lies on the hull should not pass through it.
            if (strip.Count > 1) arc = arc with { Down = Limit(5 - rise.From, 90), Up = Limit(rise.To + 5, 90) };
            weapons.Add(beam
                ? new(id(h.Name), Plain(h.Name), WeaponType.Beam, Ours(strip[strip.Count / 2]), strength, Ours(aim[0]), Ours(aim[1]), arc, 20000,
                    Math.Round(Math.Clamp(h.Number("SetMaxDamage", 400) * BeamDamage * share, 5, 150), 1), 2.8, works, Duration: 1.2,
                    Blast: Blast(h.Number("SetDamageRadiusFactor", 0.1)), FullRange: Round(Math.Clamp(h.Number("SetMaxDamageDistance", 150) * 60, 4000, 16000)),
                    Strip: strip.Count > 1 ? [.. strip.Select(p => Ours(p))] : null, Color: color)
                : new(id(h.Name), Plain(h.Name), WeaponType.Pulse, Ours(h.Position), strength, Ours(aim[0]), Ours(aim[1]), arc, 14000,
                    Math.Round(Math.Clamp((ShotFile(h, "SetModuleName", "GetDamage") ?? 300) * ShotDamage, 10, 80), 1), Math.Round(Math.Clamp(h.Number("SetCooldownTime", 0.5) * 3, 0.8, 6), 1), works, Speed: 6000, Blast: Blast(h.Number("SetDamageRadiusFactor", 0.1)), Color: color ?? main));
        }

        var tubes = script.Where(h => h.Kind == "TorpedoTube").ToList();
        var system = script.Find(h => h.Kind == "TorpedoSystem");
        var aboard = system is not null && system.Settings.TryGetValue("SetMaxTorpedoes", out var most) && most[0].Length == 2 && int.TryParse(most[0][1].Split('.')[0], out var n) ? n : 60;
        foreach (var h in tubes)
        {
            var ahead = h.Directions.TryGetValue("SetDirection", out var way) ? way[0] : Vector3.UnitY;
            var up = MathF.Abs(ahead.Z) > 0.9f ? Vector3.UnitY : Vector3.UnitZ;
            weapons.Add(new(id(h.Name), Plain(h.Name), WeaponType.Torpedo, Ours(h.Position), Round(Math.Max(h.Number("SetMaxCondition", 800) * Strength, 50)),
                Ours(ahead), Ours(up), new(45, 45, 45, 45), 45000, Math.Round(Math.Clamp((system is null ? null : ShotFile(system, "SetTorpedoScript", "GetDamage")) * TorpedoDamage ?? 200, 100, 400)),
                Math.Round(Math.Clamp(h.Number("SetReloadDelay", 40) * 0.4, 8, 30), 1), Speed: 2200, TurnRate: 25,
                Ready: (int)Math.Clamp(h.Number("SetMaxReady", 1), 1, 6), Ammunition: Math.Max(1, aboard / tubes.Count),
                Blast: Blast(h.Number("SetDamageRadiusFactor", 0.15) * 2), Guidance: Math.Clamp((system is null ? null : ShotFile(system, "SetTorpedoScript", "GetGuidanceLifetime")) ?? 8, 1, 20),
                Color: (system is null ? null : ShotColor(system, "SetTorpedoScript")) ?? main));
        }
        if (!weapons.Exists(w => w.Type != WeaponType.Tractor)) check.Add("It has no weapons.");
        return weapons;

        // The original's factor taken as a share of the ship's reach.
        double Blast(double factor) => Math.Round(Math.Clamp(factor, 0, 0.6) * radius, 3);
        static double Limit(double degrees, double most) => Math.Round(Math.Clamp(degrees, 0, most), 1);
    }

    /// <summary>Some ships hit so weakly for their size that a fight between two
    /// of them never ends. This raises their beams to about what our own ships
    /// have, counting half of what their other weapons do, since those miss.</summary>
    private List<WeaponSpec> Bite(List<WeaponSpec> weapons, double hull)
    {
        var beams = weapons.Where(w => w.Type == WeaponType.Beam).ToList();
        if (beams.Count == 0) return weapons;
        var others = weapons.Where(w => w.Type is WeaponType.Pulse or WeaponType.Torpedo).Sum(w => w.Damage / w.Recharge);
        var now = beams.Sum(w => w.Damage * w.Duration / (w.Duration + w.Recharge)) * Math.Min(1, 11.0 / beams.Count);
        var needed = hull * LeastBite - others / 2;
        if (now >= needed) return weapons;
        check.Add($"Its beams were weak for a ship this size, and were made {needed / now:0.0} times stronger.");
        return [.. weapons.Select(w => w.Type == WeaponType.Beam ? w with { Damage = Math.Round(w.Damage * needed / now, 1) } : w)];
    }

    /// <summary>The color of the glow around a shot, from its own script.</summary>
    private string? ShotColor(Hardpoint h, string setting)
    {
        if (!h.Settings.TryGetValue(setting, out var set)) return null;
        var file = Directory.GetFiles(mod, set[0][^1].Split('.')[^1] + ".py", SearchOption.AllDirectories).FirstOrDefault();
        if (file is null) return null;
        var text = File.ReadAllText(file);
        var glow = Regex.Match(text, @"Glow\w*\.SetRGBA\(([^)]*)\)");
        return glow.Success && glow.Groups[1].Value.Split(',') is { Length: >= 3 } parts ? HardpointScript.Color(parts) : null;
    }

    /// <summary>A number from the script of the shot a weapon fires, if the mod
    /// includes it: what one of its functions returns, or one of its settings.</summary>
    private double? ShotFile(Hardpoint h, string setting, string what)
    {
        if (!h.Settings.TryGetValue(setting, out var set)) return null;
        var name = set[0][^1].Split('.')[^1];
        var file = Directory.GetFiles(mod, name + ".py", SearchOption.AllDirectories).FirstOrDefault();
        if (file is null)
        {
            var note = $"The mod does not include \"{name}\", which one of its weapons fires, so the usual values were used.";
            if (!check.Contains(note)) check.Add(note);
            return null;
        }
        var pattern = what.StartsWith("Get") ? $@"def {what}\(\):\s*return\s*\(?\s*([\d.]+)" : $@"\.{what}\(\s*([\d.]+)";
        return Regex.Match(File.ReadAllText(file), pattern) is { Success: true } found
            ? double.Parse(found.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    // ---- The report ----

    private string Report(ShipSpec ship, List<Piece> pieces)
    {
        var text = new StringBuilder($"# {ship.Name}: conversion report\n\nThis ship was converted for private use from files that belong to others. Do not\nshare it unless you have the right to.\n");
        Section("Converted cleanly", clean);
        Section("Check by hand", [.. check,
            $"Firing arcs were opened by {Wider} degrees on each side, to suit how ships fly here.",
            "Strengths, damage, speed and range were scaled to suit this game. Fly it and adjust ship.json.",
            "Nothing breaks off yet. To add that, list sections in ship.json; each needs a part of the model with its name. The parts are: " + string.Join(", ", pieces.Take(30).Select(p => p.Name)) + (pieces.Count > 30 ? " and more" : "") + "."]);
        Section("Not converted", lost.Count == 0 ? ["Nothing was left out."] : lost);
        return text.ToString();

        void Section(string title, IEnumerable<string> lines)
        {
            text.Append($"\n## {title}\n\n");
            foreach (var line in lines) text.Append($"- {line}\n");
        }
    }

    /// <summary>A weapon's name, short enough for the deck.</summary>
    private static string Plain(string name) =>
        Regex.Replace(Regex.Replace(Regex.Replace(name, @"\s*(Phaser|Beam|Emitter)s?\b", "", RegexOptions.IgnoreCase), @"\bStar\b", "Stbd"), @"\bForward\b", "Fore").Trim() is { Length: > 0 } plain ? plain : name;

    private static double Deg(double radians) => radians * 180 / Math.PI;
    private static double Round(double value) => Math.Round(value);
    public static string Slug(string name) => Regex.Replace(Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
}
