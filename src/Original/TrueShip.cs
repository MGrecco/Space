// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using FirstLight.Core;

namespace FirstLight.Original;

/// <summary>
/// A ship as the original game describes it, with every number as it is written.
/// Lengths are only given in meters instead of the game's own unit. What the numbers
/// mean where the scripts do not say is listed in docs/BC-FIDELITY.md.
/// </summary>
public sealed class TrueShip
{
    /// <summary>Meters in one unit of the original.</summary>
    public const double Meters = 175;

    /// <summary>Tonnes in one unit of mass. Only matters next to our own rocks.</summary>
    private const double Tonnes = 10000;

    /// <summary>The least a beam lasts, in seconds, however fast its charge drains.</summary>
    private const double ShortestBeam = 1;

    /// <summary>How long a pulse or torpedo flies, in seconds.</summary>
    private const double Flies = 60;

    /// <summary>How far to the side of its tube a torpedo can be sent, in degrees.</summary>
    private const double TubeCone = 45;

    // For a shot whose script is missing.
    private const double UsualDamage = 500, UsualSpeed = 19, UsualGuidance = 6, UsualTurning = 0.15;

    private readonly GameFolders game;
    private readonly HashSet<string> ids = [];
    private readonly List<string> problems = [];

    private TrueShip(GameFolders game, ModShip source)
    {
        this.game = game;
        Source = source;
        Model = ShipModel.Read(source.ModelFile);
        Script = source.HardpointFile is null ? throw new InvalidDataException("its hardpoint script was not found; it may only be there in compiled form, which cannot be read yet")
            : HardpointScript.Read(File.ReadAllText(source.HardpointFile));
        Spec = Describe();
        problems.AddRange(ShipFile.Check(Spec));
    }

    public static TrueShip Read(GameFolders game, ModShip source) => new(game, source);

    public ModShip Source { get; }
    public ShipModel Model { get; }
    public IReadOnlyList<Hardpoint> Script { get; }
    public ShipSpec Spec { get; }

    /// <summary>What was missing or made no sense.</summary>
    public IReadOnlyList<string> Problems => problems;

    private ShipSpec Describe()
    {
        var points = Model.Pieces.SelectMany(p => p.Points).ToArray();
        Hardpoint? First(string kind) => Script.FirstOrDefault(h => h.Kind == kind);
        IEnumerable<Hardpoint> All(params string[] kinds) => Script.Where(h => kinds.Contains(h.Kind));

        var hull = All("Hull").FirstOrDefault(h => h.Number("SetCritical") != 0) ?? First("Hull");
        var parts = new List<SubsystemSpec>();
        foreach (var h in Script)
        {
            SubsystemKind? kind = h.Kind switch
            {
                "Power" => SubsystemKind.Power, "Shield" => SubsystemKind.Shields, "Sensor" => SubsystemKind.Sensors,
                "RepairSubsystem" => SubsystemKind.Repair, "CloakingSubsystem" => SubsystemKind.Cloak, "Hull" when h != hull => SubsystemKind.Structure,
                "Engine" => h.Word("SetEngineType") == "EP_WARP" ? SubsystemKind.Warp : SubsystemKind.Engines, _ => null
            };
            if (kind is { } known) parts.Add(Part(h, known));
        }
        var drive = First("ImpulseEngine");
        EngineSpec? engines = null;
        if (drive is not null && drive.Number("SetMaxSpeed") > 0 && First("Ship")?.Number("SetStationary") is not > 0)
        {
            engines = new(drive.Number("SetMaxSpeed") * Meters, drive.Number("SetMaxAccel") * Meters, Degrees(drive.Number("SetMaxAngularVelocity")), Degrees(drive.Number("SetMaxAngularAccel")));
            if (!parts.Exists(p => p.Kind == SubsystemKind.Engines)) parts.Add(Part(drive, SubsystemKind.Engines));
        }

        var (shield, plant, repair, sensor) = (First("Shield"), First("Power"), First("RepairSubsystem"), First("Sensor"));
        FacingValues Sides(string setting)
        {
            double Side(string name) => shield?.Side(setting, name) ?? 0;
            return new(Side("FRONT_SHIELDS"), Side("REAR_SHIELDS"), Side("TOP_SHIELDS"), Side("BOTTOM_SHIELDS"), Side("LEFT_SHIELDS"), Side("RIGHT_SHIELDS"));
        }
        double Draw(IEnumerable<Hardpoint> systems) => systems.Sum(h => h.Number("SetNormalPowerPerSecond"));
        var guns = All("WeaponSystem", "TorpedoSystem").ToList();
        var tractors = guns.Where(h => TypeOf(h) == WeaponType.Tractor).ToList();
        var teams = (int)(repair?.Number("SetNumRepairTeams") ?? 0);
        var torpedoes = Torpedoes(First("TorpedoSystem"));

        return new ShipSpec(Source.Name, "", "", Meters, Math.Round(points.Max(p => p.Length()), 4), (First("Ship")?.Number("SetMass", 100) ?? 100) * Tonnes, hull?.Number("SetMaxCondition") ?? 0,
            new(plant?.Number("SetPowerOutput") ?? 0, plant?.Number("SetMainBatteryLimit") ?? 0,
                new(Draw(All("ImpulseEngine")), Draw(All("Shield")), Draw(All("Sensor")), Draw(guns.Except(tractors)))),
            engines, new(Sides("SetMaxShields"), Sides("SetShieldChargePerSecond"), shield?.Color("SetShieldGlowColor") ?? "#7fb8ff"),
            new((sensor?.Number("SetBaseSensorRange") ?? 0) * Meters, (sensor?.Number("SetBaseSensorRange") ?? 0) * Meters, 8),
            new(teams, teams > 0 ? repair!.Number("SetMaxRepairPoints") / teams : 0),
            parts, Weapons(torpedoes), Look: new(), Size: Size(),
            Original: new(plant?.Number("SetBackupBatteryLimit") ?? 0, plant?.Number("SetMainConduitCapacity") ?? 0, plant?.Number("SetBackupConduitCapacity") ?? 0, Draw(tractors),
                [.. guns.Where(h => h.Number("SetSingleFire") != 0).Select(TypeOf).Distinct().Order()], torpedoes, Complexity(hull)));

        Vec3 Size()
        {
            double Span(Func<Vector3, float> of) => Math.Round(Math.Max(0.01, points.Max(of) - points.Min(of)), 4);
            return new(Span(p => p.X), Span(p => p.Y), Span(p => p.Z));
        }
    }

