// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

/// <summary>What a weapon is doing, or what stops it from firing.</summary>
public enum WeaponState
{
    Ready, Firing, Charging, OutOfRange, OutOfArc, Blocked, Shielded, NoTarget, NoFireControl, NoPower, Empty, Disabled, Destroyed, Gone
}

/// <summary>Weapons, shots in flight, and damage.</summary>
public static class Combat
{
    internal static void FireWeapons(World w, Ship ship)
    {
        var effect = ship.Effect(PowerSystem.Weapons);
        var pace = effect * Crews.Skill(ship); // a good crew reloads faster
        var original = ship.Spec.Original;
        var target = ship.Sees(ship.Target) ? Victim(w, ship.Target) : null;
        if (target is null) (target, ship.Target, ship.TargetPart) = (null, KeepBody(w, ship), null);
        foreach (var weapon in ship.weapons)
        {
            var wasFiring = weapon.FiringAt is not null;
            weapon.FiringAt = null;
            if (!weapon.Works) continue;
            var fire = target is not null && ship.firing.Contains(weapon.Spec.Type) && CanHit(w, ship, weapon, target);
            switch (weapon.Spec.Type)
            {
                case WeaponType.Beam: RunBeam(w, ship, weapon, fire ? target : null, wasFiring, effect, pace); break;
                case WeaponType.Tractor: if (fire && effect > 0) Hold(w, ship, weapon, target!, wasFiring); break;
                case WeaponType.Pulse:
                    weapon.Charge = Math.Min(1, weapon.Charge + World.Step * pace / weapon.Spec.Recharge);
                    if (!fire || weapon.Charge < weapon.Spec.FiresAt || !Turn(w, ship, weapon)) break;
                    weapon.Charge = Math.Max(0, weapon.Charge - weapon.Spec.ShotCost);
                    Shoot(w, ship, weapon, target!);
                    break;
                default:
                    if (original is null) Reload(weapon, pace); else Torpedoes.Reload(ship, weapon, pace);
                    // While firing at will, a tube spaces its shots a second apart.
                    if (fire && weapon.Ready > 0 && (original is null ? w.Time % World.TicksPerSecond == 0 : Turn(w, ship, weapon))) LaunchFrom(w, ship, weapon, target!);
                    break;
            }
        }
    }

    /// <summary>True if a weapon may fire now: it has rested since its last shot, and
    /// if weapons of its type take turns, no other fired just before it.</summary>
    private static bool Turn(World w, Ship ship, Weapon weapon)
    {
        if (w.Time < weapon.NextShot) return false;
        var rest = (int)Math.Ceiling(weapon.Spec.Cooldown * World.TicksPerSecond);
        if (ship.Spec.Original?.OneAtATime.Contains(weapon.Spec.Type) != true) weapon.NextShot = w.Time + rest;
        else foreach (var other in ship.weapons) if (other.Spec.Type == weapon.Spec.Type) other.NextShot = Math.Max(other.NextShot, w.Time + rest);
        return true;
    }

    // A target can also be a moon or wreck, which weapons ignore.
    private static string? KeepBody(World w, Ship ship) => w.bodies.Exists(b => b.Id == ship.Target) ? ship.Target : null;

    /// <summary>What weapons can be used on: a whole ship, or a rock.</summary>
    private static ISpaceObject? Victim(World w, string? id) => w.Find(id) is var found and not Body ? found : null;

    /// <summary>Emitters take turns, this many steps apart, so that a ship with
    /// several keeps up a steady fire.</summary>
    private const int BetweenBeams = 7;

