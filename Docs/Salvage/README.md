# Orbital salvage

![Mochi firing its engines as the dashed cyan orbit grows toward the amber ring](departure.webp)

*The pictures on this page are from before the panels were made of clay. Signs, colours and places of the panels differ now.*

Tap a panel's icon to change its size. The game remembers it, separately for phones and desktops.

- **Money** (top left) shows your cash, also on its icon.
- **Ship** (bottom left) shows the ship's picture, its name, what it is doing and where. The switch at its foot goes between its **commands** and its **details**: fuel, energy and cargo. It shrinks to a line with the commands, then to its icon, whose sign tells what the ship is doing or what is wrong. A tap on the picture or the name brings the usual angle back with the ship in the middle. Deselecting a ship leaves its cargo and current order intact.
- **Time** (top right) is a clock with the current speed. It opens **pause** and the three speeds, which count for every ship and station, even with no selection.
- **Map** (below the clock) has two pages. **Orbit** shows the graph with the lowest and highest point at their places, the time to ignition and to the meeting, and, where there is room, a legend. **Stations** lists every station around the planet in the order of the ring, with what it asks, pays or has, and a tap shows one in full. Closed, the icon counts down to the arrival. Choosing another ship goes back to its orbit.
- **Fleet** (bottom right) comes with the first sale. It opens rows of pictures. The first, smaller one with a **price** builds one more like the ship in view, and asks before it buys. A plus on it means you can have it now, struck-through coins that you cannot pay it yet. While it is grey, a tap on it says why: no money, no free berth at a habitat, or a full fleet. You can own **two ships**. Then comes each ship in the order you bought them, with the sign of its state. Tap one to look at that ship. The icon shows how many ships you have, and its sign the worst state among those out of view.

A new ship is built for the price the player said yes to, or not at all: `ShipLaunch.Agreed` carries it, and the ledger answers `Refusal.Price` if the berth's fee has changed since.

You choose the place of every order, also one that another ship has chosen. Then the two share it.

Drag in open space with one finger or the left mouse button to turn the view around the ship, also from below. Slide two fingers together, or drag with the right mouse button, to move the view. Pinch, turn the mouse wheel, or hold **+** or **−** to zoom. Two fingers only do one of the two until you lift one. Tap open space twice, or press **Home**, to get the usual angle back with the ship in the middle.

The usual view is fixed in space, and the ship turns under it. Once hands turn or move the view, it keeps its angle to the ship all the way round, until two taps; a zoom changes neither, and another ship keeps whichever it is, unless the planet would hide it and no hand holds the view: then the usual view comes back. In code this is one frame, `CameraTracker`, that stands still or turns by `OrbitTransfer.Heading`.

Only your finger turns the view, and the ship always stays on the screen. Where the planet would come between the camera and your ship, the turn feels heavier and the camera slides along the planet. If the ship flies behind the planet by itself, the view stays as you left it.

All of this works while paused and at any speed, and it never changes the simulation. The angle and the zoom stay the same after a refit or when you switch ships.

Tap **Collect** for the list of pockets, the earliest arrival first. While all of them are empty, the nearest is first. Each row has the time, launch wait and both burns included, and the fuel. A tap on its name shows the way there in space and on the map, a tap on its sign the figures in large. The green arrow sends Mochi, on exactly what its row shows. The clock and the pump at the foot sort by time or by fuel.

**Matching orbit** covers the approach. **Arrival** counts down in simulation minutes and seconds.

These signs are the same in space and on the small map:

| Sign | What it shows |
|---|---|
| **Four corners** | The pocket or station berth Mochi is bound for. They turn pale behind a planet. In space an arrow points to a target outside the view or behind a panel |
| **Ring** | Where you will meet, with the time until then |
| **Dashed path** | Mochi's way. Both paths shorten as they approach the ring |
| **Solid amber path** | The target's way to the ring |
| **Flame** | The time until the engines start |
| **Pe** and **Ap** | Periapsis and apoapsis, the lowest and the highest point of the orbit. The map also gives their distance from the middle of the planet |

