# Burns

![Three drawings: holding the button while the path bends toward the aim, the ship correcting a good burn by itself, and a wider segment after a burn that was too short](burns.webp)

*Drawings, not the game. Left: hold. Middle: a good release, the ship corrects. Right: a miss, with a wider segment for the next try.*

| | |
|---|---|
| **Built** | Every burn flies by itself |
| **Decided** | You fly both burns of a trip by hand, from the first trip on. A part that you buy later takes them over |
| **Open** | How the timing feels on a phone, and the points at the end |

## Hold and let go

Time drops to 1× shortly before the burn, and the ship waits for you. Hold the button: the engine burns, a marker runs along the ring and the path bends toward the aim. Let go inside the green segment. **Only letting go takes skill.** The start is not timed.

| You let go | What happens | Fuel |
|---|---|---|
| **Perfect**, in the middle | The burn is done | The least |
| **Good**, elsewhere in green | The ship corrects by itself, and you see it | A little more |
| **Outside** | The ship flies the wrong path. You adjust at once, by hand | More for a larger error |

- **A bigger burn puts the segment farther along the ring,** so the hold tells you how large the burn is.
- **Each adjustment has a wider segment than the burn before,** up to a limit. A mistake should not grow into a wall.
- **No adjustment is certain.** Otherwise every burn would end well, and neither care nor the autopilot would be worth anything.
- **Every burn ends at a maximum length.** One slip can never throw a ship out of its system. That takes several misses in a row.

## How wide

Full width in real seconds. The difficulty is the same from the first trip on.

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

The second row is normal play. Adjustments eat the reserve, and about half of the stranded ships arrive with too little fuel left for a depot. So a careful beginner refuels early, and [Rescue](Rescue.md) has to be affordable.

## The autopilot

It is a part for the ship. It flies departure and arrival by itself and does not slow time. This is what makes it worth buying: until then every ship needs your hand at every burn.

**If nobody is there** and the ship has no autopilot, it does not arrive. It goes into a safe orbit nearby and waits until you finish the trip. Being away never costs a ship.

## Open

- What happens to a departure that nobody flies. Proposal: the ship coasts on, spends nothing and waits for a new order.
- Several ships that need you at once. Proposal: the next deadline first, and a waiting ship slows time only once.
- When the autopilot becomes available. Advice: before the second ship.
- What *Good* and an adjustment cost exactly. The drawing takes 3 % of the tank for *Good*.

Task: sj-84v

[Design](README.md) · [Places and fuel](Places.md) · [Rescue](Rescue.md)
