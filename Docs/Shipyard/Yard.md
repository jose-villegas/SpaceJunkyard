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

| Field of a part | Meaning |
|---|---|
| `Id`, `Position`, `Rotation`, `Scale` | Which part, and how it lies. The scale is between 0.1 and 5 |
| `Repeat` and `Step`, `Rows` and `RowStep` | Copies in a row, and rows of them, evenly around the place |
| `Tint` | Multiplies the part's colours. The hall is darker than a ship |
| `OffAxis` | 1 for what is askew on purpose |
| `Name` | Only for a part that shines |

A lamp has no place of its own. It names a part with `On`, and the light leaves the outermost shape of that part, the way its `Out` looks. Below a `Strength` of 5 it only glows, which is all a ring can do. The lamp with `Key` throws the ship's shadow. The game draws that shadow, so the lamp has to be where `YardDock.Lamp` says.

`YardCheck` refuses a part or colour that does not exist, a lamp without a part, whatever hangs in the air, and whatever is askew without `OffAxis`.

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

Each pixel gets few rays, which leaves grain. Only the light is smoothed. Paint and edges come from maps without grain and stay sharp.

[Shipyard](README.md) · [Parts](Parts.md) · [The bench](Bench.md) · [Documentation](../)
