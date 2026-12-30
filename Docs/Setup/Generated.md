# Generated files

Run commands from the project root. Unity recipes use the [pinned editor](README.md).

| File | Source | How to make it again |
|---|---|---|
| Yard `Dock*.png` | Baked dock lighting and coverage | The checked-in textures are the current masters. |
| `DeepField*.png`, `Star dust.asset` | `Assets/Art/Source~` paintings, star positions and mesh template | `python "Assets/Art/Source~/skies.py"` |
| `Impressions.png`, other clay meshes, prefab files | Checked-in artwork and prefab data | Edit the master artwork or mesh; edit prefabs in Unity. |
| `Assets/Art/AppIcon/*.png` | Checked-in Pencil Rocket artwork | Edit the masters; keep the square and adaptive layers in Player Settings. |
| CJK fonts; locale tables | Noto Sans CJK and the authored locale `.txt` files | Edit the tables directly. `LocalizationTests` checks keys and coverage in the shipped fonts. |
| UI icons and Signs font | Lucide 1.94.0, local SVGs and the art in `Assets/UI` | See the commands in `Assets/UI/Icons/Source~`; images without a recipe are masters. |
| Nunito, DynaPuff and TMP fonts | Vendored font files | Replace a font from its upstream source; make TMP atlases in Unity. |
| Part/planet bakes; tray PNGs and index | `.part`, `.planet`, catalogue, clay and yard rendering | Import in Unity; for tray pictures use **SpaceJunkyard → Bake part thumbnails**. See [Parts](../Shipyard/Parts.md). |
| Game WAVs | `Assets/Audio/Source~/clay_sounds.py` | Follow [Sound](../Sound/). |
| Intro MP4 | Pinned Baiyuandian package artwork and audio | **Tools → Baiyuandian → Bake preview**, or build a player with Launcher first. See [Setup](README.md). |
