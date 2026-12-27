# Design

What the game wants to be, and why each rule is the way it is.

**You run a transport company, and your cargo is trash.** You press ships together from clay, clear the debris around the stations and deliver it. Places grow from what you bring them. The company grows with them, until it is a network of ships that you designed.

Two games stand behind it: Kerbal Space Program for building ships and flying real orbits, and [A-Train](https://en.wikipedia.org/wiki/A-Train) for a transport business that makes places grow.

## Tension and release

```mermaid
flowchart TB
    Setup["Tension<br/>set up a route"] --> Runs["Release<br/>it runs by itself"]
    Runs --> Grows["Places grow and<br/>make more trash"]
    Grows --> Sign["A sign: trash<br/>is piling up"]
    Sign --> Setup
```

Growth itself ends the calm. You see it coming, make a small change and lean back again. No timer and no bad luck breaks it. This is the goal; [Economy](Economy.md) tells how far a first model gets there.

## What the rules have in common

| Rule | Reason |
|---|---|
| A ship moves only when you order it | Your ship, your decision. Automation comes later, as something you earn |
| The game shows the price before you order | A mistake should be yours, not a surprise |
| You can fail, and it is your own doing | A burn that cannot go wrong is not worth flying |
| Trouble can be seen coming | You react to a sign, not to a loss |
| Looking away should cost nothing | Phone players put the game down. What is still open about it is on each page |

## Pages

| Page | About | Decided | Built |
|---|---|---|---|
| [Economy](Economy.md) | How places grow and shrink, and what costs money | The direction, not the numbers | No |
| [Places and fuel](Places.md) | Choosing where a ship goes, paid fuel, station heights | Yes | No |
| [Burns](Burns.md) | Flying a burn by hand | Yes | No |
| [Rescue](Rescue.md) | A ship without fuel, and how it is fetched | Yes | No |
| [What other games teach](Games.md) | Management games, the real trash trade, eight ideas | No, ideas only | No |

**How to read them.** *Built* means in the game on `main`. *Decided* means it will be built this way. *Open* means nobody should rely on it yet. Numbers say where they come from: **model** is a calculation outside the game, **measured** was timed or counted, **guess** is a first value to be tuned. None of the numbers here has been tested with players.

What the game does today is described in [Orbital salvage](../Salvage/) and [Clay workshop](../Clay/).

[Showcase](../../README.md)