    /// <summary>A beam waits for a full charge, then fires until it is spent or
    /// the target leaves its arc.</summary>
    private static void RunBeam(World w, Ship ship, Weapon weapon, ISpaceObject? target, bool wasFiring, double effect, double pace)
    {
        var spec = weapon.Spec;
        var original = ship.Spec.Original;
        // In the original, beams all fire at once, or strictly one after the other.
        bool OurTurn() => original is null ? w.Time - ship.LastBeam >= BetweenBeams
            : !original.OneAtATime.Contains(WeaponType.Beam) || !ship.weapons.Exists(g => g != weapon && g.Spec.Type == WeaponType.Beam && g.FiringAt is not null);
        if (target is null || !(wasFiring ? weapon.Charge > 0 : weapon.Charge >= spec.FiresAt && OurTurn()))
        {
            weapon.Charge = Math.Min(1, weapon.Charge + World.Step * pace / spec.Recharge);
            return;
        }
        if (!wasFiring)
        {
            ship.LastBeam = w.Time;
            Fired(w, ship, weapon, target);
        }
        weapon.FiringAt = target.Id;
        weapon.Charge = Math.Max(0, weapon.Charge - World.Step / spec.Duration);
        var muzzle = Muzzle(ship, weapon, target);
        var force = Crews.Doing(w, ship, Drill.Overload) ? Overloaded : 1;
        Land(w, target, ship.Id, muzzle, force * spec.Damage * Fade(spec, muzzle.DistanceTo(target.Position) - Bulk(target)) * (original is null ? Math.Min(effect, 1) : 1) * World.Step, ship.TargetPart, spec.Blast, ship.Beams);
    }

    /// <summary>How close a tractor beam draws a ship, beyond the two hulls.</summary>
    private const double TowDistance = 900;

    /// <summary>Draws a ship or a rock in and carries it along. The pull works on both:
    /// a light ship that grips a heavy one is dragged after it, unless its engines
    /// hold it back. What the beam can move is then what the engines can.</summary>
    private static void Hold(World w, Ship ship, Weapon tractor, ISpaceObject target, bool wasHolding)
    {
        if (!wasHolding)
        {
            w.Report(EventKind.WeaponFired, ship.Id, target.Id, tractor.Id);
            // Seizing a ship is an attack. Towing a friend, a ship that has given
            // up, or one that a mission says will take a tow is not.
            if (target is Ship seized && seized.Faction != ship.Faction && !seized.Surrendered && seized.TowedBy != ship.Id)
            {
                Comms.React(w, seized, ship, Gesture.Attack);
                Pilot.Provoke(seized, ship);
            }
        }
        tractor.FiringAt = target.Id;
        var line = ship.Position - target.Position;
        var gap = line.Length - (ship.Radius + target.Radius + TowDistance);
        // A few of the original's beams have a strength below zero: they push.
        var wanted = tractor.Spec.Pull < 0 ? line.Direction() * -220 : line.Direction() * Math.Clamp(gap * 0.12, -80, 220);
        var strength = Math.Abs(tractor.Spec.Pull);
        var change = wanted - (target.Velocity - ship.Velocity);
        if (target is Rock rock)
        {
            // Each gives way by its weight.
            var push = (change * (ship.Spec.Mass / (ship.Spec.Mass + rock.Mass))).AtMost(strength / rock.Mass * World.Step);
            rock.Held = true;
            rock.Velocity += push;
            ship.Velocity -= push * (rock.Mass / ship.Spec.Mass);
        }
        else if (target is Ship other)
        {
            var push = change.AtMost(strength / other.Spec.Mass * World.Step);
            other.Held = true;
            other.Velocity += push;
            ship.Velocity -= push * (other.Spec.Mass / ship.Spec.Mass);
        }
    }

    internal static bool ShieldBetween(Ship ship, Vec3 from)
    {
        var side = (int)FacingOf(ship.Attitude.ToLocal(from - ship.Position).Direction(Vec3.Ahead));
        return ship.ShieldsRaised && ship.Effect(PowerSystem.Shields) > 0 && !ship.shieldsDown[side] && ship.shields[side] > 0;
    }

    /// <summary>What an overload adds to beams.</summary>
    private const double Overloaded = 1.4;

