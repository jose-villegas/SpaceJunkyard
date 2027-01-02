# Documentation

For everyone who works on the game, people and agents. What it looks like is on the [front page](../README.md).

Ships fly real two-body orbits, and every ship is data: whatever a player can build has to fly, load, sell and save.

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
| **Simulation** | [Source/World](../Assets/Source/World) | Orbits, energy, fuel, debris, orders, money, saves. Knows nothing of the screen |
| **Presentation** | [Source/Presentation](../Assets/Source/Presentation) | Launcher, yard, flight panels, camera, clay meshes, sound. Its [Editor](../Assets/Source/Presentation/Editor) folder imports parts and planets |
| **Data** | [Economy](../Assets/Settings/Economy.asset), [Modules](../Assets/Ships/Resources/Modules.asset), [parts](../Assets/Ships/Resources/Parts), [prefabs](../Assets/Prefabs) | Everything to tune, without code |
| **Scenes** | [Assets/Scenes](../Assets/Scenes) | `Launcher`, then `Shipyard`, then `SampleScene`, which loads `WorldSubScene` with planets and stations |
| **Tests** | [Assets/Editor](../Assets/Editor) | Rules in small ECS worlds, and whole scenes in Play Mode. The big screen tests in `Screens` compile apart, so a change elsewhere is quicker to try |
| **Shared packages** | [manifest.json](../Packages/manifest.json) | Sound, vibration, saving, languages, cheats: `com.sharedkit.*` |

Six assemblies hold these borders, so the simulation cannot name a screen:

| Assembly | Holds | May use |
|---|---|---|
| `SpaceJunkyard` | All outside `Presentation` | none of the others |
| `SpaceJunkyard.Labels` | `Labels`, how labels move | nothing, not even Unity |
| `SpaceJunkyard.Clay` | `Clay`, `Models` | the simulation |
| `SpaceJunkyard.UI` | `UI`, `App` | the simulation, `Labels` |
| `SpaceJunkyard.Presentation` | `Flight`, `Yard`, `Menu`, `Workshop`, `Crowd` | all above |
| `SpaceJunkyard.Presentation.Editor` | `Presentation/Editor` | the game, only in the editor |

Every folder is its namespace, and a screen never uses another screen. [BordersTests](../Assets/Editor/App/BordersTests.cs) checks both.

## One step of the flight

An arrow is an order that the code enforces with `UpdateBefore`, `UpdateAfter` or a system group. The stages also follow each other by these rules.

| Stage | Systems | What happens |
|---|---|---|
| **1. Clock** | `GameInitializer` | Turns the frame's time and the chosen speed into `GameDynamics.DeltaTime`. It is zero in a pause and during a refit |
| **2. Load, money, new ships** | `GameLoadSystem` → `LedgerSystem` → `ShipLaunchSystem` → `ClayShipSystem` | Requests for launches and refits are answered |
| **3. Stations and debris** | `OrbitalPatchInstancingSystem` → `GarbagePatchActivatorSystem` → `GarbageSpawnSystem` | Stations are set up, cells released |
| **4. Movement** | `SolarEnergySystem` → `OrbitingSystem` | Charge first, as it decides whether a ship may leave |
| **5. Orders** | `EngineExhaustSystem` → `CollectionSystem` → `SolarLeafSystem` → `CargoPaymentSystem` | Flames follow the movement. Ships plan, load and refuel, then the wings follow. The ledger runs again, so a sale or a refill is paid in the step the ship asks for it |
| **6. Picture** | `LocalToWorldSystem` → `ShipExtentSystem` → `CameraTrackerSystem` → `ClaySunlightSystem` | Drawn positions come from this step's rules |
| **7. Screen** | `SalvageHudSystem` → `AutoSaveSystem` and `ClayDeliverySystem` | The first two read the finished step. The third puts lighter clay meshes on ships as soon as they are ready |

**What has no order,** and must not be relied on:

- `OrbiterPointUpdateSystem`, which notes the planets that are there and what each one circles, runs before stage 4, but in no order to stage 3.
- `OrbitalPatchViewSystem`, which sets the size of a new patch once, runs anywhere in the simulation after stage 2.
- `AutoSaveSystem` and `ClayDeliverySystem` both come after `SalvageHudSystem`, but in no order to each other.

A change that needs one of these orders has to declare it.

## What every change must respect

| Rule | Reason |
|---|---|
| The result is the same at every speed | At 120×, one step can cover 40 seconds. Work out the whole step, never count frames |
| Only `LedgerSystem` moves money | Every deal has a number, so asking twice pays once, also after loading |
| The screen asks, the simulation decides | `ShipLaunch` and `ShipRefit` carry a `Deal` and get an answer, with a `Refusal` as the reason. An order gets none: the panels ask first, `CollectRequest.Check` about the ship and `PlaceList` about the place, and a `CollectRequest` that does not fit is dropped in silence |
| Stored IDs and numbers keep their meaning | Module IDs, station IDs and enum numbers are in saved games. Add at the end, never rename or reuse. `GameSave` says when its version has to go up. Older saves are not converted. More is told in [Saved games](Salvage/Saves.md#versions) |
| A ship moves only on an order | No system starts a trip by itself, except for [a ship that no longer can fly](Salvage/README.md#orders) |
| No rule assumes Mochi | Designs have up to 128 parts, any shape and any weight |
| It fits a small phone in 19 languages | Panels are tested at that size |

## Where to read what

| To change | Read |
|---|---|
| Anything for the first time: run, build, test | [Setup](Setup/) |
| Stations, orders, orbits, energy, fuel, money | [Orbital salvage](Salvage/) |
| What is seen and touched in flight, the camera | [Flight panels](Salvage/Panels.md) |
| What is kept between games, and when | [Saved games](Salvage/Saves.md) |
| The yard, designs, launch checks, refits | [Shipyard](Shipyard/) |
| Parts: numbers, shapes, where they may stand | [Parts](Shipyard/Parts.md) |
| Hands and view in the yard, the dock | [The bench](Shipyard/Bench.md) |
| The hall around the ship, built from parts | [The yard from parts](Shipyard/Yard.md) |
| Clay meshes and the look of clay | [Clay workshop](Clay/) |
| Sound and vibration | [Sound](Sound/) |
| What is built now, and what comes later | [Roadmap](Design/Roadmap.md) |
| What the game is going to be, and why | [Design](Design/) |

A change that makes a page wrong corrects the page as well.
