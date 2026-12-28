# Parts

![Three views of a booster in hand: on the side of the hull, farther aft, and see-through over the cabin with the sign for a place past the build area](place.webp)

*In hand: two places where the booster may stay, and one past the build area, where it may not.*

Every part has **two halves with one ID:** what it does is a module in the catalogue, what it looks like is a `.part` file.

## The catalogue

[Modules](../../Assets/Ships/Resources/Modules.asset) holds the numbers. Weight is without fuel or cargo.

| Part | Price | Weight | Gives |
|---|---:|---:|---|
| `hull.command` | $0 | 3 t | 180 energy, uses 1 per second in shadow. Every ship has exactly one, in the middle |
| <img src="../../Assets/UI/Parts/drive.booster.png" width="56" alt="Booster"><br>`drive.booster` | $125 | 1 t | A burn of 16 s at 9.6 t |
| <img src="../../Assets/UI/Parts/tank.standard.png" width="56" alt="Fuel tank"><br>`tank.standard` | $150 | 0.4 t | 0.15 fuel, which weighs 2 t |
| <img src="../../Assets/UI/Parts/solar.wing.png" width="56" alt="Solar wing"><br>`solar.wing` | $75 | 0.4 t | 1 energy per second in sunlight. Folds in 8 s |
| <img src="../../Assets/UI/Parts/collector.scoop.png" width="56" alt="Collector"><br>`collector.scoop` | $150 | 0.6 t | A piece every 0.3 s |
| <img src="../../Assets/UI/Parts/hold.standard.png" width="56" alt="Hold"><br>`hold.standard` | $100 | 0.8 t | 24 cells |
| <img src="../../Assets/UI/Parts/hold.large.png" width="56" alt="Large hold"><br>`hold.large` | $250 | 1.4 t | 40 cells |
| <img src="../../Assets/UI/Parts/frame.beam.png" width="56" alt="Beam"><br>`frame.beam` | $50 | 0.3 t | Only reach: it carries parts far from the hull |

**An ID is for ever.** Designs and saved games name their parts by it. One that is renamed or gone keeps them from opening.

## Add a part

