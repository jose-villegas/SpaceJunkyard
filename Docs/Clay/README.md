# Clay workshop

![Three overhead views: a booster fused to the hull, pulled free and pressed back farther forward](assembly.webp)

Every ship is one surface of clay, worked out from its parts. The same code makes it in the yard and in orbit, and for any design a player can build.

```mermaid
flowchart TB
    Design["Blueprint<br/>parts, places, joins"] --> Field["Distance field<br/>ShipClay, ClayField"]
    Field --> Bricks["Bricks of samples<br/>ClayBricks"]
    Bricks --> Whole["Whole surface<br/>while editing"]
    Bricks --> Light["Lighter mesh<br/>ClayReduction"]
    Light --> Ship["Ship in flight<br/>ClayShipSystem"]
```

| Step | What it does | Limit or reason |
|---|---|---|
| **Field** | Gives the distance to the clay at any point. Soft parts melt into each other, hard ones keep a seam | What a part looks like comes from its `.part` file, through `PartTable` |
| **Bricks** | Hold samples every 0.05 units, 8 × 8 × 8 to a brick. An edit works out only the bricks it reaches | Dragging a part of a full ship must not touch the rest |
| **Whole surface** | Surface Nets makes a mesh in each brick, uploaded in groups | Shown while parts move |
| **Lighter mesh** | Merges vertices once an edit is done. Only a nudge with a key waits 0.2 seconds, as the next may follow | See [the budget](#how-heavy-the-clay-may-be) |
| **Ship** | Gets the finished mesh, or the lighter one as soon as it is ready | A launch never waits for it |

**What a change must respect:**

- **The same design gives the same mesh, byte for byte,** whatever edits led to it. `ClayGoldenTests` compares stored hashes; record them again only when clay is meant to look different.
- **Sampling, meshing and merging run in Burst jobs** without managed memory. `ClaySurface` schedules them and uploads the result.
- **Wings and flames are not clay.** They move, so they have their own models.

**Two scenes to look at it alone.** [ClayWorkshop](../../Assets/Scenes/ClayWorkshop.unity) lets parts be pulled off and pressed on, with **Blend** to compare soft and hard joins: **1** and **2** add a booster or tank, a right-click removes one, **T** changes the view, **R** resets, **H** hides the controls. It holds fifteen movable parts and saves nothing. [ClayStudy](#the-hand-pressed-look) shows material and light.

## Build a first ship

**Play** in the launcher opens the [Shipyard](../../Assets/Scenes/Shipyard.unity). Start with a command hull, its battery and radio, and $1,000. Drag parts from the tray, or tap one to fit it where Mochi carries it. **Open** lists Mochi, the $800 reference, before your own design.

**Parts and figures**

- A card shows the part, the one thing it adds and its price. The **filter** above the cards shows one kind of part; choose the same kind again to see all. A long press only names a part.
- The design panel shows cost and funds left, cargo and collection time, flights per tank, weight and burn time, energy and sunlight charge. Flights, weight and burn time count with full tanks and a full hold. **< 1** flight means that the ship has to refuel on its first trip.
- The **Beam** costs $50 and adds nothing but reach: it carries parts far from the hull.

**Work on a part**

| Tool | What it does |
|---|---|
| **Place** | Drags the part across the bench, or up, down and sideways when you look from the side |
| **Offset** | Three arrows slide it along the ship, across it, or up and down |
| **Turn** | Three rings turn it around the same axes. Only the near half of a ring can be taken |
| **Soft joins** | Melts it into its neighbours or keeps it crisp. A seam is soft only if both sides are, so a hard part needs real contact to hold |
| **Remove** | Takes it off, as does dragging it back to the tray |

- A part takes along what hangs on it: everything that would no longer reach the hull without it.
- Arrows and rings rest lightly on every quarter unit and every 15°. Everything in between is possible too.
- **Undo** is free. **Reset** asks first, and Undo brings the design back.
- When a part gets in the way of the solar panels, the space they need shows around it. It turns coral once they would hit, and stripes mark the clay in the way.

**Look around**

- Drag empty space to turn the ship, also to its underside. Pinch or scroll to zoom. Move two fingers together, or drag with the right or middle mouse button, to pan. Two fingers do only one of the two until you lift one.
- Double-tap empty space or press **Home** to get the first view back.
- On a small phone the tray and the design panel fold away, one at a time when both do not fit.
- Desktop also has **Delete**, **Ctrl+Z**, the wheel to lift what you hold, and the arrow keys with **Page Up** and **Page Down** for every arrow and ring.

The remaining $200 covers one $150 upgrade: a second tank for six flights with a full hold instead of three, or the large hold for 40 cells instead of 24, which leaves two.

**Save** keeps one design on the device, also an unfinished or too expensive one. If the last one cannot be read, Save keeps that file as a copy. **Open** lists such copies too, says why one does not open, and lets you delete them.

**Launch** pays for the ship and flies it in low Earth orbit. The funds left over go with it. The button is green when the ship can fly. Dots mean that the check is still running. Otherwise it is grey, with a sign for a mistake, for something missing, or for the money that is short. The design panel says why. A design stays on the bench until:

- it has a booster, fuel tank, solar wings, collector and hold, all within budget
- its engines can push it forward without turning it, with tanks and hold full or empty. The yard sets how hard each one pushes, and the burn time follows from that
- every part touches the hull or another attached part
- the solar panels have room to unfold and roll, which is a drum 1.15 around the line of each arm; two sets side by side need 2.3 between them. Sets that are turned alike also roll alike and need less: 1.6 side by side, up to 1.75 at different heights
- a full tank takes it to every pocket with enough left for the way on to a depot, and from every depot to a habitat with a full hold and to a next pocket, again with enough left for a depot

## Refit at a habitat

After a sale, tap **Rebuild** while the ship waits in the habitat's berth. The yard opens with the ship as it flies, and the simulation stops until you leave.

- You pay only the difference. Parts you replace count towards the price, but removing them never returns cash. Moving parts and changing joins is free.
- Cost becomes the refit cost. Cargo and flights show the old value, an arrow, then the new one.
- Each visit pays for one design. **Cancel** changes nothing. **Reset** goes back to the ship that arrived.
- The tank keeps its fill level and the battery its charge. The ship needs enough fuel to reach a depot with the cargo aboard.

A ship with 128 parts has no room left, so take one off first. The Mochi in a directly opened SampleScene has no blueprint and cannot be refitted.

## The dock

The ship floats over a platform in an open dock. The dock is one picture with the light of its lamps in it, so it only fits one way of looking: 29 degrees from above and 31.8 around, which is how the yard opens. Only the ship turns. [YardDock](../../Assets/Source/Presentation/YardDock.cs) does the rest:

- **Height:** the dock sinks as far as the lowest part needs at this tilt, whichever way the ship is turned, and leaves 0.35 units free. Turning alone never moves it. While a part is held it stands still, then settles within 0.4 seconds.
- **Shadow:** when the ship moves or changes, it is drawn once as the lamp sees it. From that, a small picture of 256 by 256 pixels gets the soft shadow on the platform's flat top. At rest nothing is drawn again.
- **Cost:** [DockQuality](../../Assets/Source/Presentation/DockQuality.cs) is the only place that sets it. The cheapest step draws a soft spot instead of the ship's shadow and loads the picture at half its width and height.

To swap the dock, replace two pictures that share one view of 32 by 14.4 units, with the platform's top at a height of -2.78:

- [Dock.png](../../Assets/Art/Clay/Dock.png) holds half the square root of the light. The light is already multiplied by how much the dock covers of the sky, which is the alpha. The light runs out towards the edges, because the view can show more than the picture.
- [Dock lamp.png](<../../Assets/Art/Clay/Dock lamp.png>) holds how much of that light comes from the lamp that throws the shadow.

Both are data, not colours, so they are imported without sRGB. Their sides are powers of two, or Unity leaves pictures with mip levels uncompressed on the desktop.

## One design for the yard and flight

A ship blueprint stores a name, how far soft clay flows, and up to 128 modules, each with an ID, position, rotation and join. Its clay, price and flight capabilities are derived from those modules. Swapping `hold.standard` for `hold.large` makes the stern bigger and raises cargo from 24 to 40 cells.

- [Mochi.json](../../Assets/Ships/Mochi.json) is the reference design. It flies like the Mochi in SampleScene, which keeps its own authored model and settings.
- Version 2 gave each part its own join. Version 1 had one for the whole ship: a `Blend` of 0 makes every part hard, anything else soft. Those files still open and look the same. Older builds refuse version 2.
- Part centers stay within 5.6 fore and aft, 5.5 to either side and 2 above or below the hull. Builds that stopped at eight parts and 0.75, or at 2.8 and 2.75, refuse a bigger ship and leave its file alone.
- A ship that reaches farther than 1.5 flight units from its centre, wings aside, waits that much farther ahead of a station's berth. Mochi and every design that fits the old area keep the usual berth, give or take 0.13 for parts at its very corners.
- [Modules](../../Assets/Ships/Resources/Modules.asset) holds prices, weights and capabilities. Saved designs and saved games refer to module IDs, so add new ones and never rename or remove them.
- Each module has a `.part` file in [Resources/Parts](../../Assets/Ships/Resources/Parts), named after its ID. It says what the part is made of, and Unity bakes it on import. After adding one, bake the tray pictures.

### Tray pictures

The pictures in [Assets/UI/Parts](../../Assets/UI/Parts) are baked in the editor, never rendered in the game. [PartThumbnailBake](../../Assets/Source/Presentation/Editor/PartThumbnailBake.cs) photographs each module with the yard's own clay, material, light and camera angle, at 256 by 256 pixels, always at the PC quality level. Under it lies a soft contact shadow, set for all parts alike in `ThumbnailStudio`.

Each picture stores a hash of all it is made of: mesh, paint, material, shaders, light, camera, render settings, shadow and framing. Change any of these and the pictures are stale.

`PartThumbnailTests` fails when a picture is stale. To rebake, use **SpaceJunkyard > Bake part thumbnails** in the editor, or with the editor closed. `$unity` is the `Unity.exe` of the version in [ProjectVersion.txt](../../ProjectSettings/ProjectVersion.txt):

```powershell
& $unity -batchmode -quit -projectPath . -executeMethod SpaceJunkyard.Presentation.Editor.PartThumbnailBake.Bake
```

Commit the PNG files and [PartThumbnails](../../Assets/UI/Resources/PartThumbnails.asset) together.

**Launch** hands the blueprint and its clay to SampleScene. Opened directly, SampleScene flies the authored Mochi. The workshop does not load blueprints.

## How heavy the clay may be

While a part is held, the yard shows every Surface Nets cell. Once it is let go, [ClayReduction](../../Assets/Source/Presentation/ClayReduction.cs) merges vertices. A launch doesn't wait for that: the ship gets its lighter mesh on the way.

- **How far the surface moves** (measured by `ClayMeshTests`): at most 0.021 units, and under 0.011 for 99 points in 100. At 1600×900 that is at most 3 pixels in the closest yard view and a tenth of a pixel in the usual flight view.
- **Over budget**, the merging is loosened step by step, and the surface may move up to 0.16 units with dozens of large holds. If that isn't enough, the ship keeps the rest.
- **What stays:** creases, melts, paint borders and the outer bounds keep their vertices.
- **Grooves** in the bands of a hold are only light, drawn by [ClayGroove](../../Assets/Art/Clay/ClayGroove.hlsl), so they cost no vertices.
- **Memory:** a vertex takes 12 bytes, and with its share of the indices about 24.

| Ship in flight | Budget | Before | Now |
| --- | ---: | ---: | ---: |
| Starter (Mochi) | 4,000 | 28,058 | 2,383 |
| Full, 16 parts | 10,000 | 52,500 | 6,607 |
| Parts in the far corners | 16,000 | 110,398 | 7,228 |

Cost follows detail, not size: a ball twice as wide needs about twice the vertices, not four times. The same design always gives the same mesh in the yard and in orbit. Run `ClayMeshTests` in edit mode to check the budgets.

## Controls of clay

Panels, buttons and bars are clay too. A raised button can be pressed, one pushed in is on, and a flat grey one cannot be used now.

A volume in **Settings** has a minus, a bar and a plus, in five steps of 20 %. The bar only shows the volume. A press goes to the first step on its side, also from a volume that an older version saved between two steps. It is heard at once, and the bar glides after it. At either end the button turns grey.

## The hand-pressed look

<img src="modules.webp" width="49%" alt="Mochi separated into six rounded modules">
<img src="detail.webp" width="49%" alt="Close view of the soft clay highlights, seams and glossy cockpit">

In [ClayStudy](../../Assets/Scenes/ClayStudy.unity), use **Space** to separate the modules, **arrows** to rotate, **scroll** to zoom and **R** to reset.

Keep the silhouette readable from 30° off vertical. Use broad blocks of color, rounded seams and soft highlights. Save the gloss for glass. [Dough](../../Assets/Art/Clay/Dough.mat) controls surface relief, impression scale, diffuse wrap and roughness.

Yard icons: [Lucide](https://lucide.dev/) 1.94.0 · [License](../../Assets/StreamingAssets/Lucide-LICENSE.txt). Place, Offset and Turn are our own, drawn by [signs.cjs](../../Assets/UI/Icons/Source~/signs.cjs).

[Documentation](../) · [Run the scenes](../Setup/)