    /// <summary>A beam keeps its full strength up to a distance, then fades.</summary>
    internal static double Fade(WeaponSpec spec, double distance)
    {
        var full = spec.FullRange > 0 ? spec.FullRange : spec.Range / 2;
        return distance <= full ? 1 : 1 - (1 - spec.Faintest) * Math.Min(1, (distance - full) / Math.Max(spec.Range - full, 1));
    }

    private static void Reload(Weapon weapon, double pace)
    {
        if (weapon.Ready >= weapon.Spec.Ready || weapon.Aboard == 0) return;
        if (weapon.Charge >= 1) weapon.Charge = 0; // a new reload begins
        weapon.Charge += World.Step * pace / weapon.Spec.Recharge;
        if (weapon.Charge < 1) return;
        weapon.Ready++;
        weapon.Aboard--;
    }

    internal static bool LaunchSalvo(World w, Ship ship)
    {
        if (Victim(w, ship.Target) is not { } target || !ship.Sees(target.Id)) return false;
        var any = false;
        foreach (var weapon in ship.weapons)
        {
            if (weapon.Spec.Type != WeaponType.Torpedo || !weapon.Works || weapon.Ready == 0 || w.Time < weapon.NextShot || !CanHit(w, ship, weapon, target)) continue;
            LaunchFrom(w, ship, weapon, target);
            any = true;
        }
        return any;
    }

    private static void LaunchFrom(World w, Ship ship, Weapon tube, ISpaceObject target)
    {
        tube.Ready--;
        tube.NextShot = Math.Max(tube.NextShot, w.Time + (int)Math.Ceiling(tube.Spec.Cooldown * World.TicksPerSecond));
        Shoot(w, ship, tube, target);
    }

    private static void Shoot(World w, Ship ship, Weapon weapon, ISpaceObject target)
    {
        var spec = weapon.Spec;
        if (spec.Type == WeaponType.Torpedo && ship.Torpedo is { } kind)
            spec = spec with { Damage = kind.Damage, Speed = kind.Speed, TurnRate = kind.TurnRate, Guidance = kind.Guidance };
        var muzzle = Muzzle(ship, weapon, target);
        // Aim where the target will be when the shot arrives.
        var time = muzzle.DistanceTo(target.Position) / spec.Speed;
        time = muzzle.DistanceTo(target.Position + target.Velocity * time) / spec.Speed;
        var aim = (target.Position + target.Velocity * time - muzzle).Direction(ship.Bow);
        w.projectiles.Add(new Projectile
        {
            Number = ++w.ProjectilesFired, From = ship.Id, Type = spec.Type, Weapon = weapon.Id, Damage = spec.Damage, Speed = spec.Speed,
            TurnRate = Exact.Radians(spec.TurnRate), Target = target.Id, TargetPart = ship.TargetPart,
            Position = muzzle, Velocity = aim * spec.Speed, RangeLeft = spec.Range,
            Blast = spec.Blast, SteersFor = spec.Guidance > 0 ? spec.Guidance : spec.Range / spec.Speed
        });
        Fired(w, ship, weapon, target);
    }

    private static void Fired(World w, Ship ship, Weapon weapon, ISpaceObject target)
    {
        w.Report(EventKind.WeaponFired, ship.Id, target.Id, weapon.Id);
        // Only the first shot is news to the other captain.
        if (target is Ship them && !(them.stances.TryGetValue(ship.Id, out var stance) && stance.seen.ContainsKey(Gesture.Attack)))
        {
            Comms.React(w, them, ship, Gesture.Attack);
            Pilot.Provoke(them, ship);
        }
    }

    /// <summary>In range, inside the firing arc, and with no moon in the way.</summary>
    internal static bool CanHit(World w, Ship ship, Weapon weapon, ISpaceObject target) => Aim(w, ship, weapon, target) == WeaponState.Ready;

