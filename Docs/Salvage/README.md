# Orbital salvage

![Mochi firing its engines as the dashed cyan orbit grows toward the amber ring](departure.webp)

Tap **Collect**. Mochi compares the time to match each nonempty pocket, including the launch wait and both burns. **Fastest arrival** counts down in simulation minutes and seconds. The choice prioritizes arrival time over distance, fuel use or payout.

The **amber dot** tracks the chosen pocket. The **diamond** marks the rendezvous. The map shows the orbit Mochi would follow if its engines stopped now (**dashed cyan**) and the target orbit (**solid amber**).

<img src="orbit.webp" width="49%" alt="Mochi in low Earth orbit before the order">
<img src="transfer.webp" width="49%" alt="After the burn, the cyan orbit stretches toward the outer ring">

**Burn 1 · Raise apogee.** The farthest point (apogee) rises from 26 to 44. The closest point (perigee) stays at 26. Mochi coasts halfway around the ellipse.

<img src="approach.webp" width="49%" alt="Mochi approaching the amber rendezvous diamond">
<img src="circularization.webp" width="49%" alt="The second burn raises perigee toward the station orbit">

**Burn 2 · Circularize.** At apogee Mochi is moving too slowly to stay on the ring. A second prograde burn raises perigee to 44 and matches the pocket’s speed and period.

![The amber guide disappears as Mochi matches the pocket and earns the first ten dollars](pickup.webp)

One order covers the cells present when the orbits match. Each pays **$10**. Cash lasts for the session.

Use **1×** to watch the burns. **10×**, **30×** and **120×** advance the whole simulation, including production and pickup. The countdown uses simulation seconds. Only the speed buttons change the rate.

## Flight plan

```mermaid
flowchart LR
    Order["Collect"] --> Scan["Find a pocket"]
    Scan -->|Different radius| Burn["Departure burn"]
    Burn --> Transfer["Half ellipse"]
    Scan -->|Same radius| Phase["One phasing orbit"]
    Phase --> Match["Circularization burn"]
    Transfer --> Match
    Match --> Pickup["Recover cells"]
```

Later trips change the ship’s period for one revolution. [OrbitTransfer](../../Assets/Source/World/Dynamics/Orbiting/Components/OrbitTransfer.cs) solves Kepler’s equation during coast and approximates each short burn with a cubic curve matching the position and velocity at both ends.

## Tune [WorldSubScene](../../Assets/Scenes/WorldSubScene.unity)

- **Configuration → Ship Selection** sets the initial ship. The camera, guides, balance and command button follow `ShipSelection.Ship`. Clearing selection hides the guides. Existing orders continue.
- **Player → Collector** sets the price, pickup interval and burn duration in simulation seconds.
- **Earth → Body** places nine stations across 72 invisible slots. Each reserves five slots and starts with seven trailing cells. Pockets refill every 2–20 seconds up to 20 cells.
- **GameAssets** supplies the solar relay, fuel depot, habitat and spent cell prefabs.

[Showcase](../../README.md) · [Run the scene](../Setup/) · [Collection system](../../Assets/Source/World/Garbage/CollectionSystem.cs) · [Orbit guides](../../Assets/Source/Presentation/OrbitGuide.cs)
