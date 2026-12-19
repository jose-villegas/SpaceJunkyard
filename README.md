# Space Junkyard

An orbital simulation prototype built with Unity Entities, Entities Graphics, URP and UI Toolkit.

## Run the prototype

1. Open this folder in Unity **6000.3.28f1**. The first import needs Git and network access to Unity's registry, GitHub and OpenUPM.
2. Open `Assets/Scenes/SampleScene.unity` and press **Play**. It loads `WorldSubScene` automatically.
3. The camera follows the player around Earth. Small cubes spawn in groups around Earth after a random delay of 2–20 seconds. The **Collect** button is a placeholder.

For a standalone Windows build, go to **File → Build Profiles → Windows**, select **Build** and choose `Builds/Windows`. Keep the executable and its supporting files together. The build directory is ignored by Git.

## Art direction: hand-pressed clay

[Mochi](Assets/Art/Clay/Mochi.prefab) in [ClayStudy](Assets/Scenes/ClayStudy.unity) is the visual reference for Space Junkyard. Use the same handmade clay look for ships, salvage and planets.

- Shape each piece with rounded edges and slight irregularities. Keep the seams where modules press together.
- Use bold blocks of color against deep blue space. From the top-down gameplay camera, the ship's heading and major modules should be clear from their shapes and colors alone.
- Give clay broad, soft highlights and subtle fingerprints that appear up close. Reserve glossy reflections for details like cockpit glass.

### Inspect the reference in Unity

Open `Assets/Scenes/ClayStudy.unity` and press **Play**. Click the Game view for keyboard focus. **Space** separates or joins the six pieces, the **arrow keys** rotate the ship, the **mouse wheel** zooms, and **R** resets the view. To build just the study, use a separate build profile with this scene as its only scene.

The `Mochi` prefab in `Assets/Art/Clay` uses one `Dough` material. Adjust surface relief, impression scale, diffuse wrap and clay roughness there. Mesh colors encode pigment and local occlusion; UV0 carries roughness and emission. The shader approximates soft clay with wrapped diffuse light and GGX highlights. The pieces fit together at authored positions and remain separate meshes.

### Build with signed distance fields

Open `Assets/Scenes/ClayWorkshop.unity` and press **Play**. Drag either booster away from the hull, then press it into a different spot. **Space** switches between a smooth blend and a hard union. Try a small gap to see how far the clay stretches.

- **1 / 2** add a booster or tank at the cursor. **Right-click** removes a piece. The workshop holds seven movable pieces.
- **Scroll** to zoom, or scroll while dragging to raise or lower the piece. **T** switches between overhead and angled views. **R** resets the layout and **H** hides or shows the controls.

The workshop samples the hull and movable pieces as one field. Burst jobs use Surface Nets to rebuild a single mesh after edits. The cockpit, antenna and fin remain fixed details. This scene previews the shape only: layouts are temporary, and disconnected pieces can stay in the workspace.

## Where to resume

- `Assets/Scenes/WorldSubScene.unity` contains the solar system, player, and spawn configuration. Earth has a ring of 42 patches at radius 20. Each active patch reserves five slots and can hold up to 20 debris objects. The player orbits at radius 10.
- `Assets/Source/World/Dynamics/Orbiting` advances orbits. `World/Spacing/Orbit` creates the patches and chooses which ones activate. `World/Garbage/Spawning` instantiates debris and records it in each patch's `GarbageInstanceEntry` buffer.
- `Assets/UI/CommandBar.uxml` defines the Collect button. The player and debris travel at different radii, so collection needs a reach or a way to change orbits.

## Check the simulation

Open **Window → General → Test Runner**, select **EditMode** and run `SpaceJunkyardTests`. The tests enter Play Mode to check ship assembly and camera controls in `ClayStudy`, mesh connectivity in `ClayWorkshop`, and player movement, patch activation and debris spawning in `SampleScene`.
