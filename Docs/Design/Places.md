# Places and fuel

![Drawing of the ship panel three times: the four orders, the readings with bars, and the Refuel list with time, fuel and price of each depot](places.webp)

*A drawing, not the game: orders, details, and the list after a tap on Refuel. Names, times and prices are examples.*

| | |
|---|---|
| **Built** | Nine stations on one ring at height 44. The game picks the place. A ship refuels by itself and for free, and a full ship sells by itself |
| **Decided** | You choose the place from a list. You order every trip, also to refuel and to sell. Fuel costs $600 per unit. Stations stand at different heights. The ship panel looks as drawn |
| **Open** | The heights themselves, and the way to a rebuild |

## The ship panel

| Part | What it holds | Reason |
|---|---|---|
| **Head** | Picture, name and what the ship does now. A tap on the picture centers the ship | You always see which ship you command |
| **Orders** | Refuel, Rebuild, Collect, Sell | Large buttons in fixed places, for a thumb |
| **Details** | Fuel, energy and cargo, each with a bar | Bars live only here. Twice on the screen they took room and told nothing new |
| **Rocket** | Makes the panel large, small or just an icon | A phone needs the room to see the flight |

Because the bars are out of sight during orders, a warning sign stands on **Refuel** when fuel is low, and on the rocket when energy is low. A grey order says why at the first tap.

The small map gets a panel of its own later. It is not drawn here.

## Choosing a place

**Order, then place.** A tap on Refuel, Collect or Sell lists every place that can do it. Tap a name to see the route. The green arrow sends the ship. The sign of a place opens its details.

| In the list | Reason |
|---|---|
| Time, fuel and price in every row | These three decide, so you can compare without opening anything |
| Sort by time or by fuel | The quickest and the cheapest are different places in about 6 of 10 orders (**model**) |
| Collect and Sell show the fuel for the trip **and on to a depot** | One figure tells whether you can go. The ship burns only the trip now |
| The fuel bar shows that need in stripes | You see what is left |
| A place you cannot reach stays, in grey, with its reason | A missing row would explain nothing |
| Rows never change order by themselves | Nothing jumps away under a finger |
| No orbital distance | Time and fuel say what it means |

**Names** are short English words such as Cove, Reef or Kite, the same in every language. A place keeps its name, and the sign beside it tells the role.

The list has to carry on with 20 stations, other planets and your own stations later.

## Only you give orders

One order is one trip to one place, and the place never changes on the way.

| Order | How it ends |
|---|---|
| **Collect** | The ship stays at its pocket until the hold is full. With room left and nothing to pick up, it waits there for more |
| **Sell**, **Refuel** | With the sale or the filled tank. Then the ship waits in the berth |

- **At its pocket a ship takes other orders**, while collecting or waiting. So you can sell half a load or refuel, and never wait for the last cells. Under way it is busy.
- **A full ship stays where it is** until you sell.
- **Collect and Sell need enough fuel to reach a depot afterwards**, Refuel only for its own trip. Otherwise the order is refused, with the reason. Both rules keep you from getting stranded by accident.
- The automatic detour to a depot goes. It took a decision away from the player.

## The price of fuel

**$600 per unit.** You pay on arrival, for the amount filled, and never more than the list showed. The aim was about 10 % of what Mochi earns with a usual load of 20 cells, $200.

| **Model** | Mochi | Second tank | Large hold |
|---|---|---|---|
| Full tank | $90 | $180 | $90 |
| Fuel, share of income on one ring | 10 % | 13 % | 11 % |
| The same with heights 35, 44 and 60 | 12 % | 14 % | 11 % |
| Sales per tank with these heights | 3.6 | 6.6 | 2.0 |

Going to the quickest place costs Mochi $24 of fuel per sale and 73 minutes, the cheapest $5 and 79 minutes. That gap is why the choice belongs to the player.

**Thrusters burn the same fuel.** These small engines will move a ship among the debris while it collects. One tank and one price are enough to look after.

A ship without fuel and money is stranded. There is no free round at a depot; [Rescue](Rescue.md) is the way out.

## Station heights

**Height has nothing to do with the role.** Any kind of station can stand at any height, and not every station does everything. On a single ring every trip costs much the same, and the angles between the stations never change. Different heights make each trip a new question.

- Stations are scattered from a fixed seed, so a saved game keeps its places.
- **Above about 33.** A ship that catches up on a ring dips to 53 % of its height, and Earth's radius is 17 (**model**).
- **No dead ends.** In 60 random layouts with heights 35, 44 and 60, no ship got stuck (**model**). These heights are test values.

## Open

- Which heights, and how many stations share one.
- How a ship gets to the yard for a rebuild. It is being worked out together with maintenance. Until then **Rebuild** does what Refit does today: after a sale, in the same berth.
- The small map: how it shows routes and all stations.

Tasks: sj-464, sj-dre, sj-m3m

[Design](README.md) · [Economy](Economy.md) · [Burns](Burns.md) · [Orbital salvage](../Salvage/)
