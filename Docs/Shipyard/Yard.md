# The yard from parts

The hall around the ship is a picture. It is baked from one file that says which part lies where, and from the `.part` files it names. **Nothing can be in the picture that is no placed part**, lamps and strips of light included. Only the sky is not: that is the game's own. The light from above and that of the planet come from outside. They are no parts, because nothing of them is ever in sight.

```mermaid
flowchart LR
    Kit["Assets/Kit<br>*.part"] --> Check["YardCheck"]
    Ship["Resources/Parts<br>*.part"] --> Check
    Yard["yard.bay.yard"] --> Check
    Check -->|"fits together"| Bake["GPU baker"]
    Bake --> Middle["Dock.png<br>sharp, around the ship"]
    Bake --> Around["Dock around.png<br>the whole hall"]
    Bake --> Shares["Dock lamp.png, Dock overhead.png<br>what the ship can take away"]
```

## The kit

[Assets/Kit](../../Assets/Kit) holds general pieces in the same [format as ship parts](Parts.md): panels, struts, a railing, a crate, lamps. They are named by what they are, not by where they are used, so that yards, stations and debris can share them.

- They are not in `Resources`, so they reach neither tray, catalogue nor a design.
- An ID exists once in the whole project. The build check compares ship parts and kit.
- To sell one later, give it a module in the catalogue and move its file to `Resources/Parts` together with its `.meta`.

## The file

[yard.bay.yard](../../Assets/Yards/yard.bay.yard) is JSON, read by `YardImporter`. `Turn` is how far the yard's axes are turned against the view, `Picture` what the wide picture shows.

`Zone.Reach` gives the half sizes for part centres from the hull: 5.6 along, 2.5 up or down and 5.5 across. `Zone.Air` adds 1.5 units around the turning ship. The first yard reserves five units of height. Placement still uses four through `ShipBlueprint.Reach`. The all-yard test checks the extra half unit on each side and matching horizontal limits.

`YardCheck` measures from the turning point, 0.26 above the hull. The farthest corner plus the longer of swollen clay and a folded wing gives a sweep of 11.04. With air the radius is 12.54. The volume runs from the platform top to the highest pivot (top + 0.35 + sweep), with a hemisphere above. It extends towards the camera because the ship draws over the entire picture. Once the parts are imported, `YardDefinition.Load` rejects any solid bounds that enter it, including repeated copies, and reports the entry and overlap. Rounded or angled parts can need extra room because the check uses enclosing boxes.

| Field of a part | Meaning |
|---|---|
| `Id`, `Position`, `Rotation`, `Scale` | Which part, and how it lies. The scale is between 0.1 and 5 |
| `Repeat` and `Step`, `Rows` and `RowStep` | Copies in a row, and rows of them, evenly around the place |
| `Tint` | Multiplies the part's colours. The hall is darker than a ship |
| `OffAxis` | 1 for what is askew on purpose |
| `Name` | Only for a part that shines |
| `Support` | Only `Platform` and `Arm` may enter the zone, because they carry the ship |

A lamp has no place of its own. It names a part with `On`, and the light leaves the outermost shape of that part, the way its `Out` looks. Below a `Strength` of 5 it is no rectangle of light but keeps its own shape, and the bake looks for it there. A ring is only found by chance. The lamp with `Key` throws the ship's shadow. The game draws that shadow, so the lamp has to be where `YardDock.Lamp` says.

At build time `YardCheck` refuses an unknown part, tint or lamp colour, a lamp without a part, loose pieces and anything askew without `OffAxis`. The importer checks that `Picture` contains the sharp view.

### The light from above

```json
"Overhead": {"Light": "studio", "Strength": 14324, "Middle": [-23.9, 100, 10], "Size": [64.4, 40.1], "Half": 15}
```

A level rectangle of light hangs high over the yard, its sides along the yard's axes, and shines straight down. This one is as large as the floor on the left, with its middle above the left front corner of the opening. It lifts the dark floor and walls and shows in the haze. `Strength` is that of a lamp: all its light together, whatever the size.

`Half` holds it together, as the grid before a studio lamp does: so many degrees beside straight down it is half as bright. At 60 it is a plain glowing rectangle, which lights the whole hall evenly and flat. `YardCheck` wants it above every part, because it has no surface that could hide anything. The hall has no ceiling, so nothing is in its way.

At that size it also reaches the platform and the ship. The game knows it from the same entry, and nothing is set twice:

- **On the ship:** the bake works out how much of it arrives in the middle of the dock, from where and how softly, and writes that into `Dock.mat`. `YardShipLight` gives it to the clay while the yard's own camera draws. Pictures of ships, the tray, the flight and the workshop never get it. What the haze throws onwards still comes from above, so only the rest of it counts as lost. Traced on the platform, this comes out about 14% too bright. The ship then takes only 30% of it, because white clay loses its relief in more. That share is `Light From Above On Ship` of the `Shipyard` in its scene, and no bake changes it.
- **On the platform:** `Dock overhead.png` holds its share, as `Dock lamp.png` does for the key lamp, and the ship throws a second, softer shadow into it.