    /// <summary>Why a weapon can or cannot reach a target from here.</summary>
    private static WeaponState Aim(World w, Ship ship, Weapon weapon, ISpaceObject target)
    {
        var spec = weapon.Spec;
        var muzzle = Muzzle(ship, weapon, target);
        var line = target.Position - muzzle;
        if (line.Length - Bulk(target) > spec.Range) return WeaponState.OutOfRange;

        var d = ship.Attitude.ToLocal(line);
        var forward = spec.Forward.Direction();
        var right = forward.Cross(spec.Up).Direction();
        var up = right.Cross(forward);
        double ahead = d.Dot(forward), across = d.Dot(right), above = d.Dot(up);
        var sideways = Exact.Degrees(Exact.Atan2(across, ahead));
        var upward = Exact.Degrees(Exact.Atan2(above, Math.Sqrt(ahead * ahead + across * across)));
        if (sideways < -spec.Arc.Left || sideways > spec.Arc.Right || upward < -spec.Arc.Down || upward > spec.Arc.Up) return WeaponState.OutOfArc;

        if (spec.Type == WeaponType.Tractor && target is Ship held && held.TowedBy != ship.Id && ShieldBetween(held, ship.Position)) return WeaponState.Shielded;
        foreach (var body in w.bodies) if (Passes(muzzle, target.Position, body.Position, body.Radius)) return WeaponState.Blocked;
        foreach (var rock in w.rocks) if (rock != target && Passes(muzzle, target.Position, rock.Position, rock.Radius)) return WeaponState.Blocked;
        return WeaponState.Ready;
    }

    /// <summary>Weapons reach the surface of a rock, which can be far from its middle.</summary>
    private static double Bulk(ISpaceObject target) => target is Rock ? target.Radius : 0;

    /// <summary>What a weapon is doing now, or what is stopping it.</summary>
    internal static WeaponState StateOf(World w, Ship ship, Weapon weapon)
    {
        if (weapon.Gone) return WeaponState.Gone;
        if (weapon.Destroyed) return WeaponState.Destroyed;
        if (!weapon.Works) return WeaponState.Disabled;
        if (weapon.FiringAt is not null) return WeaponState.Firing;
        if (ship.Working(SubsystemKind.WeaponControl) <= 0) return WeaponState.NoFireControl;
        if (ship.power[PowerSystem.Weapons] * ship.Supply <= 0) return WeaponState.NoPower;
        var torpedo = weapon.Spec.Type == WeaponType.Torpedo;
        if (torpedo && weapon.Ready + weapon.Aboard == 0) return WeaponState.Empty;
        if (Victim(w, ship.Target) is not { } target || !ship.Sees(target.Id)) return WeaponState.NoTarget;
        var aim = Aim(w, ship, weapon, target);
        if (aim != WeaponState.Ready) return aim;
        if (weapon.Spec.Type == WeaponType.Tractor) return WeaponState.Ready;
        return (torpedo ? weapon.Ready > 0 : weapon.Charge >= weapon.Spec.FiresAt) ? WeaponState.Ready : WeaponState.Charging;
    }

    /// <summary>The point a weapon fires from: its place on the hull, or the point
    /// of its strip that is nearest the target.</summary>
    private static Vec3 Muzzle(Ship ship, Weapon weapon, ISpaceObject target)
    {
        weapon.FiresFrom = weapon.Place;
        if (weapon.Strip.Count > 1)
        {
            var local = ship.Attitude.ToLocal(target.Position - ship.Position);
            var best = double.MaxValue;
            for (var i = 1; i < weapon.Strip.Count; i++)
            {
                var (from, along) = (weapon.Strip[i - 1], weapon.Strip[i] - weapon.Strip[i - 1]);
                var part = along.Dot(along) is > 0 and var square ? Math.Clamp((local - from).Dot(along) / square, 0, 1) : 0;
                var point = from + along * part;
                if (point.DistanceTo(local) is var away && away < best) (best, weapon.FiresFrom) = (away, point);
            }
        }
        return ship.Position + ship.Attitude.ToWorld(weapon.FiresFrom);
    }

