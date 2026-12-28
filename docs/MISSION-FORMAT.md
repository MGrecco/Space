# Mission format

A mission is one text file in JSON, the same notation the ship files use. The game
finds it, checks it, and lists it on the opening screen. No code is needed.

- The game's own missions are in `content/missions/`. `first-light.json` uses nearly
  everything described here.
- Your own go in the `missions` folder of the game's user folder. On a Mac that is
  `~/Library/Application Support/Godot/app_userdata/First Light/missions/`; on
  Windows, `%APPDATA%\Godot\app_userdata\First Light\missions\`.
- The file is named after the mission's `id`: `long-tow` is in `long-tow.json`.
- Lines starting with `//` are notes to yourself. The game skips them.

If something is wrong, the opening screen shows the file with every mistake and where
it is, for example `triggers[2] "arrival".do[0].spawn: there is no ship "oth" with
"later": true`. Counting starts at 0, so `triggers[2]` is the third.

## A complete small mission

Copy this, save it as `watch-the-wreck.json`, and it can be played.

```json
{
  "id": "watch-the-wreck",
  "title": "Watch the Wreck",
  "summary": "Scan the wreck before the Throne arrives.",
  "player": "us",
  "briefing": [
    { "who": "Vance", "text": "One wreck, one scan, two minutes." }
  ],
  "factions": [
    { "id": "concord", "name": "The Concord", "firstStance": { "trust": 40 }, "values": {} }
  ],
  "bodies": [
    { "id": "wreck", "name": "Wreck", "position": [0, 0, -30000], "radius": 350, "findings": "It has been stripped." }
  ],
  "ships": [
    { "id": "us", "package": "meridian", "faction": "concord", "position": [0, 0, 20000] }
  ],
  "objectives": [
    { "id": "scan", "text": "Scan the wreck" }
  ],
  "triggers": [
    { "id": "found", "when": { "scanned": "wreck" }, "do": [
      { "objectives": { "scan": "done" } },
      { "say": { "who": "Ilsk", "text": "Someone was here before us." } },
      { "after": 5, "end": "good" }
    ] },
    { "id": "late", "when": { "after": 120, "not": { "scanned": "wreck" } }, "do": [ { "end": "bad" } ] }
  ],
  "endings": [
    { "id": "good", "title": "First to Know", "lines": [ { "about": "The wreck", "text": "You know what it is. They do not." } ] },
    { "id": "bad", "title": "Too Late", "lines": [ { "about": "The wreck", "text": "The Throne has it now." } ] }
  ]
}
```

## The whole file

