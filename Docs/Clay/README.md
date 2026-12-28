# Clay workshop

![Three overhead views: a booster fused to the hull, pulled free and pressed back farther forward](assembly.webp)

In [ClayWorkshop](../../Assets/Scenes/ClayWorkshop.unity), drag a booster away, then press it back anywhere on the hull. Switch **Blend** to compare a smooth join with a hard seam.

**Touch** · Drag to move, pinch to zoom. Choose **Booster**, **Tank** or **Remove**, then tap the workspace. **View** changes the angle. **Reset** restores the ship.

**Desktop** · Drag to move. Scroll to zoom, or scroll while dragging to change height.

- **1 / 2** add a booster or tank at the cursor. **Right-click** removes a piece.
- **Space** toggles blending. **T** changes view. **R** resets. **H** hides the controls.

Burst jobs rebuild the surface from a signed distance field using Surface Nets. The workshop holds fifteen movable pieces. The cockpit, antenna and fin stay fixed. Edits are temporary; the flight scene uses the authored [Mochi prefab](../../Assets/Art/Clay/Mochi.prefab).

## Build a first ship

**Play** in the launcher opens the [Shipyard](../../Assets/Scenes/Shipyard.unity). Start with a command hull, its battery and radio, and $1,000. Drag parts from the tray, or tap one to fit it where Mochi carries it, or else at the next place on the hull where it may stay. **Try Mochi** loads the $800 reference.

- Each part in the tray shows its picture, the one thing it adds and its price. The design panel shows each figure as an icon and number with its name under it, in pairs: cost and funds left, cargo and collection time, flights per tank, weight and burn time, energy and sunlight charge. Flights, weight and burn time are those of the ship with full tanks and a full hold. A tank's card shows how many flights it would add to this ship. **< 1** flight means that the ship has to refuel on its first trip. A part's icon in the tray is the icon of the line it adds to.
- Point at a part or its icon, touch it or move the focus to it, and its name shows beside the tray. A long press on a part only names it. A selected part also has its name next to it on the bench, but not while you carry it.

- The three icons choose how to work on a part. **Place** drags it over the ship: it stands on the clay under your finger, turns as the clay faces and stays as deep as it was. It moves a little by itself where it would be too deep in other clay or not touch any. Where it leaps, as over an edge, you see it glide there. Where it can't stay, it comes off the ship: you see through it, with a dashed line around it, and a sign says why. Two pieces apart mean that nothing holds it, two that overlap that it is too deep in other clay or would burn it, and an arrow back that it is past the build area, whose nearest side then shows. Let go there, and it goes back to where you picked it up, or to the tray if it is new, and there is nothing to undo. A part on the far side of the ship stays on that side. A part hidden behind the hull needs a tap to select it before you can drag it. **Offset** shows three arrows that slide the selected part along the ship, across it, or up and down. **Turn** shows three rings that turn it around the same axes. Only the near half of a ring can be taken. Where two rings cross, the one the finger keeps to as it sets off is the one that turns, and it lights up at once.
- The arrows and rings rest lightly on every quarter unit and every 15°, and everything in between is possible too. In both modes a tap selects another part, and a drag beside the handles looks around.
- **Soft joins** melts the selected part into its neighbours or keeps it crisp. A seam is soft only if both sides are, so a hard part needs real contact to hold. New parts start with the join you chose last.
- Drag a part back to the tray or select **Remove** to take it off. **Undo** and **Reset** are free.
- On a small phone, the two buttons in the top bar open the tray and the design panel, one at a time when both do not fit. Slide the tray up and down; drag a part sideways to take it out. Lists that go on out of sight fade at that edge instead of showing a scroll bar. **Launch** stays in the bottom bar, as wide as the design panel unless the words beside it need the room, and a refused launch opens the design panel at its reasons. The view follows the free space between the panels.
- Drag empty space to turn the ship, all the way to its underside. The light stays with the room, so the side you look at is lit. A part from the tray goes under the hull when you look from below, and onto the side you see when you look from the side. Just past the edge of the ship it still holds on to the clay, and farther out it stays under your finger, where it can't be let go. Pinch to zoom on the spot where your fingers begin, or scroll to zoom about the cursor. Farthest out, the whole build area fits between the panels. Move two fingers together, or drag with the right or middle mouse button, to pan. Two fingers either zoom or pan until you lift one. Carry a part to the edge of the free space and the view slides along, but not while it first comes from the tray. Double-tap empty space or press **Home** to go back to the view the yard opened with.
- A solar wing stands straight out from the clay under your finger and turns with it, with its folded panels on top. **Turn** can lean it any way afterwards. Mochi has two wings; each one costs $75 and adds +1/s of charge.
- When a part is about to get in the way of the solar panels, the space they need shows around it. It turns coral once they would hit, and the clay in the way gets coral and navy stripes with a light edge. After a refused launch the stripes stay until you change something. The name of the selected part hides while they show.
- **Launch** turns green when the ship can fly and red when something is built wrong. A ship that is unfinished or too expensive leaves it blue, with a sign for what is missing. The reasons are in the box above it.
- The view draws back by itself when a part would end up behind the controls, but never while you hold one or after you pan away. Desktop also has **Delete** and **Ctrl+Z**, the wheel to lift whatever you hold out of the clay or push it deeper, and the arrow keys with **Page Up** and **Page Down** for every arrow and ring.
- The **Beam** costs $50 and adds nothing but reach: a bar with five raised bands that carries parts far from the hull.

