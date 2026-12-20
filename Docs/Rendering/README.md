# Rendering clay at a distance

![The same edited ship rendered directly from the signed distance field and from the rebaked impostor](comparison.webp)

Open [ClayProjection](../../Assets/Scenes/ClayProjection.unity). Zoom out and add a tank with **2**. The preview draws the live field until the GPU finishes baking the edit, one row per frame.

```mermaid
flowchart LR
    Direct["Above 256 px<br/>Sphere trace the SDF"] <--> Blend["192–256 px<br/>Dither between views"]
    Blend <--> Far["Below 192 px<br/>Draw one quad"]
```

**Left / Right** orbit the preview. **G** shows the ship overhead at its approximate gameplay size. Mobile opens closer for touch editing. [Workshop controls](../Clay/) apply here too.

## Moving parts

![Mochi's two solar wings folded, unfolding and turned toward the studio light](wings.webp)

Zoom out one step and press **P** or tap **Panels**. Each wing unfolds along four alternating pleats and turns toward the light. Toggle again to reverse the motion. Try it at gameplay size with **G**.

The hull writes depth from the SDF or the atlas. Both views share the same hinged [solar wings](../../Assets/Art/Clay/Solar%20wings.prefab), drawn as meshes against that depth. Moving a hinge leaves the hull bake intact. In [flight](../Salvage/), the wings attach to the authored ship and follow the Sun.

## One ship, many views

<img src="paint.webp" width="49%" alt="Desktop paint atlas with 13 by 13 views of the edited ship">
<img src="shape.webp" width="49%" alt="Matching normal and depth atlas for the same viewing directions">

The left texture stores pigment and finish; the right stores normals and depth. The overhead view uses the center tile. Angled views blend three nearby tiles using depth.

- **Mobile:** 9 × 9 tiles at 96 px each, 8.5 MiB.
- **Desktop:** 13 × 13 tiles at 144 px each, 40 MiB.

[ClayProjection](../../Assets/Source/Presentation/ClayProjection.cs) falls back to the live field when the GPU cannot bake both textures. [Clay lighting](../../Assets/Art/Clay/ClayLighting.hlsl) combines wrapped diffuse and GGX highlights. The authored mesh carries pigment and occlusion in vertex colors, roughness and emission in UV0.

[Showcase](../../README.md) · [Ship field](../../Assets/Art/Clay/ShipField.hlsl) · [Octahedral sampling](../../Assets/Art/Clay/OctahedralClay.hlsl)
