# How close the engine is to the original

Every ship read from a Bridge Commander folder keeps its numbers as they are written.
What a number *does* is not always written anywhere, so this list says for each rule
how sure we are.

- **Read:** the game's manual says so, or the scripts leave no other meaning.
- **Measured:** timed or compared beside the original. Nothing is measured yet.
- **Guessed:** fits the numbers, but could be wrong. These are measured first.

The rules are in `src/Core/OriginalSystems.cs` and `src/Core/Combat.cs`; the numbers
are read in `src/Original/TrueShip.cs`. We watch the original from the outside: its
program is not copied or taken apart.

`bc-convert report <folder> <ship>` lists each setting of a ship, whether the engine
uses it, and if not, why.

## Power

| Rule | How sure |
| --- | --- |
| The plant gives first, then the main battery, then the reserve | Read |
| Each system can be set from 0 to 125% | Read |
| At normal power a ship uses just what its plant makes | Read, from the numbers |
| A damaged plant makes less; without one the ship is lost | Read |
| A tractor beam draws on the main battery | Read |
| What a plant makes falls evenly with its condition | Guessed |
| Plant and main battery share one conduit; the reserve has its own | Guessed |
| What is spare fills the main battery first, then the reserve | Guessed |
| When power is short, every system gets the same share of what it asks | Guessed |

## Weapons

| Rule | How sure |
| --- | --- |
| More power loads weapons faster; it does not make them stronger | Read |
| Beams weaken with distance | Read |
| They weaken evenly, to nothing at the end of their range | Guessed |
| A beam's damage is for each second, and a beam lasts at least one second | Guessed |
| A beam or pulse gun needs its minimum charge to fire | Read |
| A pulse shot costs as much charge as the discharge rate says | Guessed |
| Weapons marked for single fire take turns; others fire together | Guessed |
| All tubes load from one store | Read, from the numbers |
| Choosing another torpedo empties the tubes and loads them again | Guessed |
| Tubes can send a torpedo 45 degrees to any side, and it flies for 60 seconds | Guessed |
| How fast a torpedo turns, and for how long it steers | Read; that the number is a turning rate is guessed |
| A torpedo is a ball of light without a trail | Guessed |
| A tractor beam's strength is a force; below zero it pushes | Guessed |

A shot whose script is in none of the folders gets usual values, and the game's log
and the report say so. Many mods leave these scripts out because the game itself has
them, so **add the game's own folder** for true numbers.

## Shields, damage and repair

| Rule | How sure |
| --- | --- |
| A weakened shield lets part of a hit through | Read |
| That part grows with the square of the wear | Guessed |
| More power recharges shields faster | Read |
| Teams take parts in the order they were damaged; several work on one if it is the only one | Read |
| A destroyed part is beyond repair | Read |
| The repair points are for each second, shared among the teams | Guessed |
| The hull can be repaired | Guessed |
| A repair difficulty of 3 takes three times as long | Guessed |
| How far a hit spreads to other parts | Guessed |
| A ship without working sensors has no targets | Read |

## Sizes

| Rule | How sure |
| --- | --- |
| One unit is 175 meters | Guessed. It only changes what the screen says, and how ships compare with our own moon and rocks |
| One unit of mass is 10,000 tonnes | Guessed. It only matters beside our own rocks |

## Not there yet

Firing patterns, how beams and shields look, and sounds. Cloaks, warp and shuttles
come with milestone 3. Scripts that are only there in compiled form cannot be read.

## What we added, and is off

Boarding, morale, mutiny and riding currents are not in the original. The practice
range leaves them out; start with `--with-additions` to have them.
