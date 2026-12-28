# Economy

```mermaid
flowchart TB
    Bring["Ships bring trash"] --> Grow["The place grows"]
    Grow --> Better["It does its job better"]
    Grow --> More["It makes more trash"]
    More -->|"hauled away"| Bring
    More -->|"left lying"| Shrink["It shrinks"]
```

| | |
|---|---|
| **Built** | Every station throws out debris at its own fixed pace, up to 20 cells. A habitat pays $10 per cell. Nothing grows |
| **Decided** | A place grows only through deliveries. A grown place does its job better and makes more trash. Trash left lying makes it shrink. Fuel costs money, at first $600 per unit, and [may lead into debt](Rescue.md#debt). Ships need upkeep, done by hand until it is automated |
| **Open** | All other amounts, and the list at the end |

## The model: A-Train

The player runs the railway, and the town builds itself. Here trash plays both cargo and passengers: hauled away it keeps one place clean, delivered it builds the next.

| In A-Train | Here |
|---|---|
| Freight trains carry building material. It costs money, but towns grow from it [1] | Ships carry trash, and places are built from it |
| A town also needs people who use the station [1] | No passengers: a grown place makes more **trash** instead |
| Passengers bring the income [1] | A grown place pays more or sells cheaper |
| Taxes and loans fall due on a date [1] | Left out: a date punishes whoever looks away |

## How a place grows

The $10 per cell is built, and $600 per unit is decided as the starting price. Everything else here, the steps and their discounts too, is a **guess**:

| | Start | Step 1 | Step 2 | Step 3 |
|---|---|---|---|---|
| Cells to bring for this step | | 60 | 120 | 180 |
| Trash it makes per hour | 4 | 8 | 14 | 20 |
| A habitat pays per cell | $10 | $12 | $14 | $16 |
| A depot asks per unit of fuel | $600 | $300 | $150 | $50 |

**Only the pile counts.** At 60 cells the place stops growing and shows a sign. At 150 it loses a step, and another for every 90 more, but never falls below its start. A pile only rises when a place makes more than the ships carry, so nothing happens by chance.

**Trash has to become scarce.** Pockets refill within minutes today. For the pile to mean anything, trash has to come about 100 times slower.

## What the simulation showed

A **model** of standing routes, with a player who reacts to every sign. Hours are game time, minutes are real time at 120×.

| | 1 ship | 2 ships | 10 ships, all places grown |
|---|---|---|---|
| Runs without a touch | Until the player expands, then 1 to 8 min | 16 min, then mostly 5 to 13 | 6 min |
| From the sign to a lost step | 5 to 7 min | 2 to 17 min | 17 min |
| New routes alone were enough | 1 of 4 times | 3 of 11 | 0 of 2 |

- **The rhythm works.** Every break came from a grown place that made more trash than the ships carried.
- **A small correction is often too small,** because the fleet is. The honest answers are another ship or letting one step go. The sign should offer both.
- **Sold trash has to build too.** When it did not, one and two ships ran for 200 hours without a break.
- **Money is too loose.** A flight almost always earns more than it costs. Maintenance alone never led to debt. With a rent on top that rises with each further ship, 18 of 24 runs that grew in haste and ignored the sign ended in debt.
- **It is fragile.** The balance fails with half that rent, double pay or plentiful trash.

## In the code

| Today | Where |
|---|---|
| Production | [GarbageSpawnSystem](../../Assets/Source/World/Garbage/Spawning/Systems/GarbageSpawnSystem.cs), with a `GarbageSpawnControl` and its own random numbers for each station |
| Its pace and limit | `GarbageSpawnConfigurationAuthoring` on Earth in `WorldSubScene`: 1 or 2 cells at an interval that each station draws once, 2 to 20 seconds, up to 20 cells. One set for all stations |
| Delivery and pay | `CollectionSystem` offers the cargo, `LedgerSystem` pays cells × `CargoBuyer.Price` and knows the station |
| Prices and fleet size | [Economy](../../Assets/Settings/Economy.asset). Baking copies the price per cell into every `CargoBuyer`; the habitat prefab itself only sets the berth distance |
| What is saved for a place | `SavedPocket`: its cells, timers and random numbers |

**Where growth would attach.** Delivered cells can be counted where the ledger settles a sale. The step of a place needs a component of its own beside `StationId` and a place in the save. Pace, price and fuel price then have to come from the station and no longer from one shared value.

**What a change must respect:**

- **Every cell is an entity with a mesh.** Nine full pockets are 180 of them. Piles of 150 would be 1,350, so a large pile needs a number and only some visible cells.
- **A full pocket makes nothing**, and what it missed never comes later. A pile that counts has to grow past that limit.
- **Production is the same at every speed,** down to the random numbers. `CollectionTests.FastForward_PreservesTheSeededBatchesAcrossStepSizes` holds it.
- **No time passes while the game is closed.** Growth and piles follow `GameDynamics`, never the clock of the device.
- **Tuning stays in data.** `Economy` is meant to hold every number that decides how fast a player gets on.

## Open

- Does trash that is sold also build the place? The model needs it.
- What makes a growing fleet cost more: rent, or something else? Wages for stations only slowed the game down and gave the player nothing to decide.
- Upkeep: that ships need it is decided. What wear does to a ship, what a service costs and what form it takes are open.
- What a grown solar relay is good for. Charging ships faster was the idea, but a stop costs at least 24 minutes and saves seconds.
- While you are away: piles should stop at the sign and nothing should shrink. This is a proposal.
- Stations of your own, for example a depot. They will come; how they earn is open.

[1] A-Train manual for the PlayStation, North America, in [this collection](https://archive.org/details/SonyPlaystationManuals). More in the [Japanese manual](https://archive.org/details/ps1jpmanuals) and on [Wikipedia](https://en.wikipedia.org/wiki/A-Train). No source gives the formula behind its growth.

[Design](README.md) · [Places and fuel](Places.md) · [Rescue](Rescue.md)