    private SubsystemSpec Part(Hardpoint h, SubsystemKind kind) =>
        new(Id(h.Name), h.Name, kind, ShipModel.Ours(h.Position), h.Number("SetMaxCondition"), h.Number("SetDisabledPercentage"), h.Number("SetCritical") != 0, Complexity(h));

    private static double Complexity(Hardpoint? h) => h?.Number("SetRepairComplexity") is > 0 and var c ? c : 1;

    private static WeaponType TypeOf(Hardpoint system) => system.Word("SetWeaponSystemType") switch
    {
        "WST_PHASER" => WeaponType.Beam, "WST_TRACTOR" => WeaponType.Tractor, "WST_PULSE" => WeaponType.Pulse, _ => WeaponType.Torpedo
    };

    private string Id(string name)
    {
        var slug = ShipModel.Slug(name);
        for (var n = 2; !ids.Add(slug); n++) slug = $"{ShipModel.Slug(name)}-{n}";
        return slug;
    }

    // ---- Weapons ----

    /// <summary>The kinds of torpedo aboard, in the order of their slots.</summary>
    private List<TorpedoType> Torpedoes(Hardpoint? system)
    {
        var kinds = new List<TorpedoType>();
        if (system is null) return kinds;
        var most = (int)system.Number("SetNumAmmoTypes", 99);
        foreach (var named in system.All("SetTorpedoScript").Where(s => s.Length == 2).GroupBy(s => s[0]).Select(g => g.Last()).OrderBy(s => int.Parse(s[0])).Take(most))
        {
            var aboard = system.All("SetMaxTorpedoes").LastOrDefault(s => s.Length == 2 && s[0] == named[0]) is { } count ? (int)Number(count[1]) : 0;
            var shot = Shot(named[1]);
            kinds.Add(new(shot?.Name ?? named[1].Split('.')[^1], aboard, shot?.Damage ?? UsualDamage, (shot?.Speed ?? UsualSpeed) * Meters,
                Degrees(shot?.Turning ?? UsualTurning), shot?.Guidance ?? UsualGuidance, shot?.Glow));
        }
        return kinds;
    }

