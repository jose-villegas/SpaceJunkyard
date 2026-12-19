# Space Junkyard

An orbital simulation prototype built with Unity Entities, Entities Graphics, URP and UI Toolkit.

## Run the prototype

1. Open this folder in the editor listed in `ProjectSettings/ProjectVersion.txt`. The first import needs network access to Unity's package registry.
2. Open `Assets/Scenes/SampleScene.unity` and press **Play**. It loads `WorldSubScene` automatically.
3. The camera follows the player around Earth. Small cubes spawn in groups around Earth after a random delay of 2–20 seconds. The **Collect** button is a placeholder.

### Mobile first

Use **File → Build Profiles** with `SampleScene` enabled. Android and iOS use the **Mobile** quality level: Forward+, 80% render scale, bilinear upscaling, no HDR or real-time shadows. The UI follows the device safe area. Both landscape orientations are enabled; portrait is disabled.

- **Android:** install Unity's Android Build Support with its SDK, NDK and OpenJDK. Build an ARM64 APK in `Builds/Android`. Use Vulkan or OpenGL ES 3.1 or later.
- **iOS:** export to `Builds/iOS`, then sign and run the Metal player with Xcode on a Mac.
- **Desktop:** the **PC** profile keeps native resolution, HDR and shadows. For Windows, build into `Builds/Windows` and keep the executable with its supporting files.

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

On mobile, use a separate build profile with `ClayWorkshop` or `ClayProjection` as its only scene. Drag a piece or pinch to zoom. Tap **Booster**, **Tank** or **Remove**, then tap the ship or workspace. **Blend**, **View** and **Reset** change the union, camera and layout.

### Compare direct rendering and octahedral impostors

Open `Assets/Scenes/ClayProjection.unity` and press **Play**. Use the workshop controls, plus **Left / Right** to orbit. Scroll out and watch the rendering mode and estimated ship size in the top left. Press **G** for an overhead view at the scale of the tracked point in `SampleScene`, then add a tank with **2**. The preview approximates the gameplay camera's perspective with an orthographic view.

The whole ship, including the cockpit, fin and antenna, comes from a GPU distance field. Above 256 pixels the shader sphere traces the field. Below 192 pixels it draws a single quad using an octahedral atlas. The overhead view samples the center tile directly; angled views blend three nearby tiles using their depth. A screen-space dither mixes the two rendering modes between those sizes. Both use the same clay lighting.

Edits switch immediately to the live field. Once editing stops, the GPU bakes one row of views per frame and switches back when the atlas is complete. Mobile starts overhead at gameplay scale and uses 9 × 9 views at 96 pixels per tile (8.5 MiB). Desktop uses 13 × 13 views at 144 pixels per tile (40 MiB). The textures are released when the scene closes.

## Where to resume

- `Assets/Scenes/WorldSubScene.unity` contains the solar system, player, and spawn configuration. Earth has a ring of 42 patches at radius 20. Each active patch reserves five slots and can hold up to 20 debris objects. The player orbits at radius 10.
- `Assets/Source/World/Dynamics/Orbiting` advances orbits. `World/Spacing/Orbit` creates the patches and chooses which ones activate. `World/Garbage/Spawning` instantiates debris and records it in each patch's `GarbageInstanceEntry` buffer.
- `Assets/UI/CommandBar.uxml` defines the Collect button. The player and debris travel at different radii, so collection needs a reach or a way to change orbits.

## Check the simulation

Open **Window → General → Test Runner**, select **EditMode** and run `SpaceJunkyardTests`. The tests enter Play Mode to check ship assembly and camera controls in `ClayStudy`, mesh connectivity in `ClayWorkshop`, zoom and atlas updates in `ClayProjection`, and player movement, patch activation and debris spawning in `SampleScene`.
