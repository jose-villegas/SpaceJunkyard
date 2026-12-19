# Run Space Junkyard

```mermaid
flowchart LR
    Editor["Unity Hub"] --> Project["Open project"]
    Project --> Game["SampleScene"]
    Game --> Play["Play → Collect"]
    Project --> Study["ClayStudy"]
    Project --> Build["ClayWorkshop"]
    Project --> Render["ClayProjection"]
```

Install the [pinned Unity editor](../../ProjectSettings/ProjectVersion.txt) in Hub. Allow network access for the first package import. Open [SampleScene](../../Assets/Scenes/SampleScene.unity) and press **Play**. It loads `WorldSubScene` automatically.

![Mochi selected in the landscape gameplay scene, with Collect at the lower left](../Salvage/orbit.webp)

## Build a player

In **File → Build Profiles**, include `SampleScene` for gameplay or a single [clay preview](../Clay/) for construction.

- **Android** · Install Android Build Support with SDK, NDK and OpenJDK. Build an ARM64 APK with Vulkan or OpenGL ES 3.1+.
- **iOS** · Export an Xcode project. Sign and run the Metal player on a Mac.
- **Windows** · Keep the executable and its supporting files together.

**Mobile** uses Forward+, 80% render scale and bilinear upscaling with HDR and real-time shadows off. Both landscape orientations respect the safe area. **PC** uses native resolution, HDR and shadows.

## Verify

**Window → General → Test Runner → EditMode → Run All**. The [tests](../../Assets/Editor/) cover orbital mechanics, collection, selection, touch input and rendered pixels. Scene tests enter Play Mode automatically.

[Showcase](../../README.md) · [Orbital salvage](../Salvage/) · [Refresh documentation images](Captures.md)
