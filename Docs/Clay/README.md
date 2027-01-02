# Clay workshop

![Three overhead views: a booster fused to the hull, pulled free and pressed back farther forward](assembly.webp)

Every ship is one surface of clay, worked out from its parts. The same code makes it in the [yard](../Shipyard/) and in orbit, and for any design a player can build. What a part is and where it may stay is told in [Parts](../Shipyard/Parts.md).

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
- **Flames, and the masts and panels of wings, are not clay.** They have their own models. Only the foot of a wing is clay.

**Two scenes to look at it alone.** [ClayWorkshop](../../Assets/Scenes/ClayWorkshop.unity) lets parts be pulled off and pressed on, with **Blend** to compare soft and hard joins: **1** and **2** add a booster or tank, a right-click removes one, **T** changes the view, **R** resets, **H** hides the controls. It holds fifteen movable parts and saves nothing. [ClayStudy](#the-hand-pressed-look) shows material and light.

## How heavy the clay may be

While a part is held, the yard shows every Surface Nets cell. Once it is let go, [ClayReduction](../../Assets/Source/Presentation/Clay/ClayReduction.cs) merges vertices. A launch doesn't wait for that: the ship gets its lighter mesh on the way.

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

**Large flat faces are calmer.** There the hollows would read as a regular net, so [PressedClay](../../Assets/Art/Clay/PressedClay.shader) shows only about a third of the relief, and all of it again where the clay bends away. It goes by the direction of the smooth normal, so no border shows. A face counts from 1.2 square units without its rounded edges (`ClayBrushes.LargeFaces`): the top and bottom of the hull and every side of the large hold. This holds for ships from the yard. Models such as the starter ship in flight, stations and debris keep the full relief.

### What the shader of a planet has to write

The pass that draws the colour of a planet, or of its clouds, sets **the first stencil bit** (`Ref 1`, `WriteMask 1`, `Pass Replace`). Everything solid that can stand in front of a planet clears that bit (`Ref 0` with the same write mask). The second bit belongs to the orbit lines and marks. A see-through layer that is drawn after them must not wipe it, hence the mask.

[OrbitGuide.shader](../../Assets/Art/OrbitGuide.shader) draws the far side of an orbit as a dark fill, and only where it finds that 1. A planet that does not write it hides its far lines, and a ship that does not take it away has them drawn over it. In [PressedClay.shader](../../Assets/Art/Clay/PressedClay.shader) the material says which it is, with `_Planet`. A shader made only for planets writes 1 always. `SpaceMarkTests` draws a line behind the Earth of the game, whatever its shader.

[Documentation](../) · [Shipyard](../Shipyard/) · [Run the scenes](../Setup/)
