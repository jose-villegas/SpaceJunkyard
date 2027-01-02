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

1. Install Git and check that `git --version` works on your `PATH`. Clone `https://github.com/jose-villegas/SpaceJunkyard.git`.
2. In Unity Hub, activate a Unity license and install the [pinned editor](../../ProjectSettings/ProjectVersion.txt). In **Projects → Add → Add project from disk**, select the clone root (the folder containing `Assets`, `Packages` and `ProjectSettings`). Allow access to GitHub and the Unity package registry on first import.
3. After import and compilation, open [Launcher](../../Assets/Scenes/Launcher.unity) from the Project window and enter Play Mode.

Unity may rewrite a few settings files on first import. Check `git status` and leave those automatic changes out of your commits.

The standalone **Baiyuandian** studio scene is first in a player build. It picks a 60, 90 or 120 fps video to suit the display and decoder, then restores game pacing and holds its last picture through Launcher's first frame. In the editor, press Play from Launcher, Shipyard or a flight scene to open it directly. For the optional 60 fps preview, see the [studio package instructions](https://github.com/jose-villegas/unity-shared/tree/baiyuandian/v0.2.0/Packages/com.sharedkit.baiyuandian); a cold preview needs the same tools as a cold player build.

**Play** opens the yard: build a ship, then **Launch**. Once a game has been saved, **Continue** stands above it and Play becomes **New game**. What is saved and when is told in [Saved games](../Salvage/Saves.md).

