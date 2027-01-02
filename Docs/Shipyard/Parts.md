# Parts

![Three views of the yard: a large hold follows the finger over the cabin, waits behind it while the finger has gone on, and a collector floats see-through beside the ship](place.webp)

*The pale dot is the finger. The hold follows it, and waits before it would get too deep. The collector was let go in the air, stays there and is see-through.*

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

Select a `.part` file to see it alone and on a bare hull, with how deep it sits and how much of it is hidden. **SpaceJunkyard > Draw part sheet** draws all parts into `Temp/PartSheet.png`, which is only for looking and not committed.

## How a part stands

These fields say how a part meets the clay:

| Field | Meaning |
|---|---|
| `Pivot` | Lies level with the clay, so whatever is below it sinks in |
| `Ends` | Places along x where a long part can touch instead |
| `Out`, `Front` | The way away from the ship, and the way to its nose |
| `Rig` | What moves on the clay, and how far out it is hung up |

**What holds:**

- **Attached means one thing** for launch, picking up, tapping and what the yard shows see-through. All ask `ShipAttachment` which pieces reach the hull. A seam is soft only if both sides are. Soft clay holds across a small gap, hard clay has to touch.
- **A new place needs more.** The part has to sit at least 0.03 deep, and at least a third of its clay stays in sight, also of a part that it goes over (`Seat`). An engine must not burn into the clay.
- **How much is hidden** is counted at 256 points spread evenly through the clay of a part (`ClayMass`). So it is the same rule however a part lies, and right to within 3 %. Panels do not count, only the ball that a wing stands on. What the rest of the ship hides of itself is counted once, as a part is picked up (`HandSeat.Cover`). While it moves, only the parts that it could really hide too much of are counted again.
- **A part turns about the centre of mass of its clay.** One end goes in as the other comes out, so it hardly gets deeper. The import works that point out from the shapes and their cuts, and no file names it. It is a wing's ball, so a wing never leaves its place.
- **A turn has 5 points more room** than a move, or a part that was pushed in to the limit could not turn at all: it is hidden up to 3 points more or less then. It is not pulled out again afterwards, and a move after it hides no more than there is already. So however often a part is turned and pushed, more than a quarter stays in sight. This room is for the part that was turned. A copy that it is given keeps to the limit of a move, so a mirror image that would be just as deep is refused.
- **A turn can take a part off the clay,** if only its end was in there, such as a beam that stands out. It is see-through then, like any other in the air, with what hangs on it.
- **In hand,** a part follows the finger at the depth and turn it had (`HandSeat`). One that was loose keeps only its turn and goes in as deep as a new one. The same finger on the same way always leads to the same place, so nothing flickers.
- **A place that breaks the rules** is corrected if one that keeps them is less than 0.3 away (`SeatSearch`). The drag itself has no such limit.
- **Too deep with no such place near,** or on an engine's own flame, a part waits where it last fitted in this stroke, and the search goes on under the finger (`HandStay`). Clay beside the finger can stop a part in the air too. Handles, keys and the wheel stop at the last place that fits.
- **The phone answers once** with a dull thud, and again only after the part was free for 24 points (`HandStop`).
- **In the air a part stays** wherever it is let go, off the clay of the ship and see-through (`StrayClay`). So does all that hangs only on it. Arrows, rings, keys and the wheel can leave a part there too. The design can be saved, but launch and refit refuse it as **Not attached**.
- **A heap off the ship** moves as one with the part that comes first in the design. Any other part of it takes along only what hangs on it.
- **At the edge of the build area** every part stops.
- **A new part that was too deep all the way** goes back to the tray when it is let go.
- **Too deep is a matter for the hand alone.** Launch does not ask, as the first Mochi had its tank deeper than allowed, and ships like it still fly. A handle may turn such a part and move it farther out. A move hides no more of it than when it was taken, but each stroke of a ring can hide up to 2 points more, so that it does not get stuck.

**Not covered yet:**

- A ring keeps the last angle that it was given before the clay, so a quick pull can stop a few degrees early.
- A wing that hangs on the part in hand is not fully checked before launch.

Launch refuses loose parts and blocked wings in every case.

### Copies on the clay

`Symmetry` in `HandCopies.cs` says where each copy goes when the first one moves. `YardHand` carries one of them, with what hangs on it.

