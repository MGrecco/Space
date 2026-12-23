# The ship format

A ship is a folder in `content/packages/` with a `package.json`, a `ship.json` and
a 3D model in GLB form (the single-file form of glTF). This page explains
`ship.json`. The two ships in `content/packages/` are working examples.

If a file has mistakes, the loader lists all of them, each with the place to look.
A misspelled field name is a mistake; it is never ignored. Comments (`//`) are
allowed.

## Units and directions

- **Positions** and `radius` are in the model's own units. `scale` says how many
  meters one unit is.
- Everything else is in **meters, seconds and degrees**.
- A position or direction is `[x, y, z]`: x to **starboard** (right), y **up**, and
  z **astern**, so the bow points toward -z. This is how GLB models are laid out.

## The ship

| Field | Meaning |
| --- | --- |
| `name`, `class` | What it is called, and what kind of ship it is |
| `model` | The GLB file, in the same folder |
| `scale` | Meters in one unit of the model |
| `radius` | How far the ship reaches from its middle, in model units. Shots that come this close hit. |
| `mass` | In tonnes. For information; the rules do not use it yet. |
| `hull` | Damage the hull takes before the ship is lost. The hull cannot be repaired in flight. |

## Systems

| Field | Meaning |
| --- | --- |
| `power.output` | Power made each second |
| `power.battery` | Power stored. It covers a shortfall and refills from any surplus. |
| `power.needs` | What `engines`, `shields`, `sensors` and `weapons` each use a second at normal power. The player can set each from 0 to 125%. Shields use power only while raised. |
| `engines` | `maxSpeed`, `acceleration`, `turnRate` and `turnAcceleration`. Leave the whole section out for a station that cannot move. |
| `shields.strength`, `shields.recharge` | For each side (`front`, `rear`, `top`, `bottom`, `left`, `right`): the damage it stops, and what it regains a second |
| `shields.color` | Such as `#5fd0c4` |
| `sensors` | `range` to detect (ships also see 25 km by eye, whatever their sensors), `scanRange` to scan, and `scanTime` for one scan |
| `repair` | How many `teams`, and the `rate` each repairs a second. A team works on one part at a time. |

## Subsystems

Parts that can be targeted, damaged and repaired. A ship needs at least one of
kind `power`, `shields` and `sensors`, and of `engines` if it can move.

| Field | Meaning |
| --- | --- |
| `id` | Its own short name, used in orders and missions |
| `name` | What the crew calls it |
| `kind` | `power`, `engines`, `shields`, `sensors`, `weaponControl`, `repair` or `bridge`. With several of one kind, the system weakens as each is lost. Losing a `bridge` has no effect yet. |
| `position` | Where it is; also where an engine glow belongs |
| `strength` | Damage it takes before it is destroyed. A destroyed part can be patched up in flight, at about a third of the usual rate, to just above `disabledAt`. |
| `disabledAt` | It stops working at or below this share of its strength. Normally 0.5. |
| `critical` | `true` if losing it destroys the ship. Normally `false`. |

## Sections

Optional. Pieces of the hull that break off when they have taken enough damage and
drift away. A section takes the damage meant for its parts, and any other damage
that lands nearest to it.

| Field | Meaning |
| --- | --- |
| `id` | Its own name. The model needs a node with the same name, which is what breaks off; everything else belongs in a node called `hull`. |
| `name` | What the crew calls it |
| `position` | Its middle |
| `strength` | Damage it takes before it breaks off |
| `parts` | The ids of subsystems and weapons that go with it, for good. A critical part cannot be in a section. |

## Weapons

| Field | Used by | Meaning |
| --- | --- | --- |
| `id`, `name`, `position`, `strength`, `disabledAt` | all | As for subsystems |
| `type` | all | `beam` hits at once; a ship with several fires them in turn. `pulse` fires fast, straight shots. `torpedo` is slower, guided and limited in number. |
| `forward`, `up` | all | The middle of the firing arc, and which way is up for it |
| `arc` | all | How far the arc opens from `forward`: `left` and `right` up to 180, `down` and `up` up to 90 |
| `range` | all | How far it reaches |
| `damage` | all | Each second for a beam, each hit for the others. A beam fades to half at the end of its range. |
| `recharge` | all | Seconds to recharge a beam, between pulse shots, or to load a torpedo |
| `duration` | beam | Seconds a full charge lasts |
| `speed` | pulse, torpedo | How fast the shot flies |
| `turnRate` | torpedo | How sharply it can turn to follow its target |
| `ready`, `ammunition` | torpedo | How many are loaded at once, and how many are aboard in all, for each tube |

## Coming from Bridge Commander

The format covers what Bridge Commander's hardpoint scripts describe: subsystem
positions and strengths, six shields, power, engines, and weapons with positions
and arcs. Differences a converter has to handle:

- Bridge Commander points the bow toward +y with +z up. Its (x, y, z) becomes
  (x, z, -y) here.
- Its arcs are in radians, measured from a direction the script gives.
- Its distances and speeds are in its own units, not meters.
- A torpedo's speed, damage and guidance are in a separate projectile script.
- Its warp engines, tractor beams, cloaks, blinking lights and shuttle bays have
  no counterpart in version 0.1.
