# Design

What the game is going to be, why each rule is the way it is, and which code it meets. What exists today is described in [Orbital salvage](../Salvage/), [Shipyard](../Shipyard/) and [Clay workshop](../Clay/).

**The player runs a transport company whose cargo is trash.** Ships clear the debris around stations and deliver it. Places grow from what they receive, and the company grows with them into a network of ships the player designed.

Two games stand behind it: Kerbal Space Program for building ships and flying real orbits, and [A-Train](https://en.wikipedia.org/wiki/A-Train) for a transport business that makes places grow.

## Pages

**[Roadmap](Roadmap.md)** tells what is built in which order, and when each milestone is done. The other pages hold the rules:

| Page | State | Main code it changes |
|---|---|---|
| [Places and fuel](Places.md): choosing where a ship goes, paid fuel, station orbits | Decided | `CollectionSystem`, `CollectionRoute`, `SalvageHud` |
| [Burns](Burns.md): flying a burn by hand | Decided | `OrbitTransfer`, `ShipEnergy` |
| [Rescue](Rescue.md): a ship without fuel, and how it is fetched | Decided | `LedgerSystem`, `OrbitTransfer`, `ClayShipSystem` |
| [Economy](Economy.md): how places grow and shrink, and what costs money | Direction decided, numbers open | `GarbageSpawnSystem`, `CargoBuyer`, `Economy` |
| [What other games teach](Games.md): background on management games and the real trash trade | Ideas only | None |

None of it is built yet. They build on each other: paid fuel and chosen places come first, rescue needs both, and burns by hand make rescue common.

**How to read them.** *Built* means in the game on `main`. *Decided* means it will be built this way. *Open* means nothing may rely on it yet. Numbers say where they come from: **model** is a calculation outside the game, **measured** was timed or counted, **guess** is a first value to be tuned. None of the numbers has been tested with players. Code named under *Today* exists; what is only planned says so. Numbers such as sj-464 belong to the project's own task list, which is not public.

**When a rule gets built,** the same change moves its line from *Decided* to *Built*, names the types and tests that hold it, and corrects the guide that describes today's behaviour.

## What the rules have in common

| Rule | Reason | What it means for code |
|---|---|---|
| A ship moves only on an order | Decisions belong to the player. Automation comes later, as a part to buy | No system starts a trip by itself |
| The price is shown before the order | A mistake should be the player's own, not a surprise | The button and the simulation use the same calculation |
| Failure is possible, and only through play | A burn that cannot go wrong is not worth flying | No random breakdowns |
| Trouble can be seen coming | The player reacts to a sign, not to a loss | State needs a warning level before its limit |
| Looking away should cost nothing | Phone players put the game down | Nothing may be lost because real time passes. What is still open is on each page |

## Tension and release

```mermaid
flowchart TB
    Setup["Tension<br/>set up a route"] --> Runs["Release<br/>it runs by itself"]
    Runs --> Grows["Places grow and<br/>make more trash"]
    Grows --> Sign["A sign: trash<br/>is piling up"]
    Sign --> Setup
```

**Routes** that a ship flies by itself come later, and their rules are still open. Until then every trip [is to become an order](Places.md#orders).

Growth itself ends the calm, not a timer and not bad luck. A small correction should bring it back. This is the goal; [Economy](Economy.md) tells how far a first model gets there.

[Documentation](../)