**Tap the corners or a sign** for a short explanation, also on the clocks of the map. Tap elsewhere to dismiss the note, or let it fade. You can still drag from a sign to turn the view.

**Tap a grey order** and the game says why it does not work now: the ship is busy, the hold is empty or full, the tank is full, or the battery is empty. A grey arrow in a list says what is wrong with that station: too little fuel for the way, no depot to go on to, or closed.

On the map and in space, **long cyan dashes** show sunlight and **short blue-violet dashes** show shadow. They follow the current positions of planets and moons. The shadow can move before Mochi gets there.

<img src="orbit.webp" width="49%" alt="Mochi in low Earth orbit before the order">
<img src="transfer.webp" width="49%" alt="The dashed transfer orbit changes from cyan to blue-violet behind Earth">

**Burn 1 · Raise apogee.** The farthest point (apogee) rises from 26 to 44. The closest point (perigee) stays at 26. Mochi coasts halfway around the ellipse.

<img src="approach.webp" width="49%" alt="Mochi approaching the amber rendezvous diamond">
<img src="circularization.webp" width="49%" alt="The second burn raises perigee toward the station orbit">

**Burn 2 · Circularize.** At apogee Mochi is moving too slowly to stay on the ring. A second prograde burn raises perigee to 44 and matches the pocket’s speed and period.

![The amber guide disappears as Mochi matches the pocket and loads the first cell](pickup.webp)

## Cargo and sales

<img src="loaded.webp" width="49%" alt="Mochi carrying 20 cells with Sell available and no cash earned">
<img src="sold.webp" width="49%" alt="Mochi at a habitat with an empty hold and $200 in Resources">

Mochi holds **24 cells**. Collecting goes on until the hold is full: when the pocket is empty, Mochi waits there for new cells. Tap **Sell** at the pocket or while idle to fly to a habitat with a partial load. Once Mochi matches the buyer’s berth with power and folded wings, the habitat buys the entire load for **$10 per cell**.

Mochi only does what you order. With a full hold it stops and keeps its load. **Hold full** means that it can take no more until you sell. At its pocket, collecting or waiting for cells, it takes any other order, which ends the pickup. On its way it finishes its order first.

Messages about the ship stand on its panel: what a sale paid, or an empty battery. What the open panel already says under the ship's name brings no message. Each leaves by itself, or swipe it aside. The **speech bubble** counts what still lasts, and a tap shows it. **Can't save** stands there too, for as long as the game cannot save itself. While the messages are folded, it also comes up once in words. On a small phone the open panel leaves them no room: it becomes a line while there is something to read, and a tap on the rocket brings it back and lets the message wait. A list of stations stays open, and a message waits until you are done with it.

