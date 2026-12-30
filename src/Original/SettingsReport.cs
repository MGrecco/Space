// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;

namespace FirstLight.Original;

/// <summary>For every setting in a ship's script, whether the engine uses it. A
/// setting counts as used only if reading the ship really asked for it.</summary>
public static class SettingsReport
{
    /// <summary>Why settings are not used yet, by how their names begin.</summary>
    private static readonly (string Begins, string Why)[] Reasons =
    [
        ("SetPosition2D", "a place on the original's own displays"), ("SetIcon", "a place on the original's own displays"), ("SetIndicator", "a place on the original's own displays"),
        ("SetFiringChainString", "firing patterns: not yet"), ("SetGroups", "firing patterns: not yet"), ("SetWeaponID", "firing patterns: not yet"), ("SetAimedWeapon", "firing patterns: not yet"), ("SetDumbfire", "firing patterns: not yet"),
        ("SetFireSound", "sounds: not yet"), ("SetEngineSound", "sounds: not yet"), ("SetDeathExplosionSound", "sounds: not yet"),
        ("SetInner", "how a beam looks: not yet"), ("SetOuter", "how a beam looks: not yet"), ("SetPhaser", "how a beam looks: not yet"), ("SetTexture", "how a beam looks: not yet"), ("SetTaper", "how a beam looks: not yet"),
        ("SetMainRadius", "how a beam looks: not yet"), ("SetCoreScale", "how a beam looks: not yet"), ("SetNumSides", "how a beam looks: not yet"), ("SetPerimeterTile", "how a beam looks: not yet"), ("SetLengthTexture", "how a beam looks: not yet"), ("SetTractorBeamWidth", "how a beam looks: not yet"),
        ("SetRadius", "the size of a part: milestone 2"), ("SetDamageResolution", "damage to the hull: milestone 2"),
        ("SetCloakStrength", "cloaks: milestone 3"), ("SetMaxProbes", "probes: milestone 3"), ("SetEmittedObjectType", "shuttles and probes: milestone 3"),
        ("SetAffiliation", "sides: milestone 3"), ("SetAIString", "scripts: milestone 4"), ("SetSpecies", "scripts: milestone 4"), ("SetGenus", "scripts: milestone 4"),
        ("SetTargetable", "what can be aimed at: milestone 2"), ("SetPrimary", "what can be aimed at: milestone 2"), ("SetRotationalInertia", "collisions: milestone 2"),
        ("SetShieldGlowDecay", "how a shield looks: not yet"), ("SetNormalPowerPerSecond", "too little to matter, or for a cloak: milestone 3"),
        ("SetCritical", "losing a weapon does not end a ship"), ("SetNormalDischargeRate", "a tractor beam's charge: not yet"), ("SetMaxCharge", "a tractor beam's charge: not yet"),
        ("SetShipName", "the file name is used instead"), ("SetModelFilename", "the ship's own script names the model"),
    ];

    public static string Write(TrueShip ship)
    {
        var text = new StringBuilder($"# {ship.Source.Name}\n\nEvery setting in this ship's script, and whether the engine uses it. Numbers are used as\nthey are written; docs/BC-FIDELITY.md says how sure each rule is.\n");
        int used = 0, all = 0;
        foreach (var kind in ship.Script.GroupBy(h => h.Kind))
        {
            text.Append($"\n## {kind.Key} ({kind.Count()})\n\n");
            foreach (var setting in kind.SelectMany(Names).Distinct())
            {
                var having = kind.Where(h => Names(h).Contains(setting)).ToList();
                var known = having.Exists(h => h.Used.Contains(setting));
                all++;
                if (known) used++;
                text.Append($"- {(known ? "used    " : "NOT USED")} {setting}{(known ? "" : $": {Why(kind.Key, setting)}")}\n");
            }
        }
        text.Append($"\n{used} of {all} settings are used.\n");
        if (ship.Problems.Count > 0) text.Append("\n## To check\n\n" + string.Join("", ship.Problems.Select(p => $"- {p}\n")));
        return text.ToString();
    }

    private static IEnumerable<string> Names(Hardpoint h) => h.Settings.Keys.Concat(h.Directions.Keys).Concat(h.Colors.Keys);

    private static string Why(string kind, string setting) => kind switch
    {
        "BlinkingLight" => "lights on the hull: not yet",
        "PositionOrientation" => "camera positions: milestone 5",
        "ObjectEmitter" => "shuttles and probes: milestone 3",
        "WarpEngine" => "warp: milestone 3",
        "ImpulseEngine" or "WeaponSystem" or "TorpedoSystem" when setting is not ("SetFiringChainString" or "SetAimedWeapon" or "SetEngineSound") => "a system as a whole; damage counts on its separate parts",
        _ => Reasons.FirstOrDefault(r => setting.StartsWith(r.Begins, StringComparison.Ordinal)).Why ?? "not yet"
    };
}