    private List<WeaponSpec> Weapons(List<TorpedoType> torpedoes)
    {
        var weapons = new List<WeaponSpec>();
        foreach (var h in Script)
        {
            if (h.Kind is not ("Phaser" or "PulseWeapon" or "TractorBeam" or "TorpedoTube")) continue;
            var tube = h.Kind == "TorpedoTube";
            var aim = tube ? h.Ways("SetDirection", Vector3.UnitY) : h.Ways("SetOrientation", Vector3.UnitY, Vector3.UnitZ);
            var up = tube ? h.Ways("SetRight", MathF.Abs(aim[0].Z) > 0.9f ? Vector3.UnitY : Vector3.UnitZ)[0] : aim[1];
            // An arc is around its own axes, so a tube's may be any two at right angles.
            if (Vector3.Cross(aim[0], up).Length() < 0.01f) up = MathF.Abs(aim[0].Z) > 0.9f ? Vector3.UnitY : Vector3.UnitZ;
            var arc = new ArcSpec(TubeCone, TubeCone, TubeCone, TubeCone);
            if (!tube)
            {
                var (side, rise) = (h.Arc("SetArcWidthAngles"), h.Arc("SetArcHeightAngles"));
                arc = new(Math.Clamp(-side.From, -180, 180), Math.Clamp(side.To, -180, 180), Math.Clamp(-rise.From, -90, 90), Math.Clamp(rise.To, -90, 90));
            }
            var spec = new WeaponSpec(Id(h.Name), h.Name, WeaponType.Beam, ShipModel.Ours(h.Position), h.Number("SetMaxCondition"), ShipModel.Ours(aim[0]), ShipModel.Ours(up), arc,
                h.Number("SetMaxDamageDistance") * Meters, h.Number("SetMaxDamage"), 1, h.Number("SetDisabledPercentage"), Blast: h.Number("SetDamageRadiusFactor"), Complexity: Complexity(h));
            // How long an empty charge takes to fill, and the share a weapon needs to fire.
            var full = Math.Max(h.Number("SetMaxCharge", 1), 1e-6);
            var fills = full / Math.Max(h.Number("SetRechargeRate", 1), 1e-6);
            var needs = Math.Clamp(h.Number("SetMinFiringCharge", full) / full, 1e-6, 1);
            weapons.Add(h.Kind switch
            {
                "Phaser" => Beam(h, spec with { Recharge = fills, FiresAt = needs, Duration = Math.Max(full / Math.Max(h.Number("SetNormalDischargeRate", 1), 1e-6), ShortestBeam),
                    FullRange = 0.001, Faintest = 0, Color = h.Color("SetOuterShellColor") }, aim),
                "PulseWeapon" => Pulse(h, spec with { Type = WeaponType.Pulse, Recharge = fills, FiresAt = needs,
                    ShotCost = Math.Clamp(h.Number("SetNormalDischargeRate", 1) / full, 1e-6, 1), Cooldown = h.Number("SetCooldownTime") }),
                // Its strength is taken as a force in the original's own units.
                "TractorBeam" => spec with { Type = WeaponType.Tractor, Damage = 0, Pull = spec.Damage * Meters * Tonnes },
                _ => Tube(h, spec with { Type = WeaponType.Torpedo, Recharge = Math.Max(h.Number("SetReloadDelay", 40), 0.05), Ready = Math.Max(1, (int)h.Number("SetMaxReady", 1)), Cooldown = h.Number("SetImmediateDelay") })
            });
        }
        return weapons;

        WeaponSpec Beam(Hardpoint h, WeaponSpec spec, Vector3[] aim)
        {
            var strip = ShipModel.Strip(h, aim[0], aim[1]);
            return strip.Count < 2 ? spec : spec with { Strip = [.. strip.Select(ShipModel.Ours)], Position = ShipModel.Ours(strip[strip.Count / 2]) };
        }

        WeaponSpec Pulse(Hardpoint h, WeaponSpec spec)
        {
            var shot = Shot(h.All("SetModuleName") is { Count: > 0 } set ? set[^1][0] : "");
            return spec with { Damage = shot?.Damage ?? UsualDamage, Speed = (shot?.Speed ?? UsualSpeed) * Meters, Color = shot?.Glow };
        }

        WeaponSpec Tube(Hardpoint h, WeaponSpec spec)
        {
            var first = torpedoes.FirstOrDefault();
            var speed = first?.Speed ?? UsualSpeed * Meters;
            return spec with { Damage = first?.Damage ?? 0, Speed = speed, Range = torpedoes.Select(t => t.Speed).DefaultIfEmpty(speed).Max() * Flies, TurnRate = first?.TurnRate ?? 0, Guidance = first?.Guidance ?? 0, Color = first?.Color };
        }
    }

    private ShotScript? Shot(string name)
    {
        if (game.Shot(name) is { } shot) return shot;
        var missing = $"\"{name.Split('.')[^1]}\", which one of its weapons fires, is in none of the folders, so usual values stand in for it";
        if (!problems.Contains(missing)) problems.Add(missing);
        return null;
    }

    private static double Degrees(double radians) => radians * 180 / Math.PI;
    private static double Number(string text) => double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0;
}
