# Saved games

A game goes on exactly where it stopped, and **no time passes while it is closed.** The code is in [World/Saves](../../Assets/Source/World/Saves), and `AutoSaveSystem` decides when.

```mermaid
flowchart TB
    World["Running game"] -->|"GameSnapshot"| Save["GameSave"]
    Save -->|"AutoSlot"| Auto["auto"]
    Save -->|"OwnSaves"| Own["save-1 and so on"]
    Auto -->|"checked by GameSaves"| Restore["GameRestore"]
    Restore --> World
```

## When

| Moment | Saved |
|---|---|
| A deal or an order is new | At least 5 seconds after the last attempt |
| Only time has passed in the game | 30 seconds after the last attempt |
| The app is left, paused or closed | At once |

- **Never between money and goods.** While a deal waits for its answer or a paid ship is not there yet, `GameSnapshot` says `Settling`, and the next step is tried.
- **Two failures in a row** bring up **Can't save**, until a save works again. One alone is not told, as another program may hold the file for a moment.
- **Not saved at all:** a game after a cheat that lends money or changes the flight, and a flight opened directly in the editor, whose ship has no design.

## Two kinds

| | Automatic | The player's own |
|---|---|---|
| Name | `auto` | `save-` and a number |
| How many | One | Ten |
| Written | By itself | When the player answers **Save** before a new game |
| Written over | By the next save | By the same game. One that is damaged or of an earlier version makes way once its place is needed |
| Opened | **Continue** in the launcher | No screen for it yet |

**New game** asks first if the automatic save holds something that no save of the player has. Time alone does not count, only deals, orders, cargo and fuel (`OwnSaves.HoldsAsync`). It also asks if the automatic save cannot be read, after one more try (`Launcher.StartNewGame`).

**The menu is there before anything is read.** A worker reads the automatic save and then the player's own. Until then a button shows dots and remembers a tap, and **Settings** works (`TheMenuShowsWhatIsStillLoadingAndSettingsWork`).

- **Both wait for the part tables,** which come behind the first picture on the way through the studio scene (`GameOpening.LoadParts`). **Continue** also waits for the ships.
- **Without a file of the automatic save** there is no Continue, and Play waits only for the parts. `GameStore.MayHoldGame` only decides what the menu shows, never what may be written (`OnlyAStoredGameMakesTheMenuExpectOne`).
- **A store that has not answered after 10 seconds** no longer holds up New game, which then asks as for a save that cannot be read. That save stays, even if the answer still comes (`AfterTenSecondsANewGameGoesOnAndTheSaveStays`).
- **An abandoned automatic-slot read** can still be running in storage. Pause does not join it, and flight waits for it to clear before trying the slot again. If storage keeps refusing, even on a fresh install, flight says it cannot save. A read of the player's own saves does not hold up the automatic slot. Pause still flushes writes already started.
- **The backdrop** starts as plain sky. A sky-coloured layer behind the menu fades away when the 3D picture is ready, without holding up either button. With reduced motion the picture appears at once.

The development cheat menu (**Checked** or **Debug** managed code) has a **Loading** group. Each choice is kept between starts. `-loading all=5s` or `-loading ships=5s,backdrop=never` overrides those choices for one run. `-fresh` uses a separate temporary directory and in-memory settings. These arguments work only in development builds. The startup log records these choices; use a run with all cheats off for timing measurements.

`LoadingSign` keeps one non-interactive panel above the other screens, eight points from the top left of the safe area. Loading and automatic saves appear after 0.4 seconds; saves the player asks for appear immediately. Successful jobs finish with a badge after at least 0.6 seconds of dots. A failure fades without a badge. The first appearance spells out the sign; only after the word has been visible for 2.5 seconds is it marked as seen. The panel and its real-time animation survive scene changes without delaying input.

The shared `Question` card puts Save, Cancel and Don't save in that order. Cancel starts with focus. The launcher finds a destination while it checks whether the player already has this state; if none is available, the question says why. Save queues the old state and opens the yard immediately. `PreservedGame` prevents the next automatic save from replacing the old state until its own write is confirmed. A failed write is retried in flight and on pause. If it never works, the old game remains the automatic save. An unreadable slot has only Cancel and New game.

The yard and flight warn while a failed Save first write blocks the new game's automatic save. The warning survives edits and other storage messages and clears when the old game is stored.

The files are in the folder `Games` of Unity's persistent data path (`GameStore`).

## A save that does not open

**The automatic save is only written over once the player was offered it or gave it up by starting a new game.** Nothing is copied or set aside: until the game is out, a save need not survive an update. But one that cannot be read at the moment may be fine, so that one stays.

