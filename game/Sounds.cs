// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight;

/// <summary>
/// Everything that can be heard. The files in game/sounds are mixed from free
/// recordings by tools/sounds/mix.py, which also sets how loud each one is. A
/// sound with several takes (beam-1, beam-2, beam-3) never plays the same one twice
/// in a row.
/// </summary>
public partial class Sounds : Node
{
    private const int Voices = 20;

    /// <summary>Each sound and how many takes there are of it; 0 is a single file.</summary>
    private static readonly Dictionary<string, int> Takes = new()
    {
        ["beam"] = 3, ["beam-far"] = 3, ["pulse"] = 3, ["torpedo"] = 0, ["shield"] = 3, ["shield-down"] = 0, ["hull"] = 3, ["break"] = 2,
        ["crash"] = 0, ["explosion"] = 0, ["strike-team"] = 0, ["message"] = 0, ["done"] = 0, ["refused"] = 0, ["scan"] = 0, ["engines-surge"] = 0,
        ["bridge"] = 0, ["engine"] = 0, ["tractor"] = 0, ["collision"] = 0,
    };
    private readonly Dictionary<string, AudioStream[]> takes = [];
    private static float volume = 0.8f;

    private readonly List<AudioStreamPlayer> voices = [];
    private readonly Dictionary<string, (AudioStreamPlayer Player, float Level)> loops = [];
    private readonly Dictionary<string, ulong> last = [];

    /// <summary>For the automatic tours, which should not disturb anyone.</summary>
    public static bool Silent { get; set; }
    public static int Played { get; private set; }

    /// <summary>Full, half, off.</summary>
    public static string Level => volume > 0.6f ? "SOUND" : volume > 0 ? "SOUND LOW" : "SOUND OFF";
    public static void NextLevel()
    {
        volume = volume > 0.6f ? 0.3f : volume > 0 ? 0 : 0.8f;
        Apply();
    }

    private static void Apply() => AudioServer.SetBusVolumeDb(0, Silent || volume <= 0 ? -80 : Mathf.LinearToDb(volume));

