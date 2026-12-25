# Refresh the showcase

```mermaid
flowchart LR
    Scenes["Five Unity scenes"] --> Player["Isolated Windows player"]
    Player --> Frames["Capture at 1600 × 900"]
    Frames --> WebP["22 WebP images"]
    WebP --> Pages["Showcase and guides"]
```

Run the **external capture kit** from the project root. Use the [pinned Unity editor](../../ProjectSettings/ProjectVersion.txt) with Windows Build Support, Python 3.10+ and Pillow 10+. The Windows desktop needs room for a 1600 × 900 player.

```powershell
$kit = "$HOME/.config/opencode/extensions/spacejunkyard/docs"
python "$kit/refresh.py"
```

On another machine, point `$kit` at the folder containing `refresh.py`, `BuildDocs.cs` and `CaptureDocs.cs`. The kit builds a temporary copy of the current project and checks every capture before replacing images under `Docs/`. Review the changes at phone width, especially the dashed line and the diamond.

To replace only one guide’s images, set `$env:SJ_DOC_SCOPE = "Setup"` before running the kit. Use a comma-separated list for several guides, or `Remove-Item Env:SJ_DOC_SCOPE` to refresh everything.

## Shot list

<img src="../Clay/mochi.webp" width="49%" alt="ClayStudy cover crop">
<img src="../Salvage/approach.webp" width="49%" alt="SampleScene approach with the rendezvous marker visible">

Use the **PC** profile at **30 simulated frames/s**. Each filename below is relative to its guide. Export WebP at quality 91.

- [Launcher](README.md) · Capture `launcher` and then `language` with Settings open. Resize to 1088 × 612.
- [ClayStudy](../Clay/) · `mochi` is the opening view, center-cropped to 1600 × 775. Press **Space** for `modules`. Reset and zoom in six steps for `detail`. Resize both to 960 × 540.
- [ClayWorkshop](../Clay/) · Hide controls with **H**, then press **T**. Capture the lower booster attached, detached and rejoined farther forward. Place three 540 px square center crops side by side for `assembly`.
- [ClayProjection](../Rendering/) · Hide controls and zoom out one step. Press **P**. For `wings`, place 540 px square center crops of the folded, unfolding and light-facing array side by side.
- Restore controls and zoom out six more steps. Add a tank at **(−2.6, 0, −1.7)**. For `comparison`, pair the central 260 × 200 pixels during the edit and after baking, enlarged 2×. Export `_PaintAtlas` and `_ShapeAtlas` from **Projected ship** at 512 × 512 as `paint` and `shape`.
- [SampleScene](../Salvage/) · At **1×**, capture `orbit` 1.4 seconds after the ship appears. Capture the habitat again 2 and 8.5 seconds later. For `release`, crop each frame at (1110, 362) to 460 × 395 and place the crops side by side.
- Open the speeds with the **clock** and the graph with the **orbit** icon below it, then tap **Collect**. Use **1×** for both burns: capture `departure` at apogee 36 and `circularization` at perigee 35. During the coast, use **120×** for `transfer` at 45% of the radial climb and `approach` with 140 simulation seconds remaining. Capture `pickup` at the first cell. Resize full views to 1440 × 810.
- Capture `loaded` once **Sell** becomes available. Tap it, fly at **120×**, then return to **1×** at payment and capture `sold` at the habitat.
- For `refueling`, reload SampleScene with 0.038 fuel remaining. Tap **Collect**, fast-forward to the depot and capture the gauge halfway through the refill.
- Reload SampleScene and coast at **120×**. Capture `eclipse` when the battery empties and `sunrise` once it passes one-third charge. Return to **1×** just before each shot.

[Setup](README.md) · [Showcase](../../README.md)
