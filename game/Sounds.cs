// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight;

/// <summary>
/// Everything that can be heard. The sounds are not recordings: each is worked
/// out here from waves and noise when the game starts, so there is nothing to
/// license and every one can be changed by changing a number.
/// </summary>
public partial class Sounds : Node
{
    private const int Rate = 32000;
    private const int Voices = 20;
    private static readonly Dictionary<string, AudioStreamWav> made = [];
    private static float volume = 0.8f;

    private readonly List<AudioStreamPlayer> voices = [];
    private readonly Dictionary<string, (AudioStreamPlayer Player, float Level)> loops = [];
    private readonly Dictionary<string, ulong> last = [];

    /// <summary>For the automatic tours, which should not disturb anyone.</summary>
    public static bool Silent { get; set; }
    public static int Played { get; private set; }
    public static IReadOnlyDictionary<string, AudioStreamWav> All { get { Make(); return made; } }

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
        Make();
        Apply();
        for (var i = 0; i < Voices; i++)
        {
            var voice = new AudioStreamPlayer();
            AddChild(voice);
            voices.Add(voice);
        }
        foreach (var name in new[] { "bridge", "engine", "tractor", "collision" })
        {
            var player = new AudioStreamPlayer { Stream = made[name], VolumeDb = -80 };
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
        var voice = voices.Find(v => !v.Playing) ?? voices[0];
        voices.Remove(voice);
        voices.Add(voice); // the one that has played the longest comes first
        (voice.Stream, voice.PitchScale, voice.VolumeDb) = (made[name], pitch * (0.97f + Random.Shared.NextSingle() * 0.06f), Mathf.LinearToDb(level));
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
            var now = Mathf.MoveToward(player.Playing ? Mathf.DbToLinear(player.VolumeDb) : 0, level, (float)delta * 2.5f);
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
                // Each people's weapons have a pitch as well as a color.
                var voice = 0.85f + new Color(gun.Spec.Color ?? w.Factions[ship.Faction].WeaponColor).H * 0.7f;
                switch (gun.Spec.Type)
                {
                    case WeaponType.Beam: Play(ours ? "beam" : "beam far", near * (ship.Beams == BeamSetting.Full ? 0.5f : 0.3f), voice * (ship.Beams == BeamSetting.Full ? 1 : 1.4f), 160); break;
                    case WeaponType.Pulse: Play("pulse", near * 0.45f, voice, 70); break;
                    case WeaponType.Torpedo: Play("torpedo", near * 0.8f); break;
                }
                break;
            case EventKind.ShieldHit: Play("shield", near * (ours ? 0.45f : 0.22f), ours ? 0.9f : 1.15f, 260); break;
            case EventKind.HullHit: Play("hull", near * (ours ? 0.7f : 0.25f), 1, 300); break;
            case EventKind.ShieldDown: Play("shield down", near * 0.8f, ours ? 0.9f : 1.2f); if (ours) Play("alert", 0.5f); break;
            case EventKind.PartDestroyed: Play("crunch", near * 0.7f, 1.1f); if (ours) Play("alert", 0.5f); break;
            case EventKind.SectionLost: Play("crash", near * 0.7f, 1.2f); break;
            case EventKind.ShipDestroyed: Play("explosion", Mathf.Max(near, 0.5f)); break;
            case EventKind.Collided: Play("crash", near); Play("hull", near, 0.7f); break;
            case EventKind.Ramming when !ours: Play("alert", 0.9f, 0.8f); break;
            case EventKind.Boarded: Play("pods", 0.6f); if (ours) Play("alert", 0.8f); break;
            case EventKind.Captured or EventKind.Surrendered or EventKind.Mutiny: Play("news", 0.6f); break;
            case EventKind.Hailed or EventKind.Answered when ours || e.Other == us.Id: Play("hail", 0.45f); break;
            case EventKind.Detected when ours: Play("contact", 0.35f); break;
            case EventKind.ScanStarted when ours: Play("scan", 0.35f); break;
            case EventKind.ScanCompleted when ours: Play("news", 0.35f, 1.3f); break;
            case EventKind.PartRepaired when ours: Play("news", 0.35f, 1.5f); break;
            case EventKind.DrillDone when ours: Play("drill", 0.5f); break;
            case EventKind.Refused when ours: Play("refused", 0.4f); break;
        }
    }

    /// <summary>The steady sounds: the bridge, the engines, a tractor beam, and the
    /// alarm before a collision.</summary>
    public void Keep(Ship us, bool paused, bool danger)
    {
        var alive = !paused && !us.Destroyed;
        var speed = us.Spec.Engines is { } engines ? (float)(us.Velocity.Length / engines.MaxSpeed) : 0;
        Hold("bridge", alive ? 0.16f : 0);
        Hold("engine", alive ? 0.06f + 0.22f * speed * (float)us.Power[PowerSystem.Engines] : 0, 0.8f + speed * 0.4f);
        Hold("tractor", alive && us.Weapons.Any(g => g.Spec.Type == WeaponType.Tractor && g.FiringAt is not null) ? 0.3f : 0);
        Hold("collision", alive && danger ? 0.5f : 0);
    }

    // ---- How they are made ----

    private static void Make()
    {
        if (made.Count > 0) return;
        const float turn = Mathf.Tau;
        float Sine(float t, float hertz) => Mathf.Sin(t * hertz * turn);
        float Fall(float t, float speed) => Mathf.Exp(-t * speed);

        Add("beam", 1.4f, (t, n) => Swell(t, 1.4f, 0.03f, 0.35f) * (0.5f * Rough(t, 118) + 0.35f * Rough(t, 177.6f) + 0.18f * Sine(t, 1180 + 40 * Sine(t, 9)) * (0.6f + 0.4f * Sine(t, 31)) + 0.12f * n.Low(0.35f)));
        Add("beam far", 1.2f, (t, n) => Swell(t, 1.2f, 0.05f, 0.4f) * (0.6f * Rough(t, 92) + 0.3f * Rough(t, 138.7f) + 0.2f * n.Low(0.1f)));
        Add("pulse", 0.32f, (t, n) => Fall(t, 11) * (Sine(t, 0) + 0.8f * Mathf.Sin(turn * (180 * t + 620 * (1 - Fall(t, 14)) / 14)) + 0.25f * n.Low(0.5f)));
        Add("torpedo", 1.3f, (t, n) => 0.9f * Fall(t, 9) * Sine(t, 62) + Swell(t, 1.3f, 0.06f, 1.0f) * (0.75f * n.Low(0.16f * Fall(t, 1.6f) + 0.02f) * 3 + 0.12f * Sine(t, 420 - 170 * t)));
        Add("shield", 0.9f, (t, n) => Fall(t, 5.5f) * (0.35f * Sine(t, 523) + 0.3f * Sine(t, 787) * Sine(t, 13) + 0.25f * Sine(t, 1311) * Fall(t, 5) + 0.5f * n.Low(0.25f)));
        Add("shield down", 1.1f, (t, n) => Fall(t, 2.6f) * (0.6f * Mathf.Sin(turn * (90 * t + 640 * (1 - Fall(t, 3)) / 3)) + 0.5f * n.Low(0.3f * Fall(t, 3))));
        Add("hull", 0.7f, (t, n) => Fall(t, 7) * (0.8f * Sine(t, 54) + 0.45f * Sine(t, 87)) + Fall(t, 16) * 1.4f * n.Low(0.2f));
        Add("crunch", 1.0f, (t, n) => Fall(t, 4.5f) * (1.6f * n.Low(0.12f) * (0.5f + 0.5f * Mathf.Sign(Sine(t, 23 - 9 * t))) + 0.3f * Sine(t, 143) + 0.2f * Sine(t, 317) * Fall(t, 4)));
        Add("crash", 2.6f, (t, n) => Mathf.Tanh(Fall(t, 1.7f) * (7 * n.Low(0.07f) + 0.5f * Sine(t, 41)) + Fall(t, 2.4f) * (0.28f * Sine(t, 213) + 0.22f * Sine(t, 341) + 0.18f * Sine(t, 577) + 0.12f * Sine(t, 911)) * (0.6f + 0.4f * Sine(t, 17 - 4 * t)) + 0.4f * Fall(t, 16) * n.Raw()));
        Add("explosion", 4.0f, (t, n) => Mathf.Min(1, t * 60) * Mathf.Tanh(Fall(t, 1.1f) * 14 * n.Low(0.035f + 0.2f * Fall(t, 5)) + Fall(t, 1.6f) * 0.8f * Sine(t, 34 + 20 * Fall(t, 3))));
        Add("pods", 0.9f, (t, n) => Swell(t, 0.9f, 0.05f, 0.5f) * (1.1f * n.Low(0.12f) + 0.25f * Sine(t, 260 + 260 * t)));
        Add("alert", 0.55f, (t, _) => Swell(t % 0.27f, 0.27f, 0.01f, 0.08f) * (0.5f * Sine(t, 494) + 0.3f * Sine(t, 740)));
        Add("hail", 0.7f, (t, _) => Fall(t % 0.2f, 9) * 0.6f * Sine(t, t < 0.2f ? 587 : t < 0.4f ? 880 : 784) * (t < 0.6f ? 1 : 0));
        Add("news", 0.6f, (t, _) => 0.5f * (Fall(t, 7) * Sine(t, 659) + (t > 0.12f ? Fall(t - 0.12f, 7) * Sine(t, 988) : 0)));
        Add("contact", 0.4f, (t, _) => 0.6f * Fall(t, 11) * Sine(t, 1046));
        Add("scan", 1.6f, (t, _) => Swell(t, 1.6f, 0.2f, 0.6f) * 0.4f * Sine(t, 700 + 90 * Sine(t, 3)) * (0.5f + 0.5f * Sine(t, 11)));
        Add("drill", 0.5f, (t, _) => 0.5f * Swell(t, 0.5f, 0.02f, 0.2f) * Sine(t, 330 + 700 * t));
        Add("refused", 0.3f, (t, _) => 0.5f * Swell(t, 0.3f, 0.01f, 0.1f) * Rough(t, 165));
        Add("click", 0.05f, (t, _) => 0.5f * Fall(t, 90) * Sine(t, 1700));
        // Steady sounds last a whole number of waves, so that they join up.
        Add("bridge", 4, (t, n) => 0.35f * Sine(t, 55) + 0.2f * Sine(t, 82.5f) * (0.7f + 0.3f * Sine(t, 0.25f)) + 0.9f * n.Low(0.012f), loop: true);
        Add("engine", 2, (t, n) => 0.5f * Rough(t, 38) + 0.35f * Rough(t, 57.5f) + 1.6f * n.Low(0.03f), loop: true);
        Add("tractor", 2, (t, n) => (0.5f * Sine(t, 146) + 0.4f * Sine(t, 219.5f)) * (0.65f + 0.35f * Sine(t, 5)) + 0.4f * n.Low(0.05f), loop: true);
        Add("collision", 1, (t, _) => 0.55f * Swell(t % 0.5f, 0.5f, 0.02f, 0.16f) * (Rough(t, t % 1 < 0.5f ? 440 : 330) * 0.7f + 0.4f * Sine(t, t % 1 < 0.5f ? 880 : 660)), loop: true);

        // A soft-edged wave with a few overtones: rough, but not harsh.
        static float Rough(float t, float hertz)
        {
            var at = t * hertz * Mathf.Tau;
            return 0.6f * (Mathf.Sin(at) + Mathf.Sin(2 * at) / 2 + Mathf.Sin(3 * at) / 3 + Mathf.Sin(4 * at) / 5);
        }
        static float Swell(float t, float length, float rise, float fade) => Mathf.Clamp(t / rise, 0, 1) * Mathf.Clamp((length - t) / fade, 0, 1);
    }

    /// <summary>Works a sound out sample by sample, and evens out its loudness.</summary>
    private static void Add(string name, float seconds, Func<float, Noise, float> wave, bool loop = false)
    {
        var count = (int)(seconds * Rate);
        var overlap = loop ? Rate / 4 : 0;
        var noise = new Noise(name.Length * 7 + name[0]);
        var all = new float[count + overlap];
        for (var i = 0; i < all.Length; i++) all[i] = wave((float)i / Rate, noise);
        // The end of a loop fades into its beginning, so that noise joins up too.
        for (var i = 0; i < overlap; i++)
        {
            var part = (float)i / overlap;
            all[i] = all[i] * part + all[count + i] * (1 - part);
        }
        var peak = 0.001f;
        for (var i = 0; i < count; i++) peak = Mathf.Max(peak, Mathf.Abs(all[i]));
        var data = new byte[count * 2];
        for (var i = 0; i < count; i++)
        {
            var edge = loop ? 1 : Mathf.Min(1, (count - i) / 200f); // no click at the end
            BitConverter.TryWriteBytes(data.AsSpan(i * 2), (short)(all[i] / peak * edge * 30000));
        }
        made[name] = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = data,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopEnd = count
        };
    }

    /// <summary>Noise with the high notes taken off: 1 leaves everything, and the
    /// smaller the share, the deeper it rumbles.</summary>
    private sealed class Noise(int seed)
    {
        private readonly Random random = new(seed);
        private float one, two;

        public float Raw() => random.NextSingle() * 2 - 1;

        public float Low(float share)
        {
            one += (random.NextSingle() * 2 - 1 - one) * share;
            two += (one - two) * Mathf.Min(1, share * 2);
            return two;
        }
    }
}
