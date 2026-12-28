# Places and fuel

![Drawing of the ship panel three times: the four orders, the readings with bars, and the Refuel list with time, fuel and price of each depot](places.webp)

*A drawing, not the game: orders, details, and the list for Refuel. Names, times and prices are examples.*

| | |
|---|---|
| **Built** | Nine stations on one ring with radius 44. The planner picks the place. A ship refuels by itself and for free, and a full ship sells by itself |
| **Decided** | The player picks the place from a list and orders every trip, also to refuel and to sell. Fuel starts at $600 per unit. Stations stand on rings of different radius. The ship panel looks as drawn |
| **Open** | The radii themselves, the way to a rebuild, and a ship at a depot without money |

## Orders

One order is one trip to one place, and the place never changes on the way.

| Order | Accepted if the fuel covers | Ends |
|---|---|---|
| **Collect** | The trip and the way on to a depot | When the hold is full. With room left and nothing to pick up, the ship waits at its pocket |
| **Sell** | The same | With the sale. The ship waits in the berth |
| **Refuel** | The trip | With the filled tank. The ship waits in the berth |

- **At its pocket a ship takes other orders**, while collecting or waiting. The new order replaces Collect. Under way it is busy.
- **A full ship stays where it is** until it is told to sell.
- **An order without enough fuel is refused, with the reason.** This keeps a ship from getting stranded by a tap.
- The automatic detour to a depot goes. It took a decision away from the player.

## Choosing a place

| Rule of the list | Reason |
|---|---|
| Time, fuel and price in every row | These three decide, so places compare without opening anything |
| Sorted by time or by fuel | The quickest and the cheapest are different places in about 6 of 10 orders (**model**) |
| Collect and Sell show one figure: the trip **and on to a depot** | It is the figure that decides whether the order is accepted. The ship burns only the trip now |
| A place out of reach stays, in grey, with its reason | A missing row would explain nothing |
| New figures never reorder the rows | Nothing jumps away under a finger |
| No orbital distance | Time and fuel say what it means |

**Names** are short English words such as Cove, Reef or Kite, the same in every language. A name belongs to a slot in a ring, never to a role, so it stays when the station changes.

## The ship panel

| Part | Holds | Reason |
|---|---|---|
| **Head** | Picture, name, state. The picture centers the ship | It is always clear which ship gets the order |
| **Orders** | Refuel, Rebuild, Collect, Sell, in fixed places | Large targets for a thumb |
| **Details** | Fuel, energy and cargo with bars | Bars stand only here. A second set took room and told nothing new |
| **Rocket** | Large, small or icon only | A phone needs the room for the flight |

With the bars out of sight, low fuel puts a sign on Refuel and low energy one on the rocket. The small map gets a panel of its own later; it is not drawn here.

## The price of fuel

**$600 per unit is decided as the starting price**, paid on arrival for the amount filled, never more than the list showed. The aim was about 10 % of what Mochi earns with a usual load of 20 cells, $200. The $10 per cell behind it is built.

| **Model**, at $600 per unit | Mochi | Second tank | Large hold |
|---|---|---|---|
| Full tank | $90 | $180 | $90 |
| Fuel, share of income on one ring | 10 % | 13 % | 11 % |
| The same with radii 35, 44 and 60 | 12 % | 14 % | 11 % |
| Sales per tank with these radii | 3.6 | 6.6 | 2.0 |

Always the quickest place costs Mochi $24 of fuel per sale and 73 minutes, always the cheapest $5 and 79 minutes. That gap is why the choice belongs to the player.

**Thrusters will burn the same fuel**, so there is one tank, one gauge and one price. There is no free round at a depot. A ship that can reach no depot needs a [rescue](Rescue.md).

## Station orbits

All figures are **radii from Earth's centre**, in world units. The code calls the radius of a ring `CenterHeight`. Earth's own radius is 17.

**The radius has nothing to do with the role.** On a single ring every trip costs much the same and the angles never change. Different radii make each trip a new question.

- **Scattered from a fixed seed**, so a saved game keeps its places.
- **Above about 33.** A ship that catches up on a ring dips to 53 % of its radius and must clear Earth (**model**).
- **No dead ends.** In 60 random layouts with radii 35, 44 and 60, no ship got stuck (**model**). These radii are test values.

## In the code

| Today | Where |
|---|---|
| The order and its state | `CollectRequest`, `Collector`, `CollectionPhase`. `CollectRequest.Check` gives the reason for a grey button |
| The choice of place | [CollectionRoute](../../Assets/Source/World/Garbage/CollectionRoute.cs) takes the earliest place with fuel to spare, or a detour to a depot. `CollectionSystem` feeds it |
| Roles, berths, other ships | `FuelDepot`, `CargoBuyer` and `ShipBuilder` on the station prefabs, `StationBerth`, `OccupiedPlace` |
| Cost of a trip | `OrbitTransfer.Plan`, `ShipWeight`, `BurnCost` |
| Rings and roles in them | `PatchedOrbitAreaConfigurationEntry` on Earth in `WorldSubScene`, dealt out by `GarbagePatchActivatorSystem` |
| The panel | `SalvageHud`, `SalvageHudSystem`, `ShipMessages`. `RunningLow` holds the 20 % limit |

**Planned:**

- `CollectRequest` carries the kind of order and its place. Both are saved.
- One pure function lists the places for an order with time, fuel, price and reason. Buttons, list, simulation and yard all use it, and it replaces the search in `CollectionRoute`.
- The price is a field of `FuelDepot`, so each station can have its own, even 0. The ledger charges it once, like a sale.

**What a change must respect:**

- **An accepted order never strands a ship.** Fuel is planned with a full hold on the way back, as cargo makes every burn dearer. `WeightTests.AnAcceptedOrderNeverStrandsAShipThatFillsItsHold` holds it.
- **The yard has a copy of the ring.** `FirstTrip` assumes nine stations at radius 44 in a fixed order. `ShipyardTests` compares it with the scene, so both change together.
- **Every ring starts with the first station prefab.** Three rings with one station each would be three solar relays. Free roles need another way to deal them out.
- **Stations are saved by body, ring and slot** (`StationId`). Add rings at the end. A saved flight also stores the radius it is bound for, so moving a ring needs a check of older saves.
- **`CollectionTests` holds the automatic behaviour** that goes: detours, sale at a full hold, return to the pocket. Energy, debris and fast-forward tests in the same file stay.

**Room to grow:** 20 stations, other planets and stations of the player's own. The planner knows only trips around one body.

## Open

- **A ship that can reach a depot but cannot pay.** [Rescue](Rescue.md) covers only ships that can reach none, and its rule says that the last ship must never end the game for lack of money.
- Which radii, and how many stations share one.
- How a ship gets to the yard for a rebuild, together with maintenance. Until then **Rebuild** does what Refit does today: after a sale, in the same berth.
- The small map: how it shows routes and all stations.

Tasks: sj-464, sj-dre, sj-m3m

[Design](README.md) · [Economy](Economy.md) · [Burns](Burns.md) · [Orbital salvage](../Salvage/)
