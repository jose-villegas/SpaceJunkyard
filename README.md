# Space Junkyard

![Mochi, a hand-pressed clay salvage ship with a yellow cockpit and teal boosters](Docs/Clay/mochi.webp)

A Unity game about clearing debris in Earth orbit. The player presses ships together from clay parts, sends them to collect spent cells and sells those at habitats. Ships fly real two-body orbits, and every ship is data: whatever a player can build has to fly, load, sell and save.

<img src="Docs/Salvage/orbit.webp" width="49%" alt="Mochi orbiting Earth between a solar relay and a habitat">
<img src="Docs/Salvage/transfer.webp" width="49%" alt="Mochi following a dashed transfer ellipse toward the solid amber station orbit">

## How the parts hang together

```mermaid
flowchart TB
    Data["Data<br/>scenes, prefabs, assets"] --> Sim["Simulation<br/>ECS systems"]
    Sim -->|"state, read only"| View["Presentation<br/>panels, camera, clay, sound"]
    View -->|"requests"| Sim
    Sim <-->|"snapshot"| Saves["Saved games"]
```

| Part | Where | Job |
|---|---|---|
| **Simulation** | [Source/World](Assets/Source/World) | Orbits, energy, fuel, debris, orders, money, saves. Knows nothing of the screen |
| **Presentation** | [Source/Presentation](Assets/Source/Presentation) | Launcher, yard, flight panels, camera, clay meshes, sound. Its [Editor](Assets/Source/Presentation/Editor) folder imports parts and planets |
| **Data** | [Economy](Assets/Settings/Economy.asset), [Modules](Assets/Ships/Resources/Modules.asset), [parts](Assets/Ships/Resources/Parts), [prefabs](Assets/Prefabs) | Everything to tune, without code |
| **Scenes** | [Assets/Scenes](Assets/Scenes) | `Launcher`, then `Shipyard`, then `SampleScene`, which loads `WorldSubScene` with planets and stations |
| **Tests** | [Assets/Editor](Assets/Editor) | Rules in small ECS worlds, and whole scenes in Play Mode |
| **Shared packages** | [manifest.json](Packages/manifest.json) | Sound, vibration, saving, languages, cheats: `com.sharedkit.*` |

There are no assembly definitions, so only review keeps the simulation free of the presentation.

## One step of the flight

1. **Clock.** `GameInitializer` turns the frame's time and the chosen speed into `GameDynamics.DeltaTime`. It is zero in a pause and during a refit.
2. **Load, money, new ships.** `GameLoadSystem`, `LedgerSystem`, `ShipLaunchSystem`, `ClayShipSystem`.
3. **Stations and debris.** `OrbitalPatchInstancingSystem`, `GarbagePatchActivatorSystem`, `GarbageSpawnSystem`.
4. **Movement.** `SolarEnergySystem`, then `OrbitingSystem`.
5. **Orders.** `CollectionSystem` plans, loads and refuels. `CargoPaymentSystem` then runs the ledger again, so a sale is paid in the same step.
6. **Picture.** Flames, solar panels, `LocalToWorldSystem`, light, camera.
7. **Screen.** `SalvageHudSystem` reads the state for the panels, `AutoSaveSystem` saves.

Steps 4 and 5 run inside `TransformSystemGroup`, before `LocalToWorldSystem`, so the picture never lags a step behind the rules.

## What every change must respect

| Rule | Reason |
|---|---|
| The result is the same at every speed | At 120×, one step can cover 40 seconds. Work out the whole step, never count frames |
| Only `LedgerSystem` moves money | Every deal has a number, so asking twice pays once, also after loading |
| The screen asks, the simulation decides | `CollectRequest`, `ShipLaunch` and `ShipRefit` can be refused, with a reason |
| Saves outlive versions | Module IDs, station IDs and enum numbers are stored. Add at the end, never rename or reuse. `GameSave` says when its version has to go up |
| No rule assumes Mochi | Designs have up to 128 parts, any shape and any weight |
| It fits a small phone in 19 languages | Panels are tested at that size |

## Where to read what

| To change | Read |
|---|---|
| Anything for the first time: run, build, test | [Setup](Docs/Setup/) |
| Orbits, orders, energy, fuel, stations, saves | [Orbital salvage](Docs/Salvage/) |
| Parts, blueprints, the yard, clay meshes | [Clay workshop](Docs/Clay/) |
| Sound and vibration | [Sound](Docs/Sound/) |
| What the game is going to be, and why | [Design](Docs/Design/) |

A change that makes a page wrong corrects the page as well.
