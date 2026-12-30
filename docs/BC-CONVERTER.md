# Converting Bridge Commander ships

`tools/bc-convert` turns ships made for Bridge Commander into ship packages. It is
a separate tool, not part of the game. It only ever reads the mod's folder.

**Only for your own use.** Mod ships belong to the people who made them, and often
show designs that belong to others. Keep converted ships on your own computer. The
folder `local-test-models/` is ignored by git for this reason; never commit
anything from it.

## Using it

```
dotnet run --project tools/bc-convert -- list    <mod folder>
dotnet run --project tools/bc-convert -- check   <mod folder>
dotnet run --project tools/bc-convert -- convert <mod folder> local-test-models <ship> <ship>...
```

Three more commands are about ships as the engine reads them, with their true numbers:

```
dotnet run --project tools/bc-convert -- true    <mod folder>
dotnet run --project tools/bc-convert -- report  <mod folder> <ship>
dotnet run --project tools/bc-convert -- duel    <mod folder> <ship> <ship>...
```

`true` reads them all and says which fail, `report` lists every setting of a ship and
whether it is used, and `duel` lets pairs of ships fight and says how it went. The
engine no longer needs converted ships: it reads the originals itself. Converted ships
follow our own rules, with their numbers scaled to match.

`list` shows the ships in a mod, `check` tries to read them all without writing
anything, and `convert` writes a package for each ship you name. Each package comes
with a `REPORT.md` that says what converted, what to check and what was left out.

The game finds ships in `local-test-models/` by itself. Choose one in the PRACTICE
drawer, or start the game with `-- --player=<id>` or `-- --other=<id>`.

## Feasibility report

Tried on a large mod with 182 ships, and in full on nineteen of them. Each of those
was fought against its twin to see that it can win and lose.

**Converts cleanly**

- **Models.** 181 of the 182 can be read. All use NIF version 3.1.
- **Textures,** including the glow of windows and engines, and shine maps. Plain
  and compressed TGA files of 8, 16, 24 and 32 bits are handled.
- **Positions** of weapons, engines and systems. The scripts use units a hundred
  times larger than the models do; this was measured and holds for nearly all.
- **Weapons,** tractor beams included, with their directions and firing arcs, **six shields**, power, hull,
  engines, turning, sensors and repair crews. Also how far each hit spreads, how far
  a beam keeps its strength, and how long a torpedo steers.

**Is worked out, not read**

- **Crew.** The mods do not say how many are aboard, so the size of the hull decides.
- **Weak ships.** Some hit so softly for their size that a fight between two of them
  never ended. Their beams are raised to a minimum, and the report says by how much.

**Needs a person**

- **Balance.** Numbers are scaled by fixed factors, so ships keep their strength
  compared to each other: a ship that was strong in the mod is strong here. The
  three test ships fight sensibly, but an even match needs tuning.
- **Beam banks** become strips along the hull, and beams and shots keep their
  colors. A strip's arc is only opened by 5 degrees up and down, so that beams do
  not pass through the hull.
- **Firing arcs** are otherwise opened by 20 degrees on each side. The originals are narrow
  and leave ships here with too many blind spots. Beams see at least 60 degrees to
  each side.
- **Sections that break off.** The originals do not name them. Models made of
  several parts can have sections added to `ship.json` by hand. Models made of one
  part, like the simple test ship, cannot until someone splits them.
- **Shots from the original game** that a mod uses but does not include get usual
  values.

**Does not convert**

- Cloaks, shuttle bays and faster-than-light engines: this game has
  nothing like them yet.
- Animated textures (one ship in the mod), and second textures laid over the first.
- One ship, whose model has a variation the reader does not know.
- Damage volumes (`_vox` files). They are not needed: this game works out damage
  on the model itself.
