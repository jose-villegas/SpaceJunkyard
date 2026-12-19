# Orbital salvage

![Mochi approaching the amber rendezvous diamond on a dashed cyan transfer ellipse](approach.webp)

**Dashed cyan** follows the selected ship’s orbit. The arrow shows its heading. **Solid amber** traces the target orbit. The diamond marks where the ship and debris will meet.

<img src="orbit.webp" width="49%" alt="Mochi in low Earth orbit before the order">
<img src="transfer.webp" width="49%" alt="After the burn, the cyan orbit stretches toward the outer ring">

Tap **Collect**. Mochi picks the first nonempty pocket it can reach, waits for the right angle, then burns into the transfer ellipse.

![The amber guide disappears as Mochi matches the pocket and earns the first ten dollars](pickup.webp)

One order covers the cells present on arrival. Each pays **$10**. Cash lasts for the session.

## Flight plan

```mermaid
flowchart LR
    Order["Collect"] --> Scan["Find a pocket"]
    Scan -->|Different radius| Burn["Wait for burn"]
    Burn --> Transfer["Half ellipse"]
    Scan -->|Same radius| Phase["One phasing orbit"]
    Phase --> Match["Match period"]
    Transfer --> Match
    Match --> Pickup["Recover cells"]
```

The first trip raises the orbital radius from **26 to 44**. Later trips change the ship’s period for one revolution. [OrbitTransfer](../../Assets/Source/World/Dynamics/Orbiting/Components/OrbitTransfer.cs) solves Kepler’s equation with instantaneous burns in a common plane. All orbits share the fastest active maneuver speed (normally **120×**). Production and pickups stay at gameplay speed.

## Tune [WorldSubScene](../../Assets/Scenes/WorldSubScene.unity)

- **Configuration → Ship Selection** sets the initial ship. The camera, guides, balance and command button follow `ShipSelection.Ship`. Clearing selection hides the guides. Existing orders continue.
- **Player → Collector** sets the price, pickup interval and maneuver speed.
- **Earth → Body** places nine stations across 72 invisible slots. Each reserves five slots and starts with seven trailing cells. Pockets refill every 2–20 seconds up to 20 cells.
- **GameAssets** supplies the solar relay, fuel depot, habitat and spent cell prefabs.

[Showcase](../../README.md) · [Run the scene](../Setup/) · [Collection system](../../Assets/Source/World/Garbage/CollectionSystem.cs) · [Orbit guides](../../Assets/Source/Presentation/OrbitGuide.cs)