| Found (`StoredState`) | Offered | What becomes of it |
|---|---|---|
| **Ready** | Yes | The next save takes its place |
| **Older**: damaged, but the state before it is whole | That state | The next save takes the place of the damaged one |
| **Damaged**, or of an earlier version | No, with the reason | Stays until the first save of a new game |
| **Newer**: it, or the state before a damaged one, is from a later version of the game | No, with the reason | Stays until the first save of a new game |
| **Unfit**: a part is unknown, or a design cannot be built | No, with the reason | Stays until the first save of a new game |
| **Unknown**: it, or the state before a damaged one, cannot be read now | No | Stays, even if the player starts a new game. That one cannot save itself while the file is there |

- **Giving up counts for one state only.** `AutoSlot.GiveUp` hands the store the very answer that the launcher showed. If another copy of the game has stored something since, that stays and the save fails (`WhatAnotherCopyOfTheGameStoresStays`).
- **A state that can be read stays until the new one is on the disk,** so a full disk costs nobody a game (`WhatIsStoredStaysUntilTheNextGameIs`).
- **A slot that is not free is read again before each save** (`AutoSlot.PrepareAsync`). It is free once nothing is stored there. A game that shows up there was never offered, so it stays (`AGameNobodyCouldReadAtTheStartStays`).
- **A game that the flight could not take** leads back to the launcher, which says so and offers only a new one. The refusal belongs to that one state, by its revision (`GameLoadSystem.Refused`, `AGameThatFailsInTheFlightComesBackWithTheReason`).
- **One of the player's own saves** makes way for another game only when all ten places are taken, the store calls it `Unreadable`, that is damaged or of an earlier version, and no previous state is returned (`OwnSaves.GiveUpUnreadableAsync`, `OnlyAnUnreadableSaveMakesWayOnceItsPlaceIsNeeded`). A previous state that is returned protects its save, even if the game cannot build its ships. So does one that is of a later version or cannot be read now (`ADamagedSaveKeepsItsPlaceWhileTheOneBeforeItMayBeGood`).

## What is stored

[GameSave](../../Assets/Source/World/Saves/GameSave.cs) lists it all: money, clocks, ships, designs, stations, every cell, and the last 32 answers of the ledger. Settings and the draft in the yard are the player's and stay outside.

- **Numbers come back bit for bit.** `Exact` stores a double as a whole number, as text changes the last digits of some.
- **What parts can do is not stored.** A design holds its parts, and weight, tank and size are worked out from the parts of today. If a tank got smaller, the ship keeps what fits. Cargo stays, even beyond a smaller hold.
- **Stations are known by body, ring and slot** (`StationId`), never by entity. If one is gone, the order of a ship bound for it ends, and the cargo stays aboard. A trip that still waits for its first burn is dropped. One that has begun is flown to its end, with both burns. A station that is new starts as in a new game.
- **A ship that can no longer fly** is still loaded. It borrows what it lacks, ends a trip that has begun, flies to a habitat and waits there for a refit (`Grounded`).
- **Speed and pause are not stored.** A loaded game runs at 1×.

**Loading waits for the scene** until its stations are there. `GameRestore` first works out every design, and only then changes the world. So a save that fails there leaves the running game whole.

## Versions

`GameSaves.Version` is 4. It records the ship's attitude through a turn (`TurnFrom` and `TurnTrim`). **No other version is read.** Earlier campaigns require a new game; the yard blueprint format stays the same.

| Change | `GameSaves.Version` |
|---|---|
| A field is new, gone, renamed or of another type | Up |
| Another number of an enum, another limit | Up |

- **A test holds the list of all fields** (`EveryStoredFieldBelongsToItsVersion`). It fails with every change of them: raise the version first, then write the new fields there.
- **Ships have a version of their own,** [ShipBlueprint.CurrentVersion](../Shipyard/README.md#blueprints-and-files), as the yard stores designs too. It goes up as well, unless zero in the new field says what is true of every older design.
- **Older saves are not converted** until the game is out. Every step up ends the saved games of all players.
- **Never rename or reuse** a part ID, a station's place or an enum number.

**To store something new:** a higher version, a field in `GameSave`, written by `GameSnapshot`, read by `GameRestore`, and checked by `GameSaves.FindProblem` for values no game can have. If the player would miss it, `OwnSaves.IsSameState` has to compare it. If it is news by itself, it belongs into `GameSnapshot.Mark`.

## Tests

| Change | File |
|---|---|
| What is stored, its version, and that the flight goes on the same | `GameSaveTests.cs` |
| When it saves, the automatic slot, saves that do not open | `GameAutoSaveTests.cs` |
| The player's own saves, the question before a new game | `GameOwnSaveTests.cs`, `SaveQuestionTests.cs` |
| Telling that it cannot save | `SavingTroubleTests.cs` |

A new field needs a test that flies on with and without a save in between and compares both. `GameSaveTests.cs` has them for a trip, a pocket, a refit and an empty battery.

[Orbital salvage](README.md) · [Flight panels](Panels.md) · [Shipyard files](../Shipyard/README.md#blueprints-and-files) · [Documentation](../)