The remaining $200 covers one $150 upgrade: a second tank for six flights with a full hold instead of three, or the large hold for 40 cells instead of 24, which leaves two. Incomplete and over-budget drafts can still be saved. **Save** keeps one draft on the device and **Open** brings it back.

**Launch** pays for the ship and flies it in low Earth orbit. The funds left over go with it. A design stays on the bench, with the reason beside it, until:

- it has a booster, fuel tank, solar wing, collector and hold, all within budget
- every part touches the hull or another attached part
- the mast of each solar wing stands clear, and its panels have room to unfold and roll. That is a drum 1.15 around the line of the mast, so two wings side by side need 2.3 between them. Wings that are turned alike also roll alike and need less: 1.6 side by side, up to 1.75 at different heights
- its fuel covers a first pickup and sale, with refills on the way

## Refit at a habitat

After a sale, tap **Refit** while the ship waits in the habitat's berth. The yard opens with the ship as it flies, and the simulation stops until you leave.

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
- Version 2 gave each part its own join. Version 1 had one for the whole ship: a `Blend` of 0 makes every part hard, anything else soft. Those files still open and look the same, except designs with the old pair of wings, `solar.wings`, which no longer open whatever their version. Older builds refuse version 2.
- Part centers stay within 5.6 fore and aft, 5.5 to either side and 2 above or below the hull. Builds that stopped at eight parts and 0.75, or at 2.8 and 2.75, refuse a bigger ship and leave its file alone.
- A ship whose clay reaches farther than 1.5 flight units from its centre waits that much farther ahead of a station's berth. The clay feet of its wings count, the masts and panels on them do not. Mochi and every design that fits the old area keep the usual berth, give or take 0.13 for parts at its very corners.
- [Modules](../../Assets/Ships/Resources/Modules.asset) holds prices, weights and capabilities. Saved designs and saved games refer to module IDs, so add new ones and never rename or remove them. Give each new module a `.part` file with the same ID as its name in [Resources/Parts](../../Assets/Ships/Resources/Parts), then bake the tray pictures. The file says what the part is made of, and is baked when it is imported. `Out` points away from the clay that the part stands on, and `Front` lies along the ship. `Rig` names what moves on the clay and says how far out it is hung up. Only `solar.wing` has one.

### Tray pictures

The tray pictures in [Assets/UI/Parts](../../Assets/UI/Parts) are baked in the editor, never rendered in the game. [PartThumbnailBake](../../Assets/Source/Presentation/Editor/PartThumbnailBake.cs) meshes each module on its own with the yard's clay mesher, as the lighter mesh the yard shows once a ship is left alone and with the paint its surface hands the renderer. It then photographs it with the yard's material, light and camera angle on a transparent 256-pixel square. That is at least twice the size the tray shows on a 1600 by 900 screen. Clay parts keep their order of size. The solar wing is much longer and fills its picture on its own.

Each part sits on a soft contact shadow, so it rests on a floor that is never drawn. The bake presses the part flat onto the plane under its lowest point and spreads it a little around its middle. It photographs that footprint with the same camera, blurs it, and puts it under the part as black coverage only. Before the shadow goes under the part, any colour where the part has no coverage, such as post-processing glow, is cleared. Pixels that are solid in the picture are made exactly solid, so the shadow only darkens what is behind the part and never changes the part's own colours. Framing and the shadow both use only the renderers that show, which are the same ones the source describes. Strength, spread and softness live on `ThumbnailStudio` and are the same for every part. Spread and softness are shares of each part's footprint. The part keeps the size its fill gives it, and the frame moves towards the shadow as far as the part stays whole. Any shadow that reaches the outer 4% of the square fades out there, so no picture has a cut edge.

Each picture stores a hash of what it is made of:

- the generated mesh as drawn, and any paint the renderer carries;
- the material, shader and include files, and how its textures are imported;
- every setting of the light, the camera and its URP data, and the render pipeline;
- the default volume profile and the quality level's profile, with every effect in them;
- the shadow's strength, spread and softness;
- the angle, the framing and the size.

Pictures are always baked and checked at the PC quality level. The bake switches to it and then restores the editor's level, so a Mobile editor still sees PC pictures as fresh.

