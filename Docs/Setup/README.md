# Run Space Junkyard

```mermaid
flowchart LR
    Editor["Unity Hub"] --> Project["Open project"]
    Project --> Launcher["Launcher"]
    Launcher --> Settings["Settings → Volume and language"]
    Launcher -->|"Play, New game"| Yard["Shipyard"]
    Launcher -->|Continue| Game
    Yard -->|Launch| Game["SampleScene → Collect"]
    Project --> Study["ClayStudy"]
    Project --> Build["ClayWorkshop"]
```

Install the [pinned Unity editor](../../ProjectSettings/ProjectVersion.txt) in Hub. Allow network access for the first package import. Open [Launcher](../../Assets/Scenes/Launcher.unity) and enter Play Mode.

The **Baiyuandian** intro plays once per launch, centered at half size in landscape. For an editor preview, run **Tools → Baiyuandian → Bake preview**. Without a cached video the editor opens the menu directly.

**Play** opens the yard: build a ship, then **Launch**. Once a game has been saved, **Continue** stands above it and Play becomes **New game**. What is saved and when is told in [Orbital salvage](../Salvage/README.md#your-game-is-kept).

**Settings** has a volume for effects and one for the [ambience](../Sound/), each with [minus and plus in five steps](../Clay/README.md#controls-of-clay). **UI size** draws every panel at 100, 115 or 130 %. On a phone, buttons stay at least 48 dp and words at least 11 points at every size, and small screens fold panels instead of covering the ship. **Language** offers 19 languages and regional variants. **Automatic** follows the device, with English as fallback. The game remembers manual choices.

<img src="launcher.webp" width="49%" alt="Mochi in the launcher with Play and Settings">
<img src="language.webp" width="49%" alt="Language choices shown in their native scripts">

*These pictures are from before the buttons were made of clay.*

For direct gameplay, open [SampleScene](../../Assets/Scenes/SampleScene.unity). It loads `WorldSubScene` automatically. That flight has no design, so it can be neither saved nor refitted.

**Cheats** · Press **`** or put three fingers down in the editor or a player with the **Debug** or **Checked** code variant. The menu has money, fuel, energy, cargo, language and picture quality.

## Build a player

In **File → Build Profiles**, keep `Launcher` first, followed by `Shipyard` and `SampleScene`. For construction, build a single [clay preview](../Clay/).

The first launcher build needs Node 22+, Chrome and ffmpeg with H.264 and AAC support. The [studio package](https://github.com/jose-villegas/unity-shared/tree/baiyuandian/v0.1.2/Packages/com.sharedkit.baiyuandian) renders the animation and speech, caches the video across projects and includes it in the player. Set `BAIYUANDIAN_CACHE` for a shared CI cache. Keep generated MP4s out of `Assets`.

- **Android** · Install Android Build Support with SDK, NDK and OpenJDK. Build an ARM64 APK with Vulkan or OpenGL ES 3.1+. It runs from Android 8 on.
- **iOS** · Export an Xcode project. Sign and run the Metal player on a Mac.
- **Windows** · Keep the executable and its supporting files together.

The game is played in landscape only and keeps inside the safe area. Phones draw 60 frames a second at most. The [app icon](../../Assets/Art/AppIcon) is a first one.

## Picture quality

All that can be turned down for speed or memory is one line each in [Quality](../../Assets/Source/Presentation/Quality.cs). Only drawing reads it, never the simulation, and no value hides what a player needs to know.

| | Phones | Desktops |
|---|---|---|
| Render scale | 80% | 100% |
| Glow starts from | A quarter of the picture | Half of it |
| Shadows in the yard and launcher | None | 2,048 pixels |
| Smooth edges in the yard | No | Yes |
| Level | Medium | High |

The levels are Low, Medium, High and, on desktops, Ultra. All of them draw the same so far, and players cannot choose one yet: levels and single lines are changed in the cheat menu.

## Verify

**Window → General → Test Runner → EditMode → Run All**. The [tests](../../Assets/Editor/) cover the simulation, saves, the yard, clay meshes, touch input, every language and rendered pixels. Scene tests enter Play Mode automatically. Time limits count only with the environment variable `SPACEJUNKYARD_TIMES=1`, because a busy computer breaks them without any fault in the game.

On GitHub, each pull request to `main` gets [checks without Unity](../../.github/workflows/checks.yml): code style and copied code in `Assets/Source`, and the text of the pull request. **The Unity tests do not run there**, so run them before you ask for a merge.

[Showcase](../../README.md) · [Orbital salvage](../Salvage/) · [Refresh documentation images](Captures.md)
