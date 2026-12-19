# Clay workshop

![Three overhead views: a booster fused to the hull, pulled free and pressed back farther forward](assembly.webp)

In [ClayWorkshop](../../Assets/Scenes/ClayWorkshop.unity), drag a booster away, then press it back anywhere on the hull. Switch **Blend** to compare a smooth join with a hard seam.

**Touch** · Drag to move, pinch to zoom. Choose **Booster**, **Tank** or **Remove**, then tap the workspace. **View** changes the angle. **Reset** restores the ship.

**Desktop** · Drag to move. Scroll to zoom, or scroll while dragging to change height.

- **1 / 2** add a booster or tank at the cursor. **Right-click** removes a piece.
- **Space** toggles blending. **T** changes view. **R** resets. **H** hides the controls.

Burst jobs rebuild the surface from a signed distance field using Surface Nets. The workshop holds seven movable pieces. The cockpit, antenna and fin stay fixed. Edits are temporary; the flight scene uses the authored [Mochi prefab](../../Assets/Art/Clay/Mochi.prefab).

## The hand-pressed look

<img src="modules.webp" width="49%" alt="Mochi separated into six rounded modules">
<img src="detail.webp" width="49%" alt="Close view of the soft clay highlights, seams and glossy cockpit">

In [ClayStudy](../../Assets/Scenes/ClayStudy.unity), use **Space** to separate the modules, **arrows** to rotate, **scroll** to zoom and **R** to reset.

Keep the silhouette readable from 30° off vertical. Use broad blocks of color, rounded seams and soft highlights. Save the gloss for glass. [Dough](../../Assets/Art/Clay/Dough.mat) controls surface relief, impression scale, diffuse wrap and roughness.

[Showcase](../../README.md) · [Run the scenes](../Setup/) · [Rendering close up and at a distance](../Rendering/)
