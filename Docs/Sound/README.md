# Sound

Soft, round and handmade, like the clay. All of it is made by one script, with no samples and no music.

```mermaid
flowchart LR
    Press["Buttons and hands"] --> Book["GameSounds"]
    Ship["Selected ship"] -->|"what changed"| Book
    Scene["Every scene"] -->|"one ambience"| Book
    Book --> Player["SoundPlayer"]
    Player --> Effects["Effects volume"]
    Player --> Ambience["Ambience volume"]
```

| Sound | When |
|---|---|
| Ambience | After the studio intro, then through every scene |
| Tap | Any button that only does its own job |
| Pick, Place, Remove | A part is taken, let go or returned. One stopped by the clay is only [felt](#touch). Arrows and rings make only the Place, once they moved something |
| Refuse | No room, launch not ready, a tap on a grey order or on a ship that cannot be bought, a file or refit problem, a volume already at its end |
| Launch, Refit | The ship leaves the yard, or the habitat has fitted it |
| Burn | During powered flight, with its own short sound tail; the visible flame can go out earlier |
| Cell | Cells reach the hold, higher as it fills |
| Sale, Refuel | The habitat pays, the tank starts to fill |
| BatteryLow, BatteryEmpty | At 20%, at nothing, if the ship's work waits for energy |

- **One press, one sound.** An action such as Place replaces the tap of the button that caused it. A launch that waits for its check is heard with the verdict, or not at all if an edit replaces it. An order gets its tap once the ship has it, after 0.1 seconds at the latest. Two presses are two sounds, however close.
- **A button pressed during a drag** speaks alone. The part it makes you let go of is silent.
- **Only changes are heard.** A ship that comes into view, a scene that loads or a refit that ends brings no news.
- **Fast-forward** groups cells that arrive together and turns a burn into a puff. A burn that fits within one step is still a puff. Each battery warning repeats after 30 seconds at the earliest, but an empty battery may follow a low one at once.
- **Phones** keep the player's own music playing. iOS should also obey its silent switch, which is still to be checked on a device. Android has no such switch for games, so its media volume and the settings decide.

## In the code

| Part | Job |
|---|---|
| [SoundBook](../../Assets/Source/Presentation/App/SoundBook.cs) | One field for each sound. Its asset is `GameSounds` |
| [GameSound](../../Assets/Source/Presentation/App/GameSound.cs) | The one player with 12 voices, the one listener, both volumes, and the rule of one sound for each press |
| [FlightSounds](../../Assets/Source/Presentation/Flight/FlightSounds.cs) | Compares the ship in view with the frame before and plays what changed |
| `ClayTouch` | Gives every button its tap |

- **A button's work runs inside `GameSound.Press`.** What it plays with `GameSound.Act` replaces the tap. If the answer comes later, `GameSound.Await` holds the tap back.
- **`GameSound.Play` is for events** that no hand caused, such as a sale.
- **The simulation plays nothing.** Sounds follow from the state that `SalvageHudSystem` reads, so no sound can change a flight.
- **Scenes have no `AudioListener`.** The one listener lives through all of them, and a test checks that the launcher, the yard and the flight bring none.
- **Without a clip or the whole asset** the game is silent and goes on.

The tests in `ShipyardSoundTests.cs` and `ShipyardPressSoundTests.cs` hold these rules.

## Touch

On phones with a motor, a press on a button gives a light tick and a refusal a dull thud, also with the sound off. A part in the yard that the clay stops gives the same thud, once and without a sound. There is no setting for it yet, and the phone's own switch for touch feedback does not silence it. Both are in [GameHaptics](../../Assets/Source/Presentation/App/GameHaptics.cs).

## Change a sound

**To add a sound:** a field in `SoundBook`, a function in the script, and the clip in `GameSounds`. Field and clip have the same name, the clip is mono and loaded in advance, and only `Burn` and `Ambience` loop. The test `EverySoundHasAClipThatSuitsPhones` checks all of it for every field.

Tune volume, spacing and priority in [GameSounds](../../Assets/Audio/Resources/GameSounds.asset). Unity plays a mono clip 3 dB quieter than a browser or an audio editor does, and the volumes there make up for it. To change a clip, edit the [script](../../Assets/Audio/Source~/clay_sounds.py) and run it from the project root with the [local Python environment](../Setup/Generated.md). It always writes the same files. Unity ignores its folder.

```powershell
python Assets/Audio/Source~/clay_sounds.py Assets/Audio
```

Playback comes from the [shared sound package](https://github.com/jose-villegas/unity-shared/tree/sound/v0.2.0/Packages/com.sharedkit.sound), touch from the [haptics package](https://github.com/jose-villegas/unity-shared/tree/haptics/v0.3.0/Packages/com.sharedkit.haptics).

[Documentation](../) · [Setup](../Setup/)