It also stores which PNG file it wrote and a hash of that file. `PartThumbnailTests` fails when a picture is stale or its record names another file. To rebake, use **SpaceJunkyard > Bake part thumbnails** in the editor, or with the editor closed:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.3f1\Editor\Unity.exe" -batchmode -quit -projectPath . -executeMethod SpaceJunkyard.Presentation.Editor.PartThumbnailBake.Bake
```

Commit the PNG files and [PartThumbnails](../../Assets/UI/Resources/PartThumbnails.asset) together. A size is stored with each picture for resizable parts. Today every part has size 1.

**Launch** hands the blueprint and its clay to SampleScene. Opened directly, SampleScene flies the authored Mochi. The workshop does not load blueprints.

### How a part stands

A `.part` file also says how its part stands on a ship. `Pivot` lies level with the clay, so whatever is below it sinks in. `Ends` are the places along x where a long part can touch instead. `Out` points away from the ship, and `Front` to its nose. The import refuses numbers that cannot hold and says why.

Select the file to see them: the inspector shows the part alone and on a bare hull, with how deep it sits. **SpaceJunkyard > Draw part sheet** draws all parts into `Temp/PartSheet.png`. The sheet is only for looking, so do not commit it.

## How heavy the clay may be

While a part is held, the yard shows every Surface Nets cell. As soon as it is let go, or a fifth of a second after the last key nudge, [ClayReduction](../../Assets/Source/Presentation/ClayReduction.cs) merges vertices. A launch doesn't wait for it: the ship leaves with the whole surface and gets the lighter one on the way. Its 0.005 tolerance is a target for the quadric error of each merge, not a distance. Measured both ways between the whole and the lighter surface by `ClayMeshTests`, at collars, hard joins and narrow melts alike, the surface moves at most 0.021 units, and under 0.011 for 99 points in 100. At 1600×900 that is at most 3 pixels at the close yard view (140 pixels per unit), 2 at the close flight view (87 to 102), 1.3 at the usual yard view (63) and a tenth of a pixel at the usual flight view (5.6); for 99 points in 100, half that. The test allows 0.025 and 0.012. A ship still over its budget of vertices is loosened further, up to 32 times the tolerance, and strays more: up to 0.16 units with dozens of large holds. If even that isn't enough, it keeps the rest. Creases, melts, paint borders and the outer bounds keep their vertices, and every vertex keeps the field's normal and paint.

Each band of a hold lies in a soft dip in the clay, wide enough for few vertices to carry. The long edges that the bands bend round merge three times as carefully. The fine groove in the middle of a band is only light: [ClayGroove](../../Assets/Art/Clay/ClayGroove.hlsl) bends the normal and darkens it, and flattens the bend where the groove is only a few pixels wide, so it doesn't flicker.

Positions are stored in half precision, rounded after Surface Nets so the bounds and every check see what is drawn: within one half-precision step of the true vertex, 0.002 units out to four units from the middle and 0.004 out to the far reach. A vertex takes 12 bytes and, on a closed surface, six 16-bit indices: 24 bytes per vertex, 24 fewer per separate lump and 24 more per hole. A whole surface over 65,535 vertices uses 32-bit indices until it is made lighter.

| Ship in flight | Budget | Before | Now |
| --- | ---: | ---: | ---: |
| Starter (Mochi) | 4,000 | 28,058 | 2,383 |
| Full, 16 parts | 10,000 | 52,500 | 6,607 |
| Parts in the far corners | 16,000 | 110,398 | 7,228 |

Cost follows detail, not size: a ball twice as wide needs about twice the vertices, not four times. The same design always gives the same mesh in the yard and in orbit. Run `ClayMeshTests` in edit mode to check the budgets, and that the lighter mesh is still closed and on the clay with its normals and paint.

## Controls of clay

Panels, buttons and bars are clay too. A raised button can be pressed, one pushed in is on, and a flat grey one cannot be used now.

A volume in **Settings** has a minus, a bar and a plus, in five steps of 20 %. The bar only shows the volume. A press goes to the first step on its side, also from a volume that an older version saved between two steps. It is heard at once, and the bar glides after it. At either end the button turns grey.

## The hand-pressed look

<img src="modules.webp" width="49%" alt="Mochi separated into six rounded modules">
<img src="detail.webp" width="49%" alt="Close view of the soft clay highlights, seams and glossy cockpit">

In [ClayStudy](../../Assets/Scenes/ClayStudy.unity), use **Space** to separate the modules, **arrows** to rotate, **scroll** to zoom and **R** to reset.

Keep the silhouette readable from 30° off vertical. Use broad blocks of color, rounded seams and soft highlights. Save the gloss for glass. [Dough](../../Assets/Art/Clay/Dough.mat) controls surface relief, impression scale, diffuse wrap and roughness.

Yard icons: [Lucide](https://lucide.dev/) 1.94.0 · [License](../../Assets/StreamingAssets/Lucide-LICENSE.txt). Place, Move and Turn are our own, drawn by [signs.cjs](../../Assets/UI/Icons/Source~/signs.cjs).

[Showcase](../../README.md) · [Run the scenes](../Setup/)