    /// <summary>True if the line from one point to another touches a sphere.</summary>
    private static bool Passes(Vec3 from, Vec3 to, Vec3 middle, double radius)
    {
        var path = to - from;
        var along = path.Dot(path) is > 0 and var square ? Math.Clamp((middle - from).Dot(path) / square, 0, 1) : 0;
        return (from + path * along).DistanceTo(middle) < radius;
    }

    internal static void MoveProjectiles(World w)
    {
        for (var i = 0; i < w.projectiles.Count; i++)
        {
            var p = w.projectiles[i];
            p.SteersFor -= World.Step;
            if (p.TurnRate > 0 && p.SteersFor > 0 && Victim(w, p.Target) is { } target && target is not Ship { Here: false })
            {
                var course = p.Velocity.Direction();
                var wanted = (target.Position - p.Position).Direction(course);
                p.Velocity = Toward(course, wanted, p.TurnRate * World.Step) * p.Speed;
            }
            var next = p.Position + p.Velocity * World.Step;
            p.RangeLeft -= p.Speed * World.Step;

            var stopped = p.RangeLeft <= 0 || w.bodies.Exists(b => Passes(p.Position, next, b.Position, b.Radius));
            foreach (var ship in w.ships)
            {
                if (stopped || !ship.Here || ship.Id == p.From || !Passes(p.Position, next, ship.Position, ship.Radius)) continue;
                Hit(w, ship, p.From, p.Position, p.Damage, ship.Id == p.Target ? p.TargetPart : null, p.Blast);
                stopped = true;
            }
            if (!stopped && w.rocks.Find(r => Passes(p.Position, next, r.Position, r.Radius)) is { } struck)
            {
                Rocks.Hit(w, struck, p.From, p.Position, p.Damage);
                stopped = true;
            }
            p.Position = next;
            if (stopped) w.projectiles.RemoveAt(i--);
        }
    }

    /// <summary>Turns one direction toward another by at most a small angle.</summary>
    private static Vec3 Toward(Vec3 from, Vec3 to, double most)
    {
        var across = (to - from * from.Dot(to)).Direction();
        var angle = Exact.Atan2(from.Cross(to).Length, from.Dot(to));
        if (angle <= most) return to;
        if (across == Vec3.Zero) across = from.Cross(Vec3.Up).Direction(Vec3.Starboard); // straight behind
        return (from * Exact.Cos(most) + across * Exact.Sin(most)).Direction(from);
    }

    // ---- Damage ----

    private static void Land(World w, ISpaceObject target, string by, Vec3 from, double damage, string? aimedAt, double blast, BeamSetting setting)
    {
        if (target is Ship ship) Hit(w, ship, by, from, damage, aimedAt, blast, setting);
        else if (target is Rock rock) Rocks.Hit(w, rock, by, from, setting == BeamSetting.Full ? damage : damage * DisablingOnHull);
    }