The freshness test also fails if `Dock.mat` and the yard disagree.

## The bake

Select `yard.bay.yard` in the Unity Editor. Start with **20-second GPU trial**. It runs the full bake kernels and scheduler on a small dock crop at game texel size, without saving pictures. It reports completed paths and the longest observed submit-to-readback time, including GPU queueing and readback. The time it prints for the full bake is far too short, because light in this crop takes short ways. The full bake took about 100 minutes on an RTX 5080 Laptop at 65 W: 61 for `Dock.png` and 36 for `Dock around.png`. **Preview** traces 8 paths per pixel and writes 1024 × 512 pictures in `Library/YardBake`. **Bake** writes both 4096 × 2048 pictures and the maps of the key lamp and the light from above, then updates the dock material. It traces at least 80 paths per pixel and uses an 8-path pilot to assign up to 400 paths in noisy tiles, within an average budget of 100 paths. The pilot has a fixed share of the result; the extra paths use a separate stochastic sequence.

Light can bounce across the hall, with Russian roulette ending paths without lowering their average contribution. Pixel samples stay inside one texel. A single-sample luminance limit removes rare bright dots without limiting visible emitters; the log reports how much sampled light it removes. The freshness test compares the inputs and PNGs against the fingerprints recorded at bake time and asks for a rebake when they differ.

### Denoiser

The last step takes the grain out. Even 160 paths leave coloured dots; 40 paths with the denoiser come closer to the truth. It is the Open Image Denoise of Unity's package `com.unity.rendering.denoising`. It runs on the processor in a few seconds and is part of the editor only. It also sees the paint and where each surface faces, which the baker gathers along with the light, so edges and patterns stay. Lamps that one sees directly have no grain; the baker takes them out before and puts them back afterwards. The parts of the key lamp and the light from above get the same treatment, so that the ship's shadows have no grain either. Previews stay raw.

The pictures from before the denoiser are kept in `Library/YardBake/Raw`. **Use the last bake without denoiser** puts them into the game without another bake, as long as the yard and the baker have not changed. Without the editor window, run `-executeMethod SpaceJunkyard.Presentation.Editor.YardBake.UseRaw -quit`.

### Air

`Air` in the yard's file fills a box along the axes of the yard with even dust:

```json
"Air": {"Low": [-90, -8.2, -85], "High": [30.5, 66, 24.5], "Scattering": 0.0225, "Absorption": 0.0025, "Forward": 0.6, "ShipFade": 14, "DeckFade": 6}
```

`Scattering` and `Absorption` say how much of the light that happens to for each unit of the way. One over their sum is the mean free path, 40 here. `Forward` is the g of Henyey and Greenstein. Without `Air` light goes through empty space.

Every way of the light goes through this air: from a lamp to a surface, between two bounces, and to the camera. It can scatter any number of times. No light is added: what shines in the air is missing further on. Towards the floor of the box the dust thins out over the height `DeckFade`, so that nobody sees it end. That floor should be the deck, because the planet's light is a rectangle just below, and air around that would glow.

- **The ship** stands in clear air. There is no dust within the shell of its room, a ball with the diagonal of `Zone.Reach` plus `Zone.Air` as its radius. From the shell straight outwards it gets denser and is full after `ShipFade`, without an edge. The ship also stands in front of the picture, so the camera only sees the air behind the middle of the dock.
- **Over the opening** the picture is not solid: its alpha is the share of the stars that the air swallows, and its colour is added on top. `Dock.shader` already blends that way.
- **The shares** in `Dock lamp.png` and `Dock overhead.png` are the direct light of the key lamp and of the light from above on a surface after both ways through the air. What they scatter in the air stays when the ship takes a share away, so the ship throws no shadow through the air.

### Clay

`"Clay": [0.035, 0.0112, 0.0042]` lets light into the clay. The numbers are the mean free paths of red, green and blue in white clay, in units of the yard. Pigment swallows light on top of that: the darker the paint, the shorter the path. Without this, light would leave the seams and edges of dark clay almost unpainted, and they would glow red. Light enters, scatters evenly inside the real shapes and leaves somewhere near, so edges, thin parts and the borders of shadows turn soft and warm. A deep flat piece still gives back exactly its paint. Shapes that touch count as one piece of clay. Keep the path well below the thickness of the parts. Lamps stay as they are, and so does the shine on the surface. Without `Clay` light turns back where it falls.

The ship's shader only wraps its light and adds a red tint. The colours here keep the ratio of that tint, 1 to 0.32 to 0.12.

`YardAirTests` compares the shader with answers that are known without it: a slab, one small lamp, a small light from above, a closed white box, and clay that is deep, thin, white or dark. They need Direct3D 12 and a card that traces rays, and are skipped otherwise.

Up to a brightness of 2 the pictures hold the light as it is. Above that all three colours shrink alike towards the 4 at which the PNG ends, so a lamp keeps its hue.

