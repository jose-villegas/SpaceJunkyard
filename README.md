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

An arrow is an order that the code enforces with `UpdateBefore`, `UpdateAfter` or a system group. The stages also follow each other by these rules.

| Stage | Systems | What happens |
|---|---|---|
| **1. Clock** | `GameInitializer` | Turns the frame's time and the chosen speed into `GameDynamics.DeltaTime`. It is zero in a pause and during a refit |
| **2. Load, money, new ships** | `GameLoadSystem` → `LedgerSystem` → `ShipLaunchSystem` → `ClayShipSystem` | Requests for launches and refits are answered |
| **3. Stations and debris** | `OrbitalPatchInstancingSystem` → `GarbagePatchActivatorSystem` → `GarbageSpawnSystem` | Stations are set up, cells released |
| **4. Movement** | `SolarEnergySystem` → `OrbitingSystem` | Charge first, as it decides whether a ship may leave |
| **5. Orders** | `CollectionSystem` → `CargoPaymentSystem` | Ships plan, load and refuel. The ledger runs again, so a sale is paid in the same step |
| **6. Picture** | `LocalToWorldSystem` → light, camera, size of the ship | Drawn positions come from this step's rules |
| **7. Screen** | `SalvageHudSystem`, `AutoSaveSystem`, `ClayDeliverySystem` | The first two read the finished step. The third puts lighter clay meshes on ships as soon as they are ready |

**What has no order,** and must not be relied on:

- `EngineExhaustSystem` runs after `OrbitingSystem` and before `LocalToWorldSystem`, but before or after the orders of stage 5. `SolarLeafSystem` runs after both.
- `OrbiterPointUpdateSystem`, which notes the planets that are there and what each one circles, runs before stage 4, but in no order to stage 3.
- `OrbitalPatchViewSystem`, which sets the size of a new patch once, runs anywhere in the simulation after stage 2.
- Light (`ClaySunlightSystem`), camera (`CameraTrackerSystem`) and `ShipExtentSystem` only come after `LocalToWorldSystem`.
- The three systems of stage 7 have no order among themselves.

A change that needs one of these orders has to declare it.

## What every change must respect

| Rule | Reason |
|---|---|
| The result is the same at every speed | At 120×, one step can cover 40 seconds. Work out the whole step, never count frames |
| Only `LedgerSystem` moves money | Every deal has a number, so asking twice pays once, also after loading |
| The screen asks, the simulation decides | `ShipLaunch` and `ShipRefit` carry a `Deal` and get an answer, with a `Refusal` as the reason. An order gets none: the panels ask `CollectRequest.Check` first, through `SalvageHudSystem.TryOrderBlock`, and a `CollectRequest` that does not fit is dropped in silence |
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