| Part | Needed | What it is |
| --- | --- | --- |
| `id`, `title`, `summary` | yes | The file's name, and what the opening screen shows |
| `author` | | Shown under the title |
| `player` | yes | The id of the ship the player commands at the start |
| `briefing` | | Lines spoken before the mission: `who` and `text` |
| `standingOrders` | | Decisions the captain makes beforehand |
| `factions` | yes | The peoples in the mission and what they value |
| `bodies` | | Moons, wrecks and other objects |
| `ships` | yes | Every ship, including those that arrive later |
| `variables` | | Numbers the mission keeps, with their first values |
| `objectives` | | What the player is trying to do |
| `topics` | | Things the player can say, or order their crew to do |
| `conversations` | | What captains and officers say to the player, and what the player can say back |
| `currents` | | `false` if ships cannot [ride currents](#currents) here |
| `counsel` | | What officers say when they are asked for advice |
| `holds` | | Officers who object to an attack |
| `triggers` | yes | When this is true, do that |
| `endings` | yes | How it can end |

Distances are in meters and times in seconds. A position is `[x, y, z]`: x is to
starboard, y is up, and z is astern, so `[0, 0, -10000]` is ten kilometers ahead of a
ship at the middle of space. With `near`, a position counts from that object instead.

### Factions

`firstStance` is how these captains see a stranger: `fear`, `trust` and `standing` (how
secure they feel before their own crew), each from 0 to 100. `values` says how each
thing another ship does changes that: `courtesy`, `question`, `request`, `offer`,
`warning`, `demand`, `shieldsRaised`, `weaponsLocked` and `attack`. Doing the same
thing again has half the effect each time.

| Setting | Usual | Meaning |
| --- | --- | --- |
| `trustToAccept` | 40 | The trust they need before they accept an offer or a request |
| `fearToYield` | 80 | The fear at which a ship without a captain gives in to a demand |
| `shame` | 50 | How disgraceful they find surrender, 0 to 100 |
| `discipline` | 70 | How firmly crews obey their captain, 0 to 100 |
| `weaponColor` | `#ff5a1f` | The color of their weapons |

### Bodies

`id`, `name`, `position`, `radius`, `near`, and `findings`: what a scan reveals. With
`"later": true` it is not there until a trigger has it `spawn`: use it for something the
player discovers. `scanWithin` is how close, in meters, a ship must be to scan it. A
radius over 2,000 m is drawn as a moon, a smaller one as a wreck. With `"charted": true`
it is on everyone's map from the start, however far away it is: use it for a place the
player should ride a current to.

A body stays where it is, unless it is given any of these. Then it is a rock adrift, which
ships can tow, shoulder aside with their shields, strike with another rock and break up:

| Setting | Usual value | Meaning |
| --- | --- | --- |
| `velocity` | at rest | Its speed in each direction, in meters a second, such as `[0, 0, -200]` |
| `mass` | that of solid rock | In tonnes. A rock of radius 400 m has 800 million; a *Meridian* 2.4 million |
| `strength` | from its size | The damage it takes to break it into three pieces. A rock of radius 400 m has 12,000 |
| `flaw` | none | The side on which it is cracked, as a direction, such as `[0, 1, 0]` for the top. Damage from there counts three times |

The pieces of `rock` are called `rock-1`, `rock-2` and `rock-3`, the largest first, and go
on much as it did. One smaller than 120 m turns to dust. Triggers can wait for what
happens to a rock with `event`: `struck` (it hit the body in `other`), `broken`, or
`deflected` (thrown off by the shield of the ship in `other`).

### Ships

| Setting | Meaning |
| --- | --- |
| `id`, `faction`, `position` | Needed. `heading` is a direction such as `[0, 0, -1]` |
| `package` | Needed. The ship package to use, such as `meridian` (see `SHIP-FORMAT.md`) |
| `name` | A name of its own, instead of the package's |
| `near` | The body or earlier ship its position counts from |
| `later` | `true` if it only arrives when a trigger has it `spawn` |
| `hull` | How whole it is at the start, up to 1 |
| `out` | Parts already destroyed, by id |
| `order` | What it does by itself: see [orders](#orders). Not for the player's ship |
| `captain` | `name`, and `resolve`, `pride` and `care` from 0 to 100; and a `second` in command, with a `loyalty` too. Without a captain a ship fights for as long as it can |

### Standing orders

Each has an `id`, a `question`, and `options` with an `id`, `words` and an optional
`note`. The first option is chosen unless the player picks another. They change
nothing by themselves; triggers look at them with `standingOrders`.

### Topics

Something particular to say or order. `id` and `words` are needed.

- `to`: the ship it is said to. It appears under HAIL while that ship is targeted.
  Without `to` it is an order to the crew and appears under MISSION.
- `tone`: how a hail is taken: `courtesy` (usual), `question`, `request`, `offer`,
  `warning` or `demand`.
- `when`: a [condition](#conditions). It is offered only while this is true.
- `again`: `true` if it can be said more than once.

While anyone is speaking, the player can neither hail nor give these orders.

A trigger with `said` makes something happen. The general hails (greet, ask, offer,
warn, demand) are always there and need no topics; use `hailed` and `answered` to
react to them.

### Conversations

A conversation is a set of `parts`. It starts with the first when an action does
`talk`. In each part the others speak their `lines`, one at a time, and then the
player chooses one of the `replies`. Space goes on meanwhile.

```json
{
  "id": "customs", "with": "oath",
  "parts": [
    { "id": "open", "patience": 30, "silence": "say-nothing",
      "lines": [ { "who": "Hask", "text": "What do you carry, Captain?" } ],
      "replies": [
        { "id": "medicine", "words": "Medicine.", "tone": "courtesy", "to": "thanks" },
        { "id": "ask-back", "words": "What do you carry?", "tone": "question", "to": "open" },
        { "id": "say-nothing", "words": "(Say nothing.)", "do": [ { "stance": { "of": "oath", "trust": -5 } } ] }
      ] },
    { "id": "thanks", "lines": [ { "who": "Hask", "text": "Then you will want to be quick." } ] }
  ]
}
```

- `with`: the ship whose captain it is. Leave it out for a talk on the player's own
  bridge. If that ship is lost, the conversation ends.
- A line can have a `when`, so that people react to what was done before.
- `to`, in a reply, is the part that follows; without it the conversation is over. A
  part without replies can have a `to` as well. To let the player ask several things,
  make a part with `"lines": []` and all the questions, and have the answers lead back
  to it.
- A reply is offered only while its `when` is true, and once, unless `again` is `true`.
  `tone` is how the other captain takes it, as in a hail. `do` is a list of
  [actions](#actions).
- `patience` is how many seconds they wait for an answer. `silence` is the id of the
  reply that saying nothing stands for.
- Reply ids must be different from each other and from topic ids in the whole mission.
  `said` tells whether one was given, so a trigger, a later line or an ending can
  remember it. A choice that nothing remembers is not much of a choice.

### Counsel

`who`, `text` and an optional `when`. The player can ask any officer who has something
to say, in a conversation or under MISSION. If several entries of one officer fit, the
first is said, so put the most particular first and a general one last.

### Holds

An officer who will not carry out an attack on a ship until the captain has decided.
The game goes on meanwhile. An attack is firing, boarding, ramming, or a tractor beam
that is not welcome.

`id`, `who`, `text` (what they say), `against` (the ship), `respect` and `override`
(the words of the two answers) are needed. `when` says when it applies, and
`onRespect` and `onOverride` are lists of [actions](#actions). Once overridden, it does
not come back. If the captain respects it, it does.

### Triggers

`id`, `when` (a condition) and `do` (a list of actions). A trigger fires once. With
`"every": 10` it fires again every 10 seconds for as long as its condition is true.

### Endings

`id`, `title` and `lines`: what became of whom, with `about`, `text` and an optional
`when`. A mission ends when a trigger does `end`, and nothing else in it happens after
that. Always write one for the player's ship being lost.

## Conditions

A condition is a set of things that must **all** be true. `{}` is always true. In all
of them, `"player"` means whichever ship the player commands now.

| Condition | True when |
| --- | --- |
| `"all": [ … ]`, `"any": [ … ]`, `"not": { … }` | All, at least one, or not |
| `"quiet": true` | No one is speaking, and no one is waiting to |
| `"after": 60` | The mission has run this long |
| `"fired": "arrival"` | That trigger has fired |
| `"since": { "trigger": "arrival", "seconds": 20 }` | It fired at least this long ago |
| `"distance": { "from": "player", "to": "wreck", "under": 5000 }` | They are closer than this, or farther with `over`. For bodies it is to the surface |
| `"scanned": "wreck"` | The player has scanned it |
| `"sees": "oath"` | It is on the player's sensors |
| `"said": "terms"` | The player has used that topic, or given that reply |
| `"talking": "customs"` | That conversation is open, or with `"customs.open"`, that part of it |
| `"hailed": { "to": "oath", "tone": "courtesy" }` | The player has hailed it, in that tone if one is given |
| `"answered": { "from": "oath", "reply": "accepted" }` | It has answered a hail: `accepted`, `refused` or `heard` |
| `"attacked": { "ship": "oath", "by": "player" }` | It has been hit or boarded. `by` is optional |
| `"ship": { "id": "oath", "destroyed": true }` | Also `surrendered`, `taken`, `canFight`, `shieldsRaised`, `enginesWork` (all true or false) and `hullAtMost` (0 to 1) |
| `"part": { "ship": "oath", "id": "bridge", "works": false }` | A part works, or does not |
| `"power": { "ship": "player", "system": "sensors", "atLeast": 1.2 }` | Power to `engines`, `shields`, `sensors` or `weapons`; 1 is normal. Also `atMost` |
| `"speed": { "ship": "player", "atMost": 400 }` | How fast it is moving, in meters a second. Also `atLeast` |
| `"stance": { "of": "oath", "trust": { "atLeast": 40 } }` | What a captain thinks of the player: `fear`, `trust`, `standing` |
| `"escalation": { "with": "oath", "atLeast": "threat" }` | How far the player has gone: `talk`, `shieldsUp`, `threat` or `force` |
| `"variables": { "anger": { "atLeast": 50 } }` | A number is `is`, `atLeast` or `atMost` something |
| `"standingOrders": { "vessel": "shields" }` | The option chosen beforehand |
| `"objectives": { "scan": "done" }` | An objective is `hidden`, `open`, `done` or `failed` |
| `"event": { "kind": "mutiny", "ship": "oath" }` | Anything else that happened, by its name in `EventKind` in `src/Core/World.cs`. `ship`, `other` and `detail` are optional |

Things that *happened* stay true. In a trigger with `every`, they count from the last
time it fired, so it can react each time.

## Actions

Each action does one thing, and `"after": 5` makes it wait. Actions that do not wait
happen in order.

| Action | What it does |
| --- | --- |
| `"say": { "who": "Vance", "text": "…" }` | Someone speaks. `"alarm": true` makes it urgent. Lines are shown one at a time, each for as long as it takes to read, so there is no need to time them |
| `"report": { "who": "Ilsk", "title": "…", "text": "…" }` | A longer finding, kept under MISSION |
| `"objectives": { "scan": "done" }` | Changes objectives |
| `"set": { "anger": 10 }`, `"add": { "anger": 5 }` | Changes variables. Add a negative number to subtract |
| `"spawn": "oath"` | A ship or body marked `later` appears |
| `"order": { "ship": "oath", "kind": "attack", "target": "player" }` | Gives another ship an order |
| `"stance": { "of": "oath", "trust": 10 }` | Changes what a captain thinks of the player |
| `"shields": { "ship": "oath", "raised": true }` | Raises or lowers shields |
| `"tow": { "ship": "oath", "by": "player" }` | Lets a ship be towed: a tractor beam is then no attack |
| `"talk": "customs"` | Starts a conversation, once any other is over |
| `"currents": false` | Stills the currents, or with `true` lets them run again |
| `"end": "good"` | Ends the mission, once whoever is speaking has finished |

### Currents

Ships cross 15 to 2,000 km in seconds by riding a current: they face the place, charge
for about ten seconds from the battery, and are carried there. Other captains do it
too: with `approach` or `attack` when the target is more than 60 km away, and with
`flee` or when they break off a fight. So a ship that arrives far away with an
`approach` order comes out of a current near its target. A mission in which distance
or being unable to leave matters should set `"currents": false`.

### Orders

| `kind` | The ship |
| --- | --- |
| `hold` | Stops and stays |
| `approach` | Goes to the target and stops `distance` meters from it |
| `orbit` | Circles the target |
| `leave` | Goes away from the target in peace |
| `flee` | Runs from the target, shields up |
| `attack` | Fights it, until one of them cannot |
| `hail` | Hails it in a `tone` |

Any ship with an order defends itself when attacked.