The baker uses one compute dispatch at a time. Each kernel starts at the smallest workload and grows or shrinks toward 15 ms, by the slowest dispatch of the last piece of work. A dispatch executes only a few steps of each path; paths still in flight continue in a later dispatch. After a readback, the baker leaves at least as much time idle as that work took. The **GPU share** Low leaves three times as long idle instead; this gives the desktop and other apps more time on the card and takes longer. Full leaves no rest and takes about half as long as Normal, but the desktop may stutter. Steps stay as short as ever, so Windows does not reset the card. These pauses are scheduling limits for the baker, not percentages of the GPU reported by Windows. The editor waits for each answer and handles events between two, so it reacts a little slower than usual. Before the first picture each kernel runs once without pixels, so that compiling it is not measured. Asset loading, checkpoint writes, and PNG encoding can still briefly occupy the editor.

The measured time includes the work of other programs on the card. So a step of 100 ms or more pauses the bake and does not end it, as often as needed:

- **Whose work was slow:** the baker at once sends a step without pixels. If that takes 20 ms or more, the card is busy with other programs.
- **Pause:** 5 seconds, then another step without pixels. While that is slow too, the pause doubles, up to a minute. No pixels are sent until the card answers quickly.
- **Smaller pieces:** then the same pixels go on from where their paths are, in quarters of the slow step, of 2,048 at most.
- **Back again:** after every 10 seconds without a slow step the pieces may be twice as large. Once that limit holds nothing back, the next pause is 5 seconds again.

These end the bake. Completed tiles stay, and nothing more is sent:

- The device is lost or a readback fails.
- A small piece is slow while the card answers quickly right after it, and then again on the same pixels. That is heavy work of the baker's own. In the stages after tracing and in readbacks it is two slow steps in a row while the pieces are limited, so three from full size.
- Three steps take a second or more before the pieces are back at full size. Windows resets the card after two seconds.

The one dispatch already on the GPU cannot be taken back, so the message comes once it returns or Windows resets the card. At worst, until the pieces are back at full size, the desktop stands still for three steps of up to two seconds each, at least 5 seconds apart, or Windows resets the card once. After that the count starts again.

The log has one line for each pause with its length, the reason, the step, and when as many pixels last went well in the tiles that are being traced together. It also names each step above 30 ms, and at the end the slowest step of each stage and all pauses together. Pauses count in the time of a trial. Nothing about slow steps is kept for a bake that is started again.

A tile, picture or lamp map with empty places is refused. The baker also refuses to start while scripts are compiling or have errors. Windows' graphics timeout settings stay unchanged.

Completed pilot and final tiles are checkpointed in `Library/YardBake`. On retry the baker reuses tiles whose inputs and pixels still match their fingerprints. It updates the game's textures only once all pictures are ready.

The fingerprint of the inputs covers every file that decides a pixel: `YardBake.Sources`, the yard and its parts. `YardGpuPacer`, `YardGpuCard` and `YardTileCheckpoint` only decide how fast, on which card and what is kept, so they can change without a new bake. `YardBakeTests` wants each new file of the baker on one of the two sides.

The [editor baker](../../Assets/Source/Presentation/Editor/YardBake.cs) uses imported parts and a Direct3D 12 GPU that traces rays. Unity starts with Direct3D 11 in this project, so start it with `-force-d3d12` to bake. The card looks for the boxes around the shapes on the way of each ray; the shader then finds the exact shape in the box. Clay and surface details still use the grid of cells. The card needs many paths at once: a step takes as long as its longest path, however many run beside it. So up to four tiles are traced together, and a path takes only 16 steps through the clay before the others go on. It asks Windows for the card with the most memory of its own and stops before the first dispatch if Unity runs on another one, as can happen on a laptop with two. Then start Unity with another `-force-device-index N`; the inspector and Editor log show the card. Baking needs Windows. Without the editor window, run `-batchmode -force-d3d12 -executeMethod SpaceJunkyard.Presentation.Editor.YardBake.Batch -yardTrial` first. The asynchronous batch method exits on its own; omit `-quit` and `-nographics`. After a successful trial, omit `-yardTrial` to bake, or use `-yardPreview` for a preview. `-yardLowShare` and `-yardFullShare` select the other GPU shares. The game's build contains the textures and material.

`YardDock` places one quad over the whole view (116 by 50, centred at 0, 1.925). `Dock.shader` maps it back to the central 32 by 14.4 for the sharp picture and shadow. Between 86% and 98% of the way to the sharp edge it blends decoded light and sky coverage. The cheapest setting loads all four pictures at half their width and height. Instead of the two drawn shadows it has two soft spots: one for the key lamp, and one for the light from above, straight under the ship. Without a wide picture the original view still works.

Phones load the two large pictures as ASTC 6x6, 5.0 MB each, because 8x8 breaks dark pipes into blocks. The two maps stay 8x8, 0.7 MB each. Together that is 11.4 MB.

[Shipyard](README.md) · [Parts](Parts.md) · [The bench](Bench.md) · [Documentation](../)
