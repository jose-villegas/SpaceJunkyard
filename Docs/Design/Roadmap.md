# Roadmap

Six milestones, in this order. The order is decided; there are no dates. **Work belongs to milestone 1 now.**

| | Milestone | Done when |
|---|---|---|
| **1** | [One ship that feels right](#1-one-ship-that-feels-right) | A new player gets through the first trips on a phone without help, and it runs smoothly |
| **2** | [Every trip is a decision](#2-every-trip-is-a-decision) | Distance and fuel make you think, and a mistake costs something but can be put right |
| **3** | [A small company](#3-a-small-company) | The cycle works, led by hand: set up, earn, it breaks through its own growth, adjust |
| **4** | [It runs by itself](#4-it-runs-by-itself) | Ten ships are a pleasure and not work |
| **5** | [Your own network](#5-your-own-network) | You have a reason to leave the first ring |
| **6** | [Other planets](#6-other-planets) | Open |

**How to use it.** A milestone is done when its sentence is true, not when its list is empty. Something that serves only a later milestone waits, but a change now must not block it: a panel keeps the place for a later button, and a save can grow. A change that finishes a part moves it to *In the game* here.

**Nothing is locked.** Every part and every feature is open to the player as soon as it is built, and no code asks whether something is unlocked. A [tech tree](#the-tech-tree) comes late and is laid over the finished parts.

## 1. One ship that feels right

Build, fly, collect, sell, refuel and rebuild with one ship. All panels have their final form, the look of clay and buttons that feel pressed. Planets, parts and light get their look here too.

**In the game:**

- Build a ship in the [yard](../Shipyard/), launch it, collect, sell, and refit it at a habitat after a sale.
- Parts that [stand on the clay](../Shipyard/Parts.md#how-a-part-stands) under the finger, solar wings one by one, and a good first place for a tapped part.
- A view in flight that keeps its angle to the ship once it was turned by hand.
- Refuelling, by itself and for free.
- A second ship like the first, which already reaches into milestone 3.
- Panels and buttons of clay, with sound and vibration, in 19 languages.
- A game that [saves itself](../Salvage/README.md#your-game-is-kept) and goes on where it stopped.

**Being built, in this order:**

| Part | What it brings | State |
|---|---|---|
| **Code folders** | Nothing for the player. Code is sorted by topic, so new code finds its place | In work |
| **Ship panel** | Its final form, with [a place chosen from a list and paid refuelling](Places.md) | In work |
| **Map panel** | Orbit and list of stations, built from the same pieces as the ship panel | Next, after the ship panel |

**The look:**

| Part | What it brings | State |
|---|---|---|
| **Clay planets** | Planets baked from clay shapes, like parts of a ship | The baking is in the game. The new Earth is built, but not in the game: its speed on a tablet has to be measured first |
| **Colours and materials on parts** | They come from the definition of a part, not from code | The first step is built and waits for the same measurement |
| **Light in space** | Light from the Sun and from lit bodies such as Earth, and shadows of the ship on itself | Designed, not built |
| **Softer clay** | Light sinks into the clay and shines through thin edges | Designed, not built |

The last two go in together. With softer clay alone, a ship with the Sun behind it is nearly black, and light from the planet is what helps. What they cost on weak phones decides how much of them is used.

**Missing until the sentence is true:**

- **Without help.** It has to be seen with people who have never played it. Until then nobody knows.
- **Smoothly.** The goal is 60 frames a second. The yard held it in tests on one phone and one tablet while a part was dragged, but parts have learned to stand on the clay since then. That, the new look and weaker phones still have to be measured.
- **All panels in their final form.** The ship panel and the map panel are not there yet.
- **The look.** None of the four parts above is finished.

## 2. Every trip is a decision

**It begins with building:**

| Part | What it brings | State |
|---|---|---|
| **Parts of your own** | The player joins given shapes into a part. Its volume decides what it can do, for example how much a tank holds | Designed, not built |
| **Engine fire** | The flame follows the shape of the nozzle, also of one the player made | Designed, not built |
| **Thrusters** | Small nozzles that turn and move a ship, so that it can work its way through a field of debris. They burn [the same fuel](Places.md#the-price-of-fuel) | Designed, not built |

**Then come the trips:**

| Part | Design | State |
|---|---|---|
| Stations on rings of different radius | [Places and fuel](Places.md#station-orbits) | Decided, the radii are open |
| Burns flown by hand | [Burns](Burns.md) | Decided |
| Rescue of a ship without fuel | [Rescue](Rescue.md) | Decided |
| Maintenance, by hand at first | [Economy](Economy.md#open) | That it comes is decided, the rest is open |

Rescue needs paid fuel and chosen places from milestone 1, and burns by hand make it common.

## 3. A small company

| Part | Design | State |
|---|---|---|
| Several ships | [Orbital salvage](../Salvage/) has two today | How many more is open |
| Stations that grow and make more trash | [Economy](Economy.md#how-a-place-grows) | Direction decided, numbers open |
| Costs that grow with the fleet | [Economy](Economy.md#open) | Open |

**Led by hand:** the player orders the trips of every ship here. Ships that repeat their trips belong to [milestone 4](#4-it-runs-by-itself). Today three things still happen without an order: a full ship flies to sell, it returns for cells left at its pocket, and a trip can include a stop for fuel. All three end in milestone 1, when every trip [becomes an order](Places.md#orders).

## 4. It runs by itself

None of this is built:

| Part | Rules | State |
|---|---|---|
| **Autopilot** | A part that [flies burns](Burns.md#the-autopilot) | Decided. Whether it is built earlier is open |
| **Standing routes** | A ship repeats its trips. A first plan: from pocket to pocket, sell when full, stop on a tap | Planned, not decided |
| **Earning while away** | Ships on standing routes earn at normal speed (1×) for at most eight hours. The sum follows from the past sales of each ship and is paid once, on return | Decided. It needs standing routes first |
| **Other automation** | | Open |
| **Tech tree** | [How it works](#the-tech-tree) | Decided, what is in it is open |

Today no time passes while the game is closed. Earning while away changes that, and has to keep another rule: [looking away should cost nothing](README.md#what-the-rules-have-in-common).

### The tech tree

Decided is only how it works, not what is in it:

- **It comes in this milestone at the earliest,** once the parts it orders exist.
- **It unlocks parts, and a part brings its feature.** The autopilot is the model: whoever has the part has the feature. So a new feature preferably goes with a part, where that fits.
- **It is a layer that can be left out.** The game without the tree is what a sandbox mode is, so a new game can offer both later. Whether money counts in the sandbox is open.

## 5. Your own network

Stations of your own, built from modules, and the Moon. That such stations come is decided; how they earn is open, see [Economy](Economy.md#open).

## 6. Other planets

New systems, long routes and bigger ships. All of it is open, and so is the sentence that says when it is done.

Task: sj-dri

[Design](README.md) · [Places and fuel](Places.md) · [Burns](Burns.md) · [Rescue](Rescue.md) · [Economy](Economy.md)