**Settings** has a volume for effects and one for the [ambience](../Sound/), each with [minus and plus in five steps](../Clay/README.md#controls-of-clay). **UI size** draws every panel at 100, 115 or 130 %. On a phone, buttons stay at least 48 dp and words at least 11 points at every size, and small screens fold panels instead of covering the ship. Outside the flight, a button also has at least 44 points of the layout. **Language** offers 19 languages and regional variants. **Automatic** follows the device, with English as fallback. The game remembers manual choices.

<img src="launcher.webp" width="49%" alt="Mochi in the launcher with Play and Settings">
<img src="language.webp" width="49%" alt="Language choices shown in their native scripts">

*These pictures are from before the buttons were made of clay.*

For direct gameplay, open [SampleScene](../../Assets/Scenes/SampleScene.unity). It loads `WorldSubScene` automatically. That flight has no design, so it can be neither saved nor refitted.

**Cheats** · Press **`** or put three fingers down in the editor or a player with the **Debug** or **Checked** code variant. What it can do is listed under [Try a state quickly](#try-a-state-quickly).

## Build a player

On Windows, macOS or Linux, install **Android Build Support** for the pinned editor in Hub, including **Android SDK & NDK Tools** and **OpenJDK**.

On Windows, keep the clone and Gradle cache in short paths to avoid Ninja's path limit. For example, clone into a folder named `sj` directly on the drive, set the environment variable `GRADLE_USER_HOME` to a folder named `gradle` beside it, and then start Unity Hub.

Before the first build, install **Node 22+**, **Chrome** and **ffmpeg with libx264 and AAC encoders**. Start the editor with Node and ffmpeg on `PATH`, or set `NODE` and `FFMPEG` to their executables. On macOS, set `CHROME` to the executable inside the `.app` bundle; on Linux or a nonstandard Windows install, set it to the Chrome executable there. Set these variables before starting Hub or the editor so the editor inherits them. The studio package renders and caches three 1080p videos. `BAIYUANDIAN_CACHE` optionally selects a cache folder. Keep the generated MP4s out of `Assets`.

The first build's intro bake takes about half an hour on a fast PC. Later builds reuse the cached videos.

In **File → Build Profiles**, select **Android → Switch Platform**. Use the global scene list: the studio package's `Studio.unity`, then `Launcher`, `Shipyard`, `SampleScene`. Keep **Export Project** and **Build App Bundle** off, and **Optimized Frame Pacing** on so Unity can request the intro's higher refresh rate. In **Player Settings → Publishing Settings** leave **Custom Keystore** off for Unity's debug signing. Choose **Build** and save an `.apk` under `Builds/`. The project targets ARM64 on Android 8 or later with Vulkan or OpenGL ES 3.1+.

For iOS, install iOS Build Support, export an Xcode project on a Mac and sign with your own team. The intro uses ProMotion on supported devices. For Windows, keep the executable and supporting files together. For construction, build a single [clay preview](../Clay/).

The game is played in landscape only and keeps inside the safe area. Phones draw the game at up to 60 frames a second once the intro has ended. The [app icon](../../Assets/Art/AppIcon) is a first one.

## Picture quality

All that can be turned down for speed or memory is one line each in [Quality](../../Assets/Source/Presentation/App/Quality.cs). Only drawing reads it, never the simulation, and no value hides what a player needs to know.

| | Phones | Desktops |
|---|---|---|
| Render scale | 80% | 100% |
| Glow starts from | A quarter of the picture | Half of it |
| Shadows in the yard and launcher | None | 2,048 pixels |
| Smooth edges in flight, yard and launcher | FXAA (Off on Low) | SMAA |
| Level | Medium | High |

The levels are Low, Medium, High and, on desktops, Ultra. Levels and single lines are changed in the cheat menu. Smooth edges can be set to Off, FXAA or SMAA and changes immediately. Part and ship pictures do not use this setting.

On phones, URP applies FXAA after glow and tone mapping at the scaled render size, then uses linear filtering to fit the screen. Screen-space UI is drawn at output size after this.

## Try a state quickly

The cheat menu sets up what would take minutes to reach. [GameCheats](../../Assets/Source/Presentation/App/GameCheats.cs) holds the menu, and each screen adds its own rows while it is shown.

| Where | Rows |
|---|---|
| Everywhere | Unlimited money, time speed from stop to 4×, language, picture quality |
| Flight | Fuel, energy, cargo, full pockets, straight to a buyer's berth |
| Yard | Mochi or a bare hull, or fill the ship up to 16, 64 or 128 parts |

- **The code is left out of release players**, unless they are built with `CHEATS_IN_RELEASE`. New cheats belong inside the same condition.
- **A cheat that lends money or changes the flight marks the game for good,** and it stops saving itself. So a state made by cheats never replaces an honest save, but it cannot test saving either.
- **Unlimited money is lent,** through the ledger like every other amount, and taken back when it is switched off.

Saved games are JSON documents. To test an older one, keep a copy of the `Games` folder; [Saved games](../Salvage/Saves.md#two-kinds) says where it is.

## Verify

**Window → General → Test Runner → EditMode → Run All**. The [tests](../../Assets/Editor/) are all EditMode tests; those that need a scene enter Play Mode by themselves. While working, run the ones beside the change, and all of them before a merge:

| Change | Test files |
|---|---|
| Orders, places, debris, fast-forward, pause | `OrderTests`, `PlaceListTests`, `CollectionTests`, `FleetTests` |
| The flight panels | [Listed with them](../Salvage/Panels.md#tests) |
| Orbits, fuel, weight, energy | `OrbitTransferTests`, `BurnCostTests`, `WeightTests`, `SolarEnergyTests` |
| Anything that is saved | `GameSaveTests`, `GameAutoSaveTests`, `GameOwnSaveTests`, `SavingTroubleTests`, `ShipFileTests` |
| Parts and their data | `PartDefinitionTests`, `PartTableTests`, `PartThumbnailTests` |
| Where a part may stay, taps on the tray | `SeatTests`, `HandSeatTests`, `FootingTests`, `SpotSearchTests` |
| Room for the solar wings | `ShipLaunchTests`, `PanelSpaceTests` |
| Clay meshes | `ClayGoldenTests`, `ClayMeshTests`, `ClayBrickTests` |
| The fleet list and buying a ship | `FleetListTests`, `FleetTests` |
| Launch and refit | `ShipLaunchTests`, `ShipRefitTests`, `ShipyardLaunchTests` |
| A panel, a text or a language | `PhoneSizeTests`, `PaletteTests`, `LocalizationTests` |
| Studio startup, build scene order, and Launcher | `GameOpeningTests`, `LauncherTests`, package `StudioTests` |
| Sound | `ShipyardSoundTests`, `ShipyardPressSoundTests`, `VolumeStepsTests` |
| Picture quality | `QualityTests` |

**One class, many files:** many tests that open the yard or the flight's panels belong to the class `ShipyardTests`, spread over more than 50 files such as `PhoneSizeTests.cs`. `GameOwnSaveTests.cs` is part of `GameAutoSaveTests`. The Test Runner filters by class and test, so a file name finds nothing there: open the file and use the names of its tests.

A test run keeps settings and saved games in memory ([TestRunPreferences](../../Assets/Editor/TestRunPreferences.cs)), so it neither reads nor changes those of the person at the machine. Time limits count only with the environment variable `SPACEJUNKYARD_TIMES=1`, because a busy computer breaks them without any fault in the game.

On GitHub, each pull request to `main` gets [checks without Unity](../../.github/workflows/checks.yml): code style and copied code in `Assets/Source`, and the text of the pull request. **The Unity tests do not run there**, so run them before you ask for a merge.

[Documentation](../) · [Generated files](Generated.md) · [Refresh documentation images](Captures.md)
