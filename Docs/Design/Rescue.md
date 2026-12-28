# Rescue

![Six drawings: four small ships arrive joined, spread to the corners, throw a net over and under Mochi, close it, push it away and let it go at a depot](rescue.webp)

*Drawings, not the game.*

| | |
|---|---|
| **Built** | Nothing. Ships refuel by themselves and for free today, so running dry is rare |
| **Decided** | Four small ships with a net tow a stranded ship to a depot. The price depends on the case. Refuel and Rescue work at any balance, [also into debt](#debt). A ship is never lost against the player's will |
| **Open** | Smaller questions, at the end |

## Course of a rescue

1. A ship that can reach no depot is stranded. **Rescue** takes the place of Refuel and shows price and time. The order is paid at once and cannot be called off.
2. Four small ships without a crew leave a depot, joined as one craft.
3. The stranded ship folds its solar panels. The four separate and take its corners.
4. The front two throw one net over the ship and one under it. The back two light their engines and push.
5. At the depot they take the net back and leave. The tank fills.

Time, speed and other ships go on meanwhile. If the camera is on the stranded ship, time drops to 1× once when the four arrive.

| Rule | Reason |
|---|---|
| A visible ship comes, and it takes its time | Running dry costs time as well as money |
| A net | It fits every shape a player can build. A hook or an arm would not |
| Four ships, two of them with engines | They hold the corners, and the push stays behind the ship |
| It ends with a full tank | A ship in debt would otherwise arrive and be stuck again |
| It works at any balance | The last ship must never end the game for lack of money |

## The edge of Earth's pull

A ship that leaves Earth reaches the end of its pull after 22 to 28 game minutes (**model**). A rescue ordered before that always saves it. Without one, **the game pauses there and asks: rescue or give up.** Giving up is only ever the player's choice, and for the last ship only the rescue is offered.

## The price

**Call-out $50 + trip + full tank.** The trip is the fuel the four burn, out alone and back with the ship. So far away and heavy cost more without a rule of their own. All figures assume the starting price of $600 per unit of fuel; radii are those of [Places and fuel](Places.md#station-orbits).

| **Model**, Mochi with a full hold | Trip | Total |
|---|---|---|
| Typical, with stations at radii 35, 44 and 60 | $32 | $172 |
| Two rings away from a depot | $90 | $230 |
| Leaving Earth, ordered at once | $215 | $355 |
| Leaving Earth, ordered at the last minute | $350, at most $480 | $490, at most $620 |

Refuelling in time is always cheaper: $90 for a full tank against at least $140. The $50 is a **guess** and will be tuned with all other prices.

## Debt

**The balance may fall below zero.** This is the rule for the whole game; it is decided and not built yet.

| | At any balance? | Reason |
|---|---|---|
| **Refuel** | Yes, and it fills the whole tank | A ship at a depot must never be stuck for lack of money |
| **Rescue** | Yes | The same for a ship that can reach no depot |
| **New ships and building** | No, they need the money | They are a choice, never the way out of trouble |

Sales bring the balance up again. **There is no limit to debt and no other help out of it;** the last way out is a new game. This is only fair if it is hard to get deep into debt, so it was tested: the first 20 flights by hand from $200, 20,000 players of each kind (**model**, made before Refuel could go below zero too).

| | Below $0 at any time | Below -$500 |
|---|---|---|
| Average | None | None |
| Beginner | 1 in 10,000 | None |
| Clumsier than a beginner | 1.5 % | 1 in 10,000 |
| Misses nearly every burn | 37 % | 3 % |

A typical rescue costs less than one sale brings in ($200) and fills the tank for three or four more. Almost every rescue follows missed [burns](Burns.md). No extra reserve guards against them, because not every mistake should be covered.

## In the code

| Needed | Exists today | Missing |
|---|---|---|
| An order with a place | `CollectRequest`, `Collector` | The order Rescue and its steps. New phases go to the end of `CollectionPhase` |
| Payment | A deal of [LedgerSystem](../../Assets/Source/World/Ships/Ledger.cs), paid once | A deal that may go below zero |
| Flight and tow | `OrbitTransfer` between circles | Trips from an oval, and leaving Earth. The first is shared with [Burns](Burns.md) |
| A tow without fuel | | `FuelJob`, the energy check before departure and the flames have to skip a towed ship |
| Folded panels | `ShipEnergy`, followed by `SolarLeafSystem` | A switch that folds them without power and in flight, and stops the battery |
| The four on screen | `ClayShipSystem` builds clay from any design | Ships that count neither as fleet nor for messages and selection |
| The net | The distance field that ship clay is made from | The net itself |
| Saving | `SavedOrder`, `SavedFlight` | The step, and the flight of the four. The save version goes up |

**What a change must respect:**

- **Debt meets code that never saw it.** `YardBudget` counts missing money as part of the price, so a free refit would be refused in debt. The money panel has no form for long negative amounts.
- **Position follows from the step,** not from physics: the four hang on the ship and move on fixed paths in time. So a loaded game shows the same picture, and nothing drifts apart at 120×.
- **Any design**, from a bare hull to 128 parts, also without solar panels.

**Order of building,** each playable by itself: the order with price, wait and tow on circles; the four with a simple net; the net on the clay; ovals; leaving Earth. The first needs paid fuel and chosen places from [Places and fuel](Places.md).

## Open

- Whether upkeep may take the balance below zero as well.
- Rescue by another ship of the player's own.
- What the net costs on a weak phone. Nothing is measured yet.

Tasks: sj-1yk, sj-737

[Design](README.md) · [Economy](Economy.md) · [Places and fuel](Places.md) · [Burns](Burns.md)