1. **Shape:** a file named after the ID in [Resources/Parts](../../Assets/Ships/Resources/Parts), such as `tank.long.part`. Unity bakes it on import and refuses what cannot work, with the reason.
2. **Numbers:** a module with the same ID in the catalogue. `Kind` puts it in a group of the tray's filter.
3. **Name:** `module.<ID>` in each file of [Localization](../../Assets/Localization). Without it the ID is shown.
4. **Paint:** a number in `ClayBrushes.Paint`, and its look in the shader `WorkshopPaint.hlsl`. Without it **the part wears the paint of the tank.**
5. **Picture:** [bake the tray pictures](#tray-pictures).

A build stops if catalogue and part files do not match (`PartBuildCheck`). `PartsMadeOnlyOfDataGoAllTheWay` takes an engine, a tank and a hold that no code knows from the tray into orbit and back to a refit. New code should ask for an ability or a kind, not for an ID.

**What data alone cannot do yet:**

| Wish | What it needs |
|---|---|
| A new ability | A field in `ShipModule`, its rule in `ShipSpecs.Add`, and a system that uses it |
| A new kind in the filter | `PartKind`, added at the end, and a sign in `FilterIcon` |
| A flame that points another way | The import takes only one that leaves along x, at a place above zero |
| Something that moves, like panels | A rig. Only `solar.wing` has one, and the check for room knows only its measures |

**Limits of a file:** 8 KB, 8 shapes, 24 stamps, and no clay farther than 1.45 from the middle, or 2.7 for the hull, which never moves. `PartDefinition` explains every field. Sizes are full sizes in yard units, x along the part and y up.

Select a `.part` file to see it alone and on a bare hull, with how deep it sits. **SpaceJunkyard > Draw part sheet** draws all parts into `Temp/PartSheet.png`, which is only for looking and not committed.

## How a part stands

These fields say how a part meets the clay:

| Field | Meaning |
|---|---|
| `Pivot` | Lies level with the clay, so whatever is below it sinks in |
| `Ends` | Places along x where a long part can touch instead |
| `Out`, `Front` | The way away from the ship, and the way to its nose |
| `Rig` | What moves on the clay, and how far out it is hung up |

**What holds:**

- **Attached means one thing.** Launch, picking up and tapping all ask `ShipAttachment` which pieces reach the hull. A seam is soft only if both sides are. Soft clay holds across a small gap, hard clay has to touch.
- **A new place needs more.** The part has to sit at least 0.03 deep, and at most 65 % of the thinner of the two pieces, so that neither swallows the other (`Seat`). An engine must not burn into the clay.
- **In hand,** a part follows the finger at the depth and turn it had (`HandSeat`). One that was loose keeps only its turn and goes in as deep as a new one. The same finger on the same way always leads to the same place, so nothing flickers.
- **A place that breaks the rules** is corrected if one that keeps them is less than 0.3 away (`SeatSearch`). The drag itself has no such limit.
- **Where there is none,** the part comes off the ship, and `PlaceSign` tells which rule it breaks. Let go there, it goes back and leaves no undo step.

**Not covered yet:**

- Arrows and rings do not keep to the depths, and launch does not check them.
- **Remove** leaves loose whatever hung on the part.
- A wing that hangs on the part in hand is not fully checked before launch.

Launch refuses loose parts and blocked wings in every case.

### Solar wings

A wing stands straight out with its folded panels on top. Only its foot is clay.

| What needs room | Measure |
|---|---|
| The mast, and the bar across it | 0.18 around their middle line |
| The panels, however they roll | A drum 1.15 around the line of the mast and 3.45 long |
| Two wings side by side | 2.3 between their masts |
| Two that are turned alike, so they roll alike | 1.6 side by side, up to 1.75 at different heights |

`WingClearance` checks this for launch. `PanelSpace` asks the same check while a part is dragged and shows the space around the panels. It turns coral once they would hit, and stripes mark the clay in the way.

### A tapped part

`SpotSearch` takes the first place that keeps the rules, with its middle at least 0.5 from that of every other part except the hull:

1. Where Mochi carries the same part, or another of its kind.
2. A short list of spots. It begins behind the cabin, where a part is in sight and makes up for the weight of the tank under Mochi. A long part prefers a spot that needs a correction of less than 0.1, and otherwise takes the first one it fits near.
3. A grid over the hull.

Room for the wings counts only while every wing on the ship has it. If one is blocked already, a tap does not look at it.

**Tests:** `SeatTests`, `HandSeatTests`, `FootingTests` and `SpotSearchTests` for places, `PanelSpaceTests` and `ShipLaunchTests` for wings, `PartDefinitionTests` and `PartTableTests` for the files.

## Tray pictures

The pictures in [Assets/UI/Parts](../../Assets/UI/Parts) are baked in the editor, never rendered in the game. `PartThumbnailBake` photographs each module with the yard's own clay, material, light and camera angle, at 256 by 256 pixels, always at the PC quality level. Under it lies a soft contact shadow, set for all parts alike in `ThumbnailStudio`.

Each picture stores a hash of all it is made of: mesh, paint, material, shaders, light, camera, render settings, shadow and framing. Change any of these and the pictures are stale, and `PartThumbnailTests` fails.

To rebake, use **SpaceJunkyard > Bake part thumbnails** in the editor, or with the editor closed. `$unity` is the `Unity.exe` of the version in [ProjectVersion.txt](../../ProjectSettings/ProjectVersion.txt):

```powershell
& $unity -batchmode -quit -projectPath . -executeMethod SpaceJunkyard.Presentation.Editor.PartThumbnailBake.Bake
```

Commit the PNG files and [PartThumbnails](../../Assets/UI/Resources/PartThumbnails.asset) together.

[Shipyard](README.md) · [The bench](Bench.md) · [Clay workshop](../Clay/) · [Documentation](../)