    /// <summary>The shield facing the shot takes the damage first. What gets
    /// through hurts the hull and one part: the one aimed at, or the nearest.
    /// Parts within the blast are hurt too, less the further they are. Critical
    /// parts are deep inside: stray hits reach them last and blasts never do.
    /// A disabling beam wears shields down more slowly, knocks parts out without
    /// destroying them, and hardly marks the hull.</summary>
    private static void Hit(World w, Ship ship, string by, Vec3 from, double damage, string? aimedAt, double blast, BeamSetting setting = BeamSetting.Full)
    {
        var disabling = setting != BeamSetting.Full; // both of the others spare the ship
        if (ship.Destroyed || damage <= 0) return;
        var direction = ship.Attitude.ToLocal(from - ship.Position).Direction(Vec3.Ahead);
        var side = FacingOf(direction);
        if (ship.ShieldsRaised && ship.Effect(PowerSystem.Shields) > 0 && ship.shields[(int)side] > 0 && (ship.Spec.Original is not null || !ship.shieldsDown[(int)side]))
        {
            if (disabling) damage *= DisablingOnShields;
            var held = ship.Spec.Original is null ? damage : damage * OriginalSystems.Stops(ship, side);
            var taken = Math.Min(held, ship.shields[(int)side]);
            ship.shields[(int)side] -= taken;
            damage -= taken;
            w.ReportHit(EventKind.ShieldHit, ship.Id, by, side.ToString(), taken);
            if (ship.shields[(int)side] <= 0 && !ship.shieldsDown[(int)side])
            {
                ship.shieldsDown[(int)side] = true;
                Crews.Learn(w.FindShip(by), 0.2);
                Morale.Lose(w, ship, by, Morale.ShieldLost);
                w.Report(EventKind.ShieldDown, ship.Id, by, side.ToString());
            }
            if (damage <= 0) return;
        }

        Strike(w, ship, by, direction, damage, aimedAt, blast, setting);
    }

    /// <summary>How far a collision reaches into a ship, as a share of its size.</summary>
    private const double CrashReach = 0.6;

    /// <summary>The damage of a collision. A shield between the hulls takes at most
    /// half of it, and collapses.</summary>
    internal static void Crash(World w, Ship ship, string by, Vec3 toward, double damage, bool throughShields = false)
    {
        var direction = ship.Attitude.ToLocal(toward).Direction(Vec3.Ahead);
        var side = (int)FacingOf(direction);
        if (!throughShields && ship.ShieldsRaised && ship.Effect(PowerSystem.Shields) > 0 && !ship.shieldsDown[side] && ship.shields[side] > 0)
        {
            damage -= Math.Min(damage / 2, ship.shields[side]);
            (ship.shields[side], ship.shieldsDown[side]) = (0, true);
            Morale.Lose(w, ship, by, Morale.ShieldLost);
            w.Report(EventKind.ShieldDown, ship.Id, by, ((Facing)side).ToString());
        }
        Strike(w, ship, by, direction, damage, null, ship.Spec.Radius * CrashReach, BeamSetting.Full);
    }

    /// <summary>Damage that has reached the hull, from a direction.</summary>
    private static void Strike(World w, Ship ship, string by, Vec3 direction, double damage, string? aimedAt, double blast, BeamSetting setting)
    {
        var disabling = setting != BeamSetting.Full;
        var toHull = !disabling ? damage : Math.Min(damage * DisablingOnHull, Math.Max(0, ship.Hull - ship.Spec.Hull * 0.05));
        ship.Hull = Math.Max(0, ship.Hull - toHull);
        if (ship.Spec.Original is null) Wound(w, ship, by, toHull, setting == BeamSetting.Crew ? damage * AtCrew : toHull * Casualties);
        if (setting == BeamSetting.Crew) damage *= AtCrewOnParts;
        var place = direction * ship.Radius;
        var part = ship.Parts.FirstOrDefault(p => p.Id == aimedAt && !p.Destroyed && (p.Works || !disabling))
            ?? ship.Parts.Where(p => !p.Destroyed).OrderBy(p => disabling && !p.Works).ThenBy(p => p is Subsystem { Spec.Critical: true }).ThenBy(p => p.Place.DistanceTo(place)).FirstOrDefault();
        w.ReportHit(EventKind.HullHit, ship.Id, by, part?.Id, toHull);
        var critical = false;
        if (part is not null)
        {
            Hurt(w, ship, by, part, damage, disabling);
            var reach = blast * ship.Spec.Scale;
            foreach (var near in ship.Parts)
            {
                if (near == part || near.Destroyed || near is Subsystem { Spec.Critical: true }) continue;
                var away = near.Place.DistanceTo(part.Place);
                if (away < reach) Hurt(w, ship, by, near, damage * (1 - away / reach), disabling);
            }
            critical = part is Subsystem { Destroyed: true, Spec.Critical: true };
        }
        Strain(w, ship, by, toHull, place, part);
        if (ship.Hull > 0 && !critical) return;
        ship.Destroyed = true;
        ship.boarders.Clear();
        Crews.Learn(w.FindShip(by), 5);
        ship.firing.Clear();
        foreach (var weapon in ship.weapons) weapon.FiringAt = null;
        w.Report(EventKind.ShipDestroyed, ship.Id, by);
    }

