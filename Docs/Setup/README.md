# Run Space Junkyard

```mermaid
flowchart LR
    Editor["Unity Hub"] --> Project["Open project"]
    Project --> Launcher["Launcher"]
    Launcher --> Settings["Settings → Volume and language"]
    Launcher -->|Play| Yard["Shipyard"]
    Yard -->|Launch| Game["SampleScene → Collect"]
    Project --> Study["ClayStudy"]
    Project --> Build["ClayWorkshop"]
    Project --> Render["ClayProjection"]
```

Install the [pinned Unity editor](../../ProjectSettings/ProjectVersion.txt) in Hub. Allow network access for the first package import. Open [Launcher](../../Assets/Scenes/Launcher.unity) and enter Play Mode.

The **Baiyuandian** intro plays once per launch, centered at half size in landscape. For an editor preview, run **Tools → Baiyuandian → Bake preview**. Without a cached video the editor opens the menu directly.

**Settings** has a volume for effects and one for the [ambience](../Sound/). **UI size** draws every panel at 100, 115 or 130 %. On a phone, buttons stay at least 48 dp and words at least 11 points at every size, and small screens fold panels instead of covering the ship. **Language** offers 19 languages and regional variants. **Automatic** follows the device, with English as fallback. The game remembers manual choices. Select **Back → Play** to build your ship, then **Launch** to start salvaging.

<img src="launcher.webp" width="49%" alt="Mochi in the launcher with Play and Settings">
<img src="language.webp" width="49%" alt="Language choices shown in their native scripts">

For direct gameplay, open [SampleScene](../../Assets/Scenes/SampleScene.unity). It loads `WorldSubScene` automatically.

![Mochi selected in the landscape gameplay scene, with Collect at the lower left](../Salvage/orbit.webp)

## Build a player

In **File → Build Profiles**, keep `Launcher` first, followed by `Shipyard` and `SampleScene`. For construction, build a single [clay preview](../Clay/).

The first launcher build needs Node 22+, Chrome and ffmpeg with H.264 and AAC support. The [studio package](https://github.com/jose-villegas/unity-shared/tree/baiyuandian/v0.1.2/Packages/com.sharedkit.baiyuandian) renders the animation and speech, caches the video across projects and includes it in the player. Set `BAIYUANDIAN_CACHE` for a shared CI cache. Keep generated MP4s out of `Assets`.

- **Android** · Install Android Build Support with SDK, NDK and OpenJDK. Build an ARM64 APK with Vulkan or OpenGL ES 3.1+.
- **iOS** · Export an Xcode project. Sign and run the Metal player on a Mac.
- **Windows** · Keep the executable and its supporting files together.

**Mobile** uses Forward+, 80% render scale and bilinear upscaling with HDR and real-time shadows off. Both landscape orientations respect the safe area. **PC** uses native resolution, HDR and shadows.

## Verify

**Window → General → Test Runner → EditMode → Run All**. The [tests](../../Assets/Editor/) cover orbital mechanics, collection, selection, touch input and rendered pixels. Scene tests enter Play Mode automatically.

[Showcase](../../README.md) · [Orbital salvage](../Salvage/) · [Refresh documentation images](Captures.md)
