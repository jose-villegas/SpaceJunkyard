# Orbital salvage

The flight: ships carry debris from stations to habitats on real orbits, and every trip is an order. This page is about the simulation in [World](../../Assets/Source/World).

![The ring around Earth from above: nine named stations in three colours, a patch of debris behind each, and a green path from the low orbit out to the debris of Dew](ring.webp)

*Seen from above, all move clockwise. White: debris. Small green dots: berths. The green path is a first trip, with the ring as it stands when the ship arrives.*

| To change | Read |
|---|---|
| Stations, orders, orbits, energy, fuel | This page |
| What the player sees and touches, the camera | [Flight panels](Panels.md) |
| What is kept and when | [Saved games](Saves.md) |
| Why orders and prices are as they are, what comes next | [Places and fuel](../Design/Places.md) |
| In which order the systems run | [One step of the flight](../README.md#one-step-of-the-flight) |

## Stations and debris

| Role | Component on its prefab | Does | Today |
|---|---|---|---|
| **None** | | Only throws out debris | Cove, Fern, Pebble |
| **Depot** | `FuelDepot` | Fills tanks | Reef, Dew, Moth |
| **Habitat** | `CargoBuyer`, `ShipBuilder` | Buys cells, refits and builds ships | Kite, Owl, Wisp |

- **Every station has a pocket,** the place its debris drifts to, 10° behind it. Ships that collect wait there.
- **Depots and habitats also have a berth,** 3.5 units ahead, or [more for a large ship](../Shipyard/README.md#blueprints-and-files). A station without a role has none.
- **A role is not a kind of station.** `PlaceSearch` reads the components, so one station can have several roles, and a depot can have its own price.
- **Debris:** a station starts with 7 cells and then sends 1 or 2 at a fixed pace of its own, between 2 and 20 seconds. A cell drifts for 6 seconds before it can be picked up. At 20 cells, those on their way included, the station pauses, and what it missed is not made up for (`GarbageSpawnSystem`).
- **The numbers are random but seeded by the slot,** so every new game has the same debris.
- **A station can be closed** by disabling it. Cells on their way still arrive, those not yet released are dropped, and an order bound for it ends when the ship gets there. Nothing in the game closes one yet; only tests do.

## Orders

**A ship does nothing without an order.** The screen writes a `CollectRequest` with an action and a place, and `CollectionSystem` turns it into the ship's `Collector`.

```mermaid
flowchart TB
    Ask["CollectRequest<br/>action and place"] --> Check{"Free, and<br/>place in reach?"}
    Check -->|no| Drop["Dropped"]
    Check -->|yes| Wait["Searching<br/>until there is energy for both burns"]
    Wait -->|Collect| Pocket["Fly to the pocket"]
    Wait -->|Refuel| Depot["Fly to the depot"]
    Wait -->|Sell| Buyer["Fly to the habitat"]
    Pocket --> Load["Pick up, wait for more"]
    Load -->|hold full| Idle["Idle, stays where it is"]
    Depot --> Fill["Pay, then fill"] --> Idle
    Buyer --> Paid["Unload, get paid"] --> Idle
```

- The place never changes. If it cannot be served any more, the order ends and the cargo stays aboard (`CollectionSystem.Depart`).
- On its way and in a berth a ship finishes its order first. At its pocket it takes any other, which ends the pickup (`Collector.Takes`).
- Collect ends with a full hold. In an empty pocket the ship waits (`CollectionSystem.Collect`).
- A missed launch window is planned again, to the same place (`PowerInterval.MissedLaunch`).
- Two ships may share a place. It is only marked as taken (`OccupiedPlace`).
- A request without a place takes the soonest free one. The panels always name one (`PlaceList.Soonest`).

**One exception:** a ship from a saved game that no longer can fly (`Grounded`) borrows what it lacks and goes to a habitat by itself, the only place that can help it. It takes no orders.

**One list for all.** `PlaceList` works out time, fuel, price and reason for each station. The buttons, the station list, the simulation and the yard's launch check all ask it, so none can promise what another refuses. There are two kinds of reasons:

| Reason | Type | Values |
|---|---|---|
| **About the ship** | `OrderBlock` | Busy, no energy, hold empty, hold full, tank full, cannot fly |
| **About the place** | `PlaceBlock` | Closed, around another planet, no depot to go on to, not enough fuel now, not even with a full tank |

## Trips

`OrbitTransfer.Plan` knows two kinds of trips. Both begin and end with a burn, and the planner only knows trips around one body.

- **To another radius:** half an ellipse, begun at the moment that makes ship and target meet. From the low orbit at radius 26 to the ring at 44 that takes 13 minutes and 24 % of Mochi's tank (**model**). The chance for one pocket comes back every 30 minutes.
- **On the same ring:** one lap on another orbit, back to the point where it began, while the target gets there. A target up to 120° ahead is caught on the inside, one farther ahead is awaited on the outside. Otherwise the ship would dip too close to Earth.

![Two rings from above: a target 95 degrees ahead is caught on a smaller lap in 27 minutes, one 215 degrees ahead on a larger lap in 51 minutes](trips.webp)

*Drawn with the game's formulas. Green: the ship and its lap. Yellow: the target as the ship leaves.*

From a pocket to a habitat with a full hold takes 27 to 59 minutes of game time and 3 to 26 % of Mochi's tank (**model**, on today's ring).

- **A burn is no instant push.** It takes Mochi 8 seconds, longer for a heavier ship, but never more than 4 % of the trip: the curve that joins the two orbits is only exact for a short arc.
- **Once ignited, both burns happen,** whatever comes. That is why their energy and fuel are checked before.
- **On arrival the ship takes over the target's orbit exactly.** `StationBerth.InFormation` relies on it.

**The stage of a flight** has one answer, `ShipFlight.Of`: in orbit, waiting, preparing, first burn, coasting, preparing again, second burn. It is separate from the order, as every order flies the same way. It gives the seconds until preparation, until ignition or cutoff, and until the middle of the next or current burn. The last of those goes below zero in the second half of a burn.

- **Worked out, never stored,** from the trip and the wings as they are after a step. So a save needs no field for it.
- **Preparing** begins with the first fold or turn and ends at ignition. A ship with folded wings that need not turn skips it.
- **The stages count up along a trip.** A long step can skip some, and whoever shows them compares the last one seen with the new one.
- **The compass, burn labels, map and exhaust read this.** The compass allows for rounding at ignition; the effects use the exact burn window. `TripPrediction` also checks that the destination is still there and can draw a route preview without changing the live ship's stage.

An idle ship at a habitat or fuel depot berth reads **Docked**. Elsewhere it reads **In orbit** unless its hold is full. A refit needs a habitat berth and an empty hold; no prior sale is required.

**Selling** means a ship is at the buyer's berth with cargo to sell. **Preparing** means its wings are folding before work, not before a burn. A ship that cannot fly reads **Needs refit** at a habitat berth, ahead of **Docked**.

## Energy

`ShipEnergy` holds the battery and how far the wings are open. `SolarEnergySystem` finds light and shadow within a step.

| | Mochi |
|---|---|
| Battery | 180 units |
| In sunlight with fully open wings | + 2 per second, whatever the angle |
| In shadow | − 1 per second |
| Each ignition | 10 units |
| Opening or folding the wings | 8 seconds |

- **Wings are folded** for each burn, and from arrival until the work is done, also while the ship waits for debris. So a ship at work does not charge.
- **A trip starts only with energy for both burns.** The first is paid at ignition, the second is set aside (`Kept`), and no shadow can drain it. Every ship that leaves can brake.
- **A ship faces along its balanced push.** The clay frame aligns the design's calculated forward with the orbital heading and follows its reversal for braking. A design whose engines push sideways or toward its tail can lead with that side or tail. Berths and flight markers use the orbit; design pictures keep the yard view. Continue rebuilds the flight frame alongside the clay for each distinct design, without changing its saved burn time.
- **Alignment precedes ignition.** The orbit sets the burn direction; the built-in turn takes at most 12 simulation seconds for a half turn relative to the path. Folding and turning happen together, so the longer preparation counts. An existing window is kept if both fit; otherwise the next viable window changes the ETA. The same transfer uses the same fuel and ignition energy. The ship flips during coast only if the burns have opposite signs: a descent has two retrograde burns. It returns to the tangent after cutoff. `OrbitTransfer` samples attitude from the burn windows in simulation time, including across long fast-forward steps.
- **Each nozzle shows its own throttle.** A zero-throttle booster is dark. Above zero, its maximum flame length rises from 15% to 100% of 4.7 yard units. The same rule lights a backward-facing engine when it contributes to balance. Where an engine leans its push, the flame bends just behind the rim of the opening and is straight from there on; the clay stays still (`FlameBend`, and the same line in `EngineFlame.shader`). The Fire effect has a depth-writing core and an additive veil; `EngineFlameSystem` draws each layer once for the visible fleet and omits the veil for short screen projections. Ignition and cut use visual seconds at every flight speed, freeze in pause and use a still shape with reduced motion. The exhaust has no part entities, and the camera fits the solid ship.
- **An empty battery** stops work and takes no orders. An idle ship shows only a badge on its icon; trying an order explains the refusal. A ship at work still warns. It opens its wings, charges enough to survive folding them in the dark, folds and goes on.
- **Shadow:** a ship is dark while a planet or moon covers the middle of the Sun. Beyond 1,400 units from the Sun there is no light.
- **How the wings roll is only for the eye** (`SolarLeafSystem`).

## Fuel and weight

- **Every kilogram counts.** Parts, fuel and cargo make each burn dearer, by the rocket equation in `BurnCost`. A full hold makes the same trip cost a quarter more.
- **No order strands a ship.** Collect and Sell need fuel for the trip and the way on to a depot. For Collect that is planned with a full hold. Refuel needs only the trip.
- **Refuel** pays on arrival and then fills, 120 seconds for a whole tank. It always fills it up, [also into debt](../Design/Rescue.md#debt). What is paid for reaches the tank even if the depot closes.
- **The bill** is in whole dollars, rounded up: $90 for Mochi's tank.

## Money

**Only `LedgerSystem` changes the balance.** Who wants something puts a `Deal` with a new number into the request and waits for the answer.

- **The same number is never paid twice.** The ledger remembers 32 answers, also in a saved game, and refuses a number older than those.
- **It looks again by itself:** a ship must be in its berth with the cells it offered.
- **A sale or a refill** is settled in the step in which the ship asks for it, as the ledger runs a second time after `CollectionSystem`. That is not always the step it arrives: without power it waits first. Filling the tank then takes its time.
- **Another ship** is built for the price the player said yes to (`ShipLaunch.Agreed`) or not at all. The fleet has at most two ships, and the new one needs a free berth at a habitat.

## The same at every speed

Speeds are 1, 20 and 120. At 120×, one step can cover 40 seconds, longer than a whole burn. So everything that takes time works out the whole step, with the moment each thing happens: cells are picked up one by one at their own time, work counts only while there was power, and light and shadow are split where they change. A pause and a refit make the step zero seconds long.

## To tune

| Where | What |
|---|---|
| [Economy](../../Assets/Settings/Economy.asset) | Money of a new game, price of a cell, most ships, weights, exhaust speed, energy of a burn |
| [Fuel Depot](<../../Assets/Prefabs/Fuel Depot.prefab>) | Price per unit of fuel ($600, 0 is free), time for a whole tank, berth |
| [Habitat](../../Assets/Prefabs/Habitat.prefab) | Berth |
| [WorldSubScene](../../Assets/Scenes/WorldSubScene.unity), on Earth | Rings with their stations, pace and limit of debris |
| WorldSubScene, `GameAssets` | The station prefabs, dealt out in turn along each ring |
| [Sun](../../Assets/Prefabs/Sun.prefab) | Reach of its light |
| [Ship](../../Assets/Prefabs/Ship.prefab) | Start orbit, and Mochi's numbers when a flight is opened without a yard. A built ship has those of [its parts](../Shipyard/Parts.md#the-catalogue) |

## To extend

**A new role for stations:** a component on the prefab, a flag in `StationRoles`, and its lines in `PlaceSearch.TrySurvey` and `PlaceList.Serves`.

**A new order** also needs:

1. A number at the end of `OrderAction`, after `None`, and of `CollectionPhase` if it has a phase of its own. Both are in saved games.
2. The same in `GameSaves.IsSound`, which calls every number it does not know damaged, and a [higher version](Saves.md#versions).
3. Its phase in `CollectionSystem.Depart` and what happens on arrival in `ServiceTarget`.
4. If it costs or earns money, a deal of its own in `LedgerSystem`.
5. Its reasons in `CollectRequest.Check` or `PlaceList`, and [a button](Panels.md#to-extend).

**A station more, or a ring:** the scene, [its name](../../Assets/Settings/StationNames.asset), and the copy of the ring in `FirstTrip`, which the yard uses because the scene is not loaded there. More is told in [Places and fuel](../Design/Places.md#in-the-code).

## Tests

| Change | Run |
|---|---|
| What starts, ends or replaces an order | `OrderTests` |
| Which places are offered, with time, fuel and reason | `PlaceListTests` |
| Pickup, debris, pause, every speed | `CollectionTests` |
| Orbits and burns | `OrbitTransferTests` |
| The stage of a flight | `FlightStageTests` |
| Fuel and weight | `BurnCostTests`, `WeightTests` |
| Light, shadow, wings | `SolarEnergyTests`, `SolarRollTests` |
| Deals, several ships | `FleetTests` |
| The ring against its copy | `ShipyardTests` |

[Documentation](../) · [Flight panels](Panels.md) · [Saved games](Saves.md) · [Places and fuel](../Design/Places.md) · [Shipyard](../Shipyard/)