    /// <summary>Losing the whole hull would cost this share of the crew.</summary>
    private const double Casualties = 0.6;

    /// <summary>Hits on the hull cost lives, among strike teams as well.</summary>
    private static void Wound(World w, Ship ship, string by, double toHull, double toCrew)
    {
        var left = Math.Max(0, 1 - toCrew / ship.Spec.Hull);
        Morale.Hurt(w, ship, by, toHull / ship.Spec.Hull, 1 - left);
        ship.Crew *= left;
        ship.StrikeTeam = Math.Min(ship.StrikeTeam * left, ship.Crew);
    }

    /// <summary>Beams set against the crew cost twice the lives that full power
    /// does, and do little to the parts they pass through.</summary>
    private const double AtCrew = 1.2, AtCrewOnParts = 0.2;

    private const double DisablingOnShields = 0.7, DisablingOnHull = 0.08;

    /// <summary>A disabling beam leaves a part this much below where it works.</summary>
    private const double KnockedOut = 0.6;

    /// <summary>Damages one part, and reports if it stops working.</summary>
    internal static void Hurt(World w, Ship ship, string by, Part part, double damage, bool disabling)
    {
        var worked = part.Works;
        var least = disabling ? Math.Min(part.Condition, part.Strength * part.DisabledAt * KnockedOut) : 0;
        part.Condition = Math.Max(least, part.Condition - damage);
        if (part.Destroyed)
        {
            // Patched up under fire and wrecked again: that is not news.
            if (part.Wrecked && !worked) return;
            part.Wrecked = true;
            Crews.Learn(w.FindShip(by), 0.2);
            Morale.Lose(w, ship, by, Morale.PartLost);
            w.Report(EventKind.PartDestroyed, ship.Id, by, part.Id);
        }
        else if (worked && !part.Works) w.Report(EventKind.PartDisabled, ship.Id, by, part.Id);
    }

    /// <summary>The section that holds the part that was hit, or else the nearest,
    /// takes the damage too. Past its strength it breaks off with all its parts.</summary>
    private static void Strain(World w, Ship ship, string by, double damage, Vec3 place, Part? part)
    {
        var section = ship.sections.Find(s => !s.Lost && part is not null && s.Spec.Parts.Contains(part.Id))
            ?? ship.sections.Where(s => !s.Lost).MinBy(s => s.Place.DistanceTo(place));
        if (section is null) return;
        section.Condition = Math.Max(0, section.Condition - damage);
        if (!section.Lost) return;
        foreach (var lost in ship.Parts.Where(p => section.Spec.Parts.Contains(p.Id)))
        {
            (lost.Condition, lost.Wrecked, lost.Gone) = (0, true, true);
            if (lost is Weapon weapon) (weapon.FiringAt, weapon.Ready, weapon.Aboard) = (null, 0, 0);
        }
        Morale.Lose(w, ship, by, Morale.SectionLost);
        w.Report(EventKind.SectionLost, ship.Id, by, section.Id);
    }

    public static Facing FacingOf(Vec3 local)
    {
        double x = Math.Abs(local.X), y = Math.Abs(local.Y), z = Math.Abs(local.Z);
        if (z >= x && z >= y) return local.Z <= 0 ? Facing.Front : Facing.Rear;
        if (x >= y) return local.X < 0 ? Facing.Left : Facing.Right;
        return local.Y > 0 ? Facing.Top : Facing.Bottom;
    }
}
