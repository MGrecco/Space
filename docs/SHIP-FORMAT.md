# The ship format

A ship is a folder with three files. The two ships in `content/packages/` are
working examples.

| File | What it is |
| --- | --- |
| `package.json` | `id` (the same as the folder's name), `version`, `type` (always `ship` for now), and `dependencies` on other packages |
| `ship.json` | The ship itself, explained below |
| a `.glb` file | Its 3D model (the single-file form of glTF), named by `model` in `ship.json` |

The game looks for ships in these places, and the first that has an id wins:

1. a folder given with `--content=` when starting the game
2. `packages` in the game's own data folder. On a Mac that is
   `~/Library/Application Support/Godot/app_userdata/First Light/packages`
3. `content/packages`, and while developing, `local-test-models`

To change a ship, replace its files; no code changes. Every ship that is installed
can be flown or fought from the PRACTICE drawer. To convert ships from Bridge
Commander, see `docs/BC-CONVERTER.md`.

If a file has mistakes, the game lists all of them, each with the place to look,
and uses one of its own ships instead. A misspelled field name is a mistake; it is
never ignored. Comments (`//`) are allowed in `ship.json`.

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
| `size` | Optional: width, height and length, in model units, such as `[4.3, 3.8, 6.6]`. Used for collisions, with an egg shape of that size. Left out, the ship is as wide as `radius` all around. |
| `mass` | In tonnes. A tractor beam moves a heavy ship less than a light one. In a collision weight counts, and so does density: `mass` for the room that `size` takes up. |
| `hull` | Damage the hull takes before the ship is lost. The hull cannot be repaired in flight. |

### The model

Any size will do; `scale` sets its real size. The game gives every model its own
surface, so that burns and holes show on it. A model with textures keeps its color,
glow, roughness and metal. A material whose name begins with `plating` is painted by
its vertex colors instead and gets hull plates and windows, set by the optional
`look`: `plate` (the size of a plate, in model units), `windows` (how many have
lights, 0 to 1), `windowLight`, `plume` (the color of the engines,
for any model) and `plumeSize` (how wide the glow behind them is; 1 suits a large open
nozzle, and 0.3, the usual, a small one).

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

## Crew

Optional: `"crew": { "size": 180, "strikeTeam": 36, "experience": 55 }`.

| Field | Meaning |
| --- | --- |
| `size` | How many are aboard. Hits on the hull cost lives, and with fewer than two fifths left the ship is worked badly. |
| `strikeTeam` | How many of them are trained to board other ships. While they are at home they are its best defenders. |
| `experience` | 0 to 100. Below 25 a crew is green, then trained, from 50 seasoned and from 75 a veteran crew. It sets how fast they reload and repair and how well they fight aboard, and it grows with what they come through. From 30 they can do a hard turn, from 50 reinforce a shield, and from 75 overload the beams. |

Left out, a ship has 200 people, 36 of them for strike teams, with experience 50.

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
| `type` | all | `beam` hits at once; a ship with several fires them in turn. `pulse` fires fast, straight shots. `torpedo` is slower, guided and limited in number. `tractor` does no damage: it holds a ship and draws it in, where that ship's shield is down. |
| `forward`, `up` | all | The middle of the firing arc, and which way is up for it |
| `arc` | all | How far the arc opens from `forward`: `left` and `right` up to 180, `down` and `up` up to 90 |
| `strip` | beam | Optional. Points along a line on the hull, such as `[[-1, 0, -2], [0, 0, -2.4], [1, 0, -2]]`. The beam leaves from the point nearest the target. Without it, it leaves from `position`. |
| `color` | all | Optional, such as `#ff5a1f`. Left out, the weapon has the color of the people who built the ship. |
| `range` | all | How far it reaches |
| `damage` | all | Each second for a beam, each hit for the others. |
| `blast` | all | Optional. Other parts this close to the one that is hit are hurt too, less the further they are. In model units. |
| `fullRange` | beam | Optional. The beam is at full strength up to this distance, then fades to about a third at the end of its range. Left out, it is half the range. |
| `guidance` | torpedo | Optional. Seconds it can steer; after that it flies straight on and can be dodged. Left out, it steers all the way. |
| `recharge` | all | Seconds to recharge a beam, between pulse shots, or to load a torpedo |
| `pull` | tractor | How hard it pulls. Divided by the other ship's `mass`, it is how much that ship's speed changes in a second. The pull works on both ships. |
| `duration` | beam | Seconds a full charge lasts |
| `speed` | pulse, torpedo | How fast the shot flies |
| `turnRate` | torpedo | How sharply it can turn to follow its target |
| `ready`, `ammunition` | torpedo | How many are loaded at once, and how many are aboard in all, for each tube |

## For ships of the original game

These fields let the engine describe ships it reads from Bridge Commander. Our own
ships leave them out.

| Field | Meaning |
| --- | --- |
| `complexity` on a subsystem or weapon | Repairs take this many times as long. Normally 1. |
| `firesAt`, `shotCost` on a weapon | The share of a full charge a beam or pulse gun needs to fire, and what one pulse shot uses. Normally 1. |
| `cooldown` on a weapon | Seconds between two shots, however much is loaded |
| `faintest` on a beam | What is left of it at the end of its range. Normally 0.35. |
| `original` on the ship | The ship follows the original's rules; see `docs/BC-FIDELITY.md`. It holds `reserve`, `mainConduit`, `reserveConduit`, `tractorDraw`, `oneAtATime`, `torpedoes` and `hullComplexity`. |

## Numbers that make a good fight

These proportions come from studying Bridge Commander ships, and both of our ships
follow them. They are shares of the ship's `hull`.

| | Share of the hull |
| --- | --- |
| Bow shield | 85 to 95% |
| Top and bottom shields | 60 to 70% |
| Side and stern shields | 35 to 55% |
| What a shield regains a second | 0.2% of its strength |
| Power plant | 70% |
| Engines, sensors, shield emitter, workshop | 30 to 50% |
| Beam and pulse weapons | 20 to 30% |
| Torpedo tubes | 40% |

A ship like this is safest with its bow to the enemy, and is beaten by getting at a
side or the stern. Captains that fly themselves know this: they meet the enemy with
the bow, show the stronger side, and break away when the bow shield is worn.