- **Two are a mirror image** across the ship, exact in place and turn. **Three or more stand in a ring** around a line through the middle of the clay (`FoldLine`). It is worked out once from hull, cabin and fin, so no part that is added moves it. Each one in a ring finds its own depth as it is placed. Picked up again it keeps the place and turn that it had beside the first one, on the clay and in the air, and finds a new depth only where it would not fit. Brought back to the clay from the air, each one finds its place anew.
- **Steps** (`Symmetry.Step`) hold a part on hull, cabin and fin. On another part it is free, and also where the next step is more than 0.25 away along the clay, as on the sides of the fin.
- **All wait together.** Where one copy would be too deep, all stay at the last place where every one of them fitted. Handles stop all of them at the last place where each one fits.
- **Each is judged by itself** whether it holds. One that does not is see-through, and the others are not.
- **Dragged through the air copies may go through each other,** but not through the ship. Lifted off the middle they are all in one place, and could not leave it otherwise. Handles do stop them.
- **The middle** draws a single part from 0.12 away.
- **Where a finger picks a part up** is one more place to rest (`HandSeat.TakeUp`). A step or the middle takes the part only where that is nearer to the finger. So nothing on the clay moves before the finger does, except what an old design has too deep in the clay: that comes out at once if there is a place for it less than 0.3 away, and waits otherwise.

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

On a ship with engines, a place where it has a balanced push comes before all others, or a hold swapped for a larger one could ground it. `PushKeeper` checks this with a quick look, as the full search for the best direction takes too long for a tap. Engines may lean in this look only if the ship already needs that to fly. If the ship tips everywhere, or at all of the first 200 places, also on the closer look, balance does not count and the part goes where the other rules put it. An engine is not checked, since it changes the push itself.

A tap on a crowded ship may look at over 400 places, so each gets only a quick try first: it is given up at once if three parts would be too deep there, and after three corrections otherwise. Only if that finds nothing, or nothing where the ship keeps its balance, each place gets the full twelve corrections, as a part in hand does. Balance is given up last. So a tap never says that there is no room where the full search would find some.

`SpotTask` does this on the workers, while the game goes on. Each takes the next place in line, and the first good place in the order above wins. If the tap is still waiting after 0.2 s, moving dots show on its card, even while a held part pauses placement. A changed ship is searched again.

- A second tap waits its turn and searches the ship after the first tap is resolved. A new tap clears any deferred Save or Launch.
- Undo takes back the newest waiting tap first. Each placed part or set of copies is a normal Undo step.
- Another count for the next part affects future taps. A waiting tap keeps the copy count it had when pressed.
- Leaving the yard, resetting or switching designs discards waiting taps and any deferred Save or Launch. Jobs release their memory after they finish and cannot change the ship.

Save and Launch wait for the parts. An edit or a question cancels either pending action; placing parts that were already queued does not. If one has no room, the deferred Launch is cancelled.

**Tests:** `ClayMassTests`, `SeatTests`, `HandSeatTests`, `HandStayTests`, `FootingTests`, `FoldLineTests`, `SpotSearchTests` and `SpotTaskTests` for places and copies, `ShipyardTapTests.cs` for waiting taps, `PanelSpaceTests` and `ShipLaunchTests` for wings, `PartDefinitionTests` and `PartTableTests` for the files.

## Tray pictures

The pictures in [Assets/UI/Parts](../../Assets/UI/Parts) are baked in the editor, never rendered in the game. `PartThumbnailBake` photographs each module with the yard's own clay, material, light and camera angle, at 256 by 256 pixels, always at the PC quality level. Under it lies a soft contact shadow, set for all parts alike in `ThumbnailStudio`.

Each picture stores a hash of all it is made of: mesh, paint, material, shaders, light, camera, render settings, shadow and framing. Change any of these and the pictures are stale, and `PartThumbnailTests` fails.

To rebake, use **SpaceJunkyard > Bake part thumbnails** in the editor, or with the editor closed. `$unity` is the `Unity.exe` of the version in [ProjectVersion.txt](../../ProjectSettings/ProjectVersion.txt):

```powershell
& $unity -batchmode -quit -projectPath . -executeMethod SpaceJunkyard.Presentation.Editor.PartThumbnailBake.Bake
```

Commit the PNG files and [PartThumbnails](../../Assets/UI/Resources/PartThumbnails.asset) together.

[Shipyard](README.md) · [The bench](Bench.md) · [Clay workshop](../Clay/) · [Documentation](../)