    public override void _Ready()
    {
        foreach (var (name, count) in Takes)
            takes[name] = [.. (count == 0 ? [name] : Enumerable.Range(1, count).Select(i => $"{name}-{i}")).Select(file => GD.Load<AudioStream>($"res://sounds/{file}.ogg"))];
        // Many sounds at once must not distort.
        if (AudioServer.GetBusEffectCount(0) == 0) AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { CeilingDb = -1 });
        Apply();
        for (var i = 0; i < Voices; i++)
        {
            var voice = new AudioStreamPlayer();
            AddChild(voice);
            voices.Add(voice);
        }
        foreach (var name in new[] { "bridge", "engine", "tractor", "collision" })
        {
            if (takes[name][0] is AudioStreamOggVorbis steady) steady.Loop = true;
            var player = new AudioStreamPlayer { Stream = takes[name][0], VolumeDb = -80 };
            AddChild(player);
            loops[name] = (player, 0);
        }
    }

    /// <summary>Plays a sound once. The same sound is not started again within a
    /// moment, or a barrage would be only noise.</summary>
    public void Play(string name, float level = 1, float pitch = 1, int apart = 90)
    {
        var now = Time.GetTicksMsec();
        if (level < 0.02f || last.TryGetValue(name, out var before) && now - before < (ulong)apart) return;
        last[name] = now;
        // The take that was used goes to the end; one of the others comes next.
        var all = takes[name];
        var pick = Random.Shared.Next(Math.Max(1, all.Length - 1));
        var take = all[pick];
        (all[pick], all[^1]) = (all[^1], take);
        var voice = voices.Find(v => !v.Playing) ?? voices[0];
        voices.Remove(voice);
        voices.Add(voice); // the one that has played the longest comes first
        (voice.Stream, voice.PitchScale, voice.VolumeDb) = (take, pitch * (0.94f + Random.Shared.NextSingle() * 0.12f), Mathf.LinearToDb(level));
        voice.Play();
        Played++;
    }

    /// <summary>Sets how loud a steady sound should be. It gets there gradually.</summary>
    public void Hold(string name, float level, float pitch = 1)
    {
        var (player, _) = loops[name];
        loops[name] = (player, level);
        player.PitchScale = pitch;
    }

    public override void _Process(double delta)
    {
        foreach (var (player, level) in loops.Values)
        {
            var now = Mathf.MoveToward(player.Playing ? Mathf.DbToLinear(player.VolumeDb) : 0, level, (float)delta * 1.4f);
            if (now < 0.004f) { if (player.Playing) player.Stop(); continue; }
            player.VolumeDb = Mathf.LinearToDb(now);
            if (!player.Playing) player.Play();
        }
    }

    // ---- What is heard when ----

    /// <summary>What happens on our own ship is loud; the rest fades with distance.</summary>
    public void Hear(World w, SimEvent e, Ship us)
    {
        var ours = e.Ship == us.Id;
        var ship = w.FindShip(e.Ship);
        var near = ours || ship is null ? 1f : 1 / (1 + (float)(ship.Position.DistanceTo(us.Position) / 9000));
        switch (e.Kind)
        {
            case EventKind.WeaponFired when ship?.Weapons.FirstOrDefault(g => g.Id == e.Detail) is { } gun:
                switch (gun.Spec.Type)
                {
                    // Emitters fire in turn, several a second. One sound stands for the volley.
                    case WeaponType.Beam: Play(ours ? "beam" : "beam-far", near * (ship.Beams == BeamSetting.Full ? 0.75f : 0.5f), ship.Beams == BeamSetting.Full ? 1 : 1.15f, ours ? 750 : 1100); break;
                    case WeaponType.Pulse: Play("pulse", near * 0.6f, 1, 240); break;
                    case WeaponType.Torpedo: Play("torpedo", near, 1, 300); break;
                }
                break;
            // Shield and hull hits are felt aboard; a distant ship's are only seen.
            case EventKind.ShieldHit when ours: Play("shield", 0.8f, 1, 900); break;
            case EventKind.HullHit when ours: Play("hull", 0.9f, 1, 1100); break;
            case EventKind.HullHit: Play("hull", near * 0.3f, 0.8f, 2200); break;
            case EventKind.ShieldDown: Play("shield-down", ours ? 1 : near * 0.5f, 1, 500); break;
            case EventKind.PartDestroyed or EventKind.SectionLost: Play("break", ours ? 1 : near * 0.6f, 1, 700); break;
            case EventKind.Broken or EventKind.Struck: Play("explosion", 0.7f, 0.7f); break;
            case EventKind.Deflected when e.Other == us.Id: Play("crash", 1, 0.7f, 800); break;
            case EventKind.ShipDestroyed: Play("explosion", Mathf.Max(near, 0.6f)); break;
            case EventKind.Collided: Play("crash", near, 1, 800); break;
            case EventKind.Boarded: Play("strike-team", 1); break;
            case EventKind.Hailed or EventKind.Answered or EventKind.Surrendered when ours || e.Other == us.Id || e.Kind == EventKind.Surrendered: Play("message", 1, 1, 600); break;
            case EventKind.Said or EventKind.HoldRaised or EventKind.Reported: Play("message", 0.8f, 1, 900); break;
            case EventKind.ScanStarted when ours: Play("scan"); break;
            case EventKind.ScanCompleted when ours: Play("done", 1, 1, 600); break;
            case EventKind.Charging when ours: Play("engines-surge", 0.8f, 0.7f); break;
            case EventKind.Departed: Play("shield-down", near * 0.9f, 0.55f); Play("engines-surge", near, 0.5f, 0); break;
            case EventKind.Arrived: Play("shield-down", near * 0.7f, 0.8f); break;
            case EventKind.DrillDone when ours: Play("engines-surge"); break;
            case EventKind.Refused when ours: Play("refused", 1, 1, 400); break;
        }
    }

    /// <summary>The steady sounds: the bridge, the engines, a tractor beam, and the
    /// alarm before a collision.</summary>
    public void Keep(Ship us, bool paused, bool danger)
    {
        var alive = !paused && !us.Destroyed;
        var speed = us.Spec.Engines is { } engines ? (float)(us.Velocity.Length / engines.MaxSpeed) : 0;
        Hold("bridge", alive ? 0.7f : 0);
        Hold("engine", alive ? 0.12f + 0.45f * speed * (float)us.Power[PowerSystem.Engines] : 0, 0.9f + speed * 0.2f);
        Hold("tractor", alive && us.Weapons.Any(g => g.Spec.Type == WeaponType.Tractor && g.FiringAt is not null) ? 0.8f : 0);
        Hold("collision", alive && danger ? 1 : 0);
    }
}
