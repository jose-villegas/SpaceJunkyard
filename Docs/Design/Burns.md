# Burns

![Three drawings: holding the button while the path bends toward the aim, the ship correcting a good burn by itself, and a wider segment after a burn that was too short](burns.webp)

*Drawings, not the game. Left: the hold. Middle: a good release, the ship corrects. Right: a miss, with a wider segment for the next try.*

| | |
|---|---|
| **Built** | Every burn flies by itself |
| **Decided** | Both burns of a trip are flown by hand, from the first trip on. A part that can be bought takes them over |
| **Open** | How the timing feels on a phone, and the points at the end |

## The rule

Time drops to 1× shortly before a burn, and the ship waits. The engine burns as long as the button is held. A marker runs along a ring, and the path bends toward the aim. **Only the release is judged.** The start is not timed.

| Release | Result | Fuel |
|---|---|---|
| **Perfect**, in the middle of the segment | The burn is done | The least |
| **Good**, elsewhere in it | The ship corrects by itself, visibly | A little more |
| **Outside** | The ship flies the wrong path. The next hold follows at once | More for a larger error |

| Detail | Reason |
|---|---|
| A bigger burn puts the segment farther along the ring | The length of the hold tells the size of the burn |
| Each adjustment has a wider segment, up to a limit | A mistake should not grow into a wall |
| No adjustment is certain | Otherwise neither care nor the autopilot would be worth anything |
| Every burn ends at a maximum length | One slip can never throw a ship out of its system. That takes several misses in a row |
| Losing the finger or the window is a pause, not a release | A phone call must not cost a ship |

## How wide

Full width in real seconds, the same from the first trip on.

| | Perfect | Good | State |
|---|---|---|---|
| Departure and braking | 0.24 | 0.84 | Decided |
| First adjustment | 0.50 | 1.20 | Decided |
| Second | 0.60 | 1.44 | Proposal |
| Third and later | 0.68 | 1.60 | Proposal |

## How often it goes wrong

**Model**, 100,000 trips for each kind of player. How exactly people let go is a **guess**; nobody has been measured on a phone.

| Rescues per 100 trips | Beginner | Average | Practised |
|---|---|---|---|
| Every trip starts with a full tank | 1 | 0.006 | None seen |
| Refuelling only when needed | About 11 | Not worked out | Not worked out |

The second row is normal play. Adjustments eat the reserve, and about half of the stranded ships arrive with too little fuel left for a depot. So [Rescue](Rescue.md) has to be affordable.

## The autopilot

A part for the ship. It flies departure and arrival by itself and does not slow time. That is its value: without it every ship needs a hand at every burn.

**A ship without it that nobody attends does not arrive.** It goes into a safe orbit nearby and waits until the player finishes the trip. Being away never costs a ship.

## In the code

| Today | Where |
|---|---|
| Plan and flight of a trip | [OrbitTransfer](../../Assets/Source/World/Dynamics/Orbiting/Components/OrbitTransfer.cs): `Plan` fixes both burns and the arrival, `Advance` moves the ship along them |
| Fuel | `FuelJob` in `OrbitingSystem` charges the change of speed within each step through `ShipWeight.Spent` |
| Energy | `ShipEnergy`: a ship leaves only with energy for two burns, and the second is set aside |
| Time | `GameDynamics`: speeds 1, 20, 120, and pause |
| Pictures and marks | `TripPrediction`, `OrbitGuide`, `SpaceMarks`, `EngineExhaustSystem` |

**What is missing:**

- **A ship on an oval.** Today it is either on a circle (`Orbiter`) or on a finished plan between two circles. A missed burn leaves it on neither, and `Plan` cannot start there. [Rescue](Rescue.md) needs the same.
- **A result from outside.** The hold runs in real seconds, so the presentation times it and hands over the outcome as a request, like an order. The simulation never reads the finger.
- **The part.** A new module in `Modules.asset`, and a new `PartKind` at the end of its list.

**What a change must respect:**

- **The same trip at every speed and step size.** `CollectionTests.FastForward_FliesTheSameTripAtEverySpeed` and `BurnCostTests` hold it for automatic burns. The autopilot must keep it.
- **Once ignited, a trip is committed** (`OrbitTransfer.Committed`). Orders, saves and energy rely on it, and adjustments loosen it.
- **Fuel is always charged by weight** through `BurnCost`, corrections included, or heavy ships get them too cheap.
- **A save in the middle of a trip goes on bit for bit.** Adjustments need fields in `SavedFlight` and a higher save version. `GameSaveTests` holds it.

## Open

- What happens to a departure that nobody flies. Proposal: the ship coasts on, spends nothing and waits for a new order.
- Several ships that need a hand at once. Proposal: the next deadline first, and a waiting ship slows time only once.
- What an adjustment takes from the battery, as only two burns are paid for today.
- When the autopilot is built. From then on it is open to every player, as [nothing is locked](Roadmap.md) before the tech tree. Advice: before the second ship.
- What *Good* and an adjustment cost exactly. The drawing takes 3 % of the tank for *Good*.

Task: sj-84v

[Design](README.md) · [Places and fuel](Places.md) · [Rescue](Rescue.md)
