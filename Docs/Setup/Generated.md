# Generated files

Run commands from the project root. Unity recipes use the [pinned editor](README.md). For external recipes, install Python 3.14 with `venv` support and Node 24. Create the local, Git-ignored Python environment once, then activate it in each shell before running the Python commands below.

**Windows (PowerShell)**

```powershell
py -3.14 -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install -r "Assets/Art/Source~/requirements.txt"
```

If PowerShell blocks activation, use `.\.venv\Scripts\python.exe` in place of `python` for the install and every recipe.

**macOS/Linux (bash or zsh)**

```sh
python3.14 -m venv .venv
. .venv/bin/activate
python -m pip install -r "Assets/Art/Source~/requirements.txt"
```

**Node tools (all platforms)**

```text
npm install --prefix Temp/AssetTools --ignore-scripts --install-links "./Assets/Art/Source~"
```

For the Node commands set `NODE_PATH` to the absolute `Temp/AssetTools/node_modules` path (`$env:NODE_PATH = "$PWD/Temp/AssetTools/node_modules"` in PowerShell, `export NODE_PATH="$PWD/Temp/AssetTools/node_modules"` in bash/zsh).

| File | Source | How to make it again |
|---|---|---|
| Yard `Dock.png`, `Dock around.png`, `Dock lamp.png`, `Dock overhead.png`, the light from above in `Dock.mat` | `Assets/Yards/yard.bay.yard`, the `.part` files it names, `Impressions.png` and the editor baker | Select the yard in Unity, run **20-second GPU trial**, then **Bake**. It uses the graphics card; see [The bake](../Shipyard/Yard.md#the-bake). `YardBakeTests` checks that they are fresh without baking. |
| `DeepField*.png`, `Star dust.asset` | `Assets/Art/Source~` paintings, star positions and mesh template | `python "Assets/Art/Source~/skies.py"` |
| `Impressions.png` | Procedural clay in the script: pressed hollows, fingerprints, holes and grain | `python "Assets/Art/Source~/impressions.py"` |
| `Assets/Art/AppIcon/*.png` | Pencil Rocket outline, layers and clay shading in the script | `python "Assets/Art/Source~/app_icon.py"` |
| Other `Art/Clay` meshes; prefabs | Checked-in masters; exact export recipes for the older meshes were not recovered | Replace a mesh while preserving its references; edit prefab masters in Unity. |
| CJK fonts; locale tables | Checksum-pinned Noto Sans CJK Sans2.004 and the authored locale `.txt` files | Edit the tables, then run `python "Assets/Localization/Source~/cjk.py"`. The script downloads and verifies the four source faces. |
| UI icons and balance marks | Lucide, local SVGs and drawing scripts in `Assets/UI/Icons/Source~` | Use the icon and mark commands below. Remaining images in `UI/Lucide`, `UI/Icons` and `UI/Places` are masters: no exact recipe was recovered for them. |
| Signs font and atlas | Lucide font/codepoints and the inline sign list in `signs-font.py` | Use the font command below, let Unity import the TTF, then **SpaceJunkyard → Bake signs atlas**. |
| Nunito, DynaPuff and TMP fonts | Vendored Nunito ExtraBold 3.602, DynaPuff Bold 2.000, Liberation Sans 2.00.1 | The vendored faces are masters. TMP's bundled SDF assets can be edited in Unity's Font Asset Creator. |
| Part/planet bakes; tray PNGs and index | `.part`, `.planet`, catalogue, clay and yard rendering | Import in Unity; for tray pictures use **SpaceJunkyard → Bake part thumbnails**. See [Parts](../Shipyard/Parts.md). |
| Game WAVs | `Assets/Audio/Source~/clay_sounds.py` | Follow [Sound](../Sound/). |
| Intro MP4s | Pinned Baiyuandian package artwork and audio | **Tools → Baiyuandian → Bake preview**, or build a player with `Studio.unity` first. See [Setup](README.md). |

```text
node "Assets/UI/Icons/Source~/rasterize.cjs"
node "Assets/UI/Icons/Source~/signs.cjs" Assets/UI/Icons --shipped
node "Assets/UI/Icons/Source~/signs.cjs" Assets/UI/Icons balance
node "Assets/UI/Icons/Source~/signs.cjs" Assets/UI/Resources/YardBalance marks
python "Assets/UI/Icons/Source~/copies.py" Assets/UI/Icons
python "Assets/UI/Icons/Source~/signs-font.py" Temp/AssetTools/node_modules/lucide-static Assets/UI/Icons/Signs.ttf
```

After rebuilding an external group, or baking the Signs atlas, use **SpaceJunkyard → Record generated files** and select that group. Commit its updated fingerprints in `Assets/Editor/GeneratedFiles.txt` with the sources and outputs. The EditMode test `PartThumbnailTests.GeneratedFilesAreFresh` checks both hashes and the existing thumbnail index without rebaking anything. The thumbnail baker updates its own index.