While the ship waits at the habitat with an empty hold, **Rebuild** opens the [yard](../Shipyard/README.md#refit).

Fuel depots sell fuel. Habitats buy cargo. If a station closes before Mochi gets there, the order ends and Mochi keeps its load.

Tap the **clock** to show the speeds. Use **1×** to watch the burns. **20×** and **120×** advance the whole simulation, including production and pickup. The countdown uses simulation seconds. Keys **1** to **3** choose a speed too.

**Pause** or **Space** stops the whole simulation. You can still look around, switch ships and give orders: a ship plans its trip at once and leaves when time goes on. Space goes back to the speed before, and any speed ends the pause.

## Solar energy

![Solar panels folded, partway open and rolled to face the light](../Rendering/wings.webp)

The wings open once the ship coasts and fold again in time for the next burn. Both take up part of the coast:

- **Charge** needs sunlight and fully open wings. The angle to the Sun makes no difference.
- **Folding** takes **eight simulation seconds**, and so does opening. After braking they stay folded until pickup, sale or refueling is done, unless the battery runs empty.
- **The roll is only for the eye.** The panels open out along their masts and roll about them, so that the blue faces look to the Sun as well as they can. When the Sun crosses the line of the wings, they roll over, half a turn in ten simulation seconds.

[ShipEnergy](../../Assets/Source/World/Dynamics/Orbiting/Components/ShipEnergy.cs) decides how far the wings are open, and `SolarLeafSystem` only draws it.

<img src="eclipse.webp" width="49%" alt="Mochi in Earth's shadow with an empty battery and Collect disabled">
<img src="sunrise.webp" width="49%" alt="Mochi back in sunlight, charging with Collect available again">

Leave Mochi in its starting orbit at **120×** to watch an eclipse. The yellow sun means sunlight reaches the ship, even with its panels folded. The blue eclipse means the ship is behind a planet or moon, or outside the Sun’s range. A full battery lasts **180 simulation seconds** in darkness and recharges in **90 seconds** of sunlight with open wings.

Watch the shadow move across the station ring. Ships, stations and drifting cells darken as they cross it. Station windows and engine plumes stay visible on the night side.

Each burn takes **10** of the battery’s 180 units. A trip has two, so a ship leaves only with energy for both. The first is paid at ignition. The second is set aside, and darkness cannot drain it, so every ship that leaves can brake. If nothing else is left, the gauge stops there. Fuel, or energy that work waits for, **beats** in its sign and bar from 20% down. A ship with too little for a trip keeps its order, shows **Low battery** and leaves by itself after charging.

At **0%**, new commands are rejected. If power runs out during service, Mochi pauses, coasts to recover enough charge for one fold in shadow, then stows the wings and resumes. Missed launch windows are replanned.

## Fuel

![Mochi refilling beside a fuel depot with the selected ship’s fuel gauge visible](refueling.webp)

Each ship starts full. Both acceleration and braking use fuel, more for a heavier ship. Parts, fuel and cargo all weigh something, so a full hold makes the way to the buyer dearer than the way to the pocket, and every further tank adds a little less range. Heavy ships also burn longer, and more boosters shorten that. A burn lasts at most 4% of the flight, so a very heavy ship with few boosters burns shorter than its weight asks for, for the same fuel. Coasting and pickup are free. The first trip uses about a quarter of Mochi’s tank.

**Collect** and **Sell** only go where enough fuel is left to reach a depot afterwards, for a pickup even with a full hold. The fuel in the list is for both ways. **Refuel** needs only the way to the depot.

Mochi refuels only when you order it. Each depot has its own price, **$90** for an empty standard tank. It takes the money when the ship is in its berth, then fills the tank. **It always fills it up:** if your cash does not cover the price, your balance falls below zero, and your next sales bring it up again. What you have paid for reaches the tank even if the depot closes meanwhile. New ships and parts still need the money.

## Your game is kept

The game saves itself after a deal or an order, but at the earliest five seconds after its last attempt. Without either it saves 30 seconds after the last attempt, if time has passed in the game. It also saves when you leave the app. When saving fails twice in a row, **Can't save** stands among the messages until a save works again. One failure alone is not shown, as another program may hold the file for a moment. **Continue** in the launcher goes on from there. **No time passes while the game is closed.**

- There is one automatic save. **New game** asks before it replaces a game you have not saved yourself.
- **Save** in that question keeps the old game in one of ten places. There is no screen to open those yet. A save there that is damaged or from an earlier version makes way when its place is needed. One from a newer version stays.
- A save from another version does not open, and neither does a damaged one. The launcher says **Needs a newer version**, or **Damaged**, which is also what it says of an earlier version. Such a save stays until you start a new game, whose first save replaces it. There is no copy. If only the last state is damaged, **Continue** goes on from the one before, which stays until the next save is stored. If the save could not be read at all, for example because another program held the file, it stays even then, and the new game cannot save itself.
- After a cheat that changes money or a ship, the game stops saving itself. A flight opened directly in the editor has nothing to save.
- Designs in the yard are saved apart from the game.

The files are in the `Games` folder of Unity's persistent data path. [GameSave](../../Assets/Source/World/Saves/GameSave.cs) lists what is stored.

## Station releases

![A habitat releases spent cells that tumble away and settle behind it](release.webp)

Watch at **1×**. Each station releases its first seven cells in sequence, then sends out fresh batches as space opens up. Each cell takes six simulation seconds to reach the pocket. If Mochi arrives first, it waits for the first cell to settle.

When a station goes offline, cells already in flight keep drifting. The station cancels any releases still queued.

## Flight plan

```mermaid
flowchart TB
    Order["Collect"] --> Scan["Choose a pocket"]
    Refuel["Refuel"] --> Depot["Choose a depot and fly there"]
    Depot --> Refill["Pay and fill the tank"]
    Scan -->|Different radius| Burn["Departure burn"]
    Burn --> Transfer["Half ellipse"]
    Scan -->|Same radius| Phase["One phasing orbit"]
    Phase --> Match["Circularization burn"]
    Transfer --> Match
    Match --> Pickup["Recover cells until the hold is full"]
    Sell["Sell"] --> Buyer["Choose a habitat and fly there"]
    Buyer --> Paid["Unload and receive cash"]
```

Later trips change the ship’s period for one revolution. [OrbitTransfer](../../Assets/Source/World/Dynamics/Orbiting/Components/OrbitTransfer.cs) solves Kepler’s equation during coast and approximates each short burn with a cubic curve matching the position and velocity at both ends.

## Tune [WorldSubScene](../../Assets/Scenes/WorldSubScene.unity)

- **Configuration → Ship Selection** sets the initial ship. The camera, guides and Selection panel follow `ShipSelection.Ship`.
- **Player → Collector** sets the ship name, cargo capacity, pickup interval, burn duration, fuel capacity (0.15 is one standard tank), dry weight in tonnes, battery settings and **Panel Fold Seconds**. Mochi stores 180 energy units, gains two per second while charging and loses one per second in darkness.
- [Habitat](../../Assets/Prefabs/Habitat.prefab) → **Cargo Buyer** sets the berth distance ahead of the station. The price per cell comes from [Economy](../../Assets/Settings/Economy.asset).
- [Sun](../../Assets/Prefabs/Sun.prefab) → **Astronomical Body → Light Range** sets the reach of sunlight (1,400 world units). Planets and moons block the line to the Sun’s center. Their shadow radius is half their world diameter.
- [Fuel Depot](../../Assets/Prefabs/Fuel%20Depot.prefab) sets the berth distance ahead of the station, the time to fill an empty tank (120 simulation seconds) and the price per unit of fuel ($600, and 0 is free).
- **Earth → Body** places nine stations across 72 invisible slots. Each reserves five slots. Production runs every 2–20 seconds, with a cap of 20 cells including those in transit. **Release Spacing** sets the delay between cells and **Drift Seconds** sets their travel time.
- [FlightView](../../Assets/Source/Presentation/FlightView.cs) holds the zoom limits. The near limit follows the size of the ship, the far limit its orbit and the ring of stations.
- [Economy](../../Assets/Settings/Economy.asset) sets the money of a new game, how many ships a player can own, what cells and fuel weigh, the exhaust speed, the weight boosters are rated for and the energy each burn takes. [Modules](../../Assets/Ships/Resources/Modules.asset) sets what each part weighs.
- **GameAssets** supplies the solar relay, fuel depot, habitat and spent cell prefabs.

HUD icons: [Lucide](https://lucide.dev/) 1.94.0 · [License](../../Assets/StreamingAssets/Lucide-LICENSE.txt)

[Documentation](../) · [Run the scene](../Setup/) · [Collection system](../../Assets/Source/World/Garbage/CollectionSystem.cs) · [Orbit guides](../../Assets/Source/Presentation/OrbitGuide.cs)
