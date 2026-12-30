# The yard from parts

The hall around the ship is a picture. It is baked from one file that says which part lies where, and from the `.part` files it names. **Nothing can be in the picture that is no placed part**, lamps and strips of light included. Only the sky is not: that is the game's own.

> The pictures in the game are still the older ones. The new ones come with the change that lets the game show them.

```mermaid
flowchart LR
    Kit["Assets/Kit<br>*.part"] --> Check["YardCheck"]
    Ship["Resources/Parts<br>*.part"] --> Check
    Yard["yard.bay.yard"] --> Check
    Check -->|"fits together"| Bake["bake.py"]
    Bake --> Middle["Dock.png<br>sharp, around the ship"]
    Bake --> Around["Dock around.png<br>the whole hall"]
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

A lamp has no place of its own. It names a part with `On`, and the light leaves the outermost shape of that part, the way its `Out` looks. Below a `Strength` of 5 it only glows, which is all a ring can do. The lamp with `Key` throws the ship's shadow. The game draws that shadow, so the lamp has to be where `YardDock.Lamp` says.

At build time `YardCheck` refuses an unknown part, tint or lamp colour, a lamp without a part, loose pieces and anything askew without `OffAxis`. The importer checks that `Picture` contains the sharp view.

## The bake

The baker is in [Assets/Art/Source~/Yard](../../Assets/Art/Source~/Yard) and needs Python with numpy and pillow, and `g++`. It has no shapes of its own, and it presses the same fingerprints into the clay as the game's shader (`Impressions.png`).

```powershell
python "Assets/Art/Source~/Yard/bake.py" --work <folder outside the project> --quick
```

| Option | What happens |
|---|---|
| `--quick` | Small previews in the work folder, within a few minutes |
| `--write` | Full size, written to `Assets/Art/Clay`. Finished rows stay in the work folder, so it can be stopped and goes on later |
| `--only Dock` | One of the two pictures |
| `--threads 8` | Fewer cores |

The full bake takes eight samples per pixel and saves each completed strip of 128 rows. Running the same command again reuses complete strips if the inputs and baker are unchanged. Only the light is smoothed. Paint and edges come from maps without grain and stay sharp.

After a full bake and import, **Tools → Yard → Use baked pictures** copies the sharp picture's texture settings to `Dock around.png` and stores the wide picture and its `Middle` and `Size` on `Dock.mat`. Repeat this step if the framing changes. The player reads the material; the part list stays in the editor.

`YardDock` places one quad over the whole view (116 by 50, centred at 0, 1.925). `Dock.shader` maps it back to the central 32 by 14.4 for the sharp picture and shadow. Between 86% and 98% of the way to the sharp edge it blends decoded light and sky coverage. The cheapest setting halves both pictures and keeps the soft spot. Without a wide picture the original view still works.

[Shipyard](README.md) · [Parts](Parts.md) · [The bench](Bench.md) · [Documentation](../)
