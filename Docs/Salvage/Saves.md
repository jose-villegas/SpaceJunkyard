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
| Written over | By the next save | Only by the same game |
| Opened | **Continue** in the launcher | No screen for it yet |

**New game** asks first if the automatic save holds something that no save of the player has. Time alone does not count, only deals, orders, cargo and fuel (`OwnSaves.HoldsAsync`).

The files are in the folder `Games` of Unity's persistent data path (`GameStore`).

## A save that does not open

**Nothing that the player was not offered is ever written over.**

| Found (`StoredState`) | Offered | Before the next save |
|---|---|---|
| **Ready** | Yes | Makes way. If the slot has to be read again just before a save, as after a failed one, and holds a game the player was not offered, that game is copied first (`AutoSlot.PrepareAsync`) |
| **Older**: damaged, but the state before it is whole | That state | Set aside |
| **Damaged** | No, with the reason | Set aside |
| **Newer**: from a later version of the game | No, with the reason | Set aside |
| **Unfit**: a part is unknown, or the flight could not take it | No, with the reason | Copied byte for byte |
| **Unknown**: cannot be read now | No | Nothing is written until it can be read |

Copies made here are called `auto.kept-` with date and time.

## What is stored

[GameSave](../../Assets/Source/World/Saves/GameSave.cs) lists it all: money, clocks, ships, designs, stations, every cell, and the last 32 answers of the ledger. Settings and the draft in the yard are the player's and stay outside.

- **Numbers come back bit for bit.** `Exact` stores a double as a whole number, as text changes the last digits of some.
- **What parts can do is not stored.** A design holds its parts, and weight, tank and size are worked out from the parts of today. If a tank got smaller, the ship keeps what fits. Cargo stays, even beyond a smaller hold.
- **Stations are known by body, ring and slot** (`StationId`), never by entity. If one is gone, the order of a ship bound for it ends, and the cargo stays aboard. A trip that still waits for its first burn is dropped. One that has begun is flown to its end, with both burns. A station that is new starts as in a new game.
- **A ship that can no longer fly** is still loaded. It borrows what it lacks, ends a trip that has begun, flies to a habitat and waits there for a refit (`Grounded`).
- **Speed and pause are not stored.** A loaded game runs at 1×.

**Loading waits for the scene** until its stations are there. `GameRestore` first works out every design, and only then changes the world. So a save that fails there leaves the running game whole.

## Versions

`GameSaves.Version` is 2. **Version 1 is not read,** as its orders could be taken for others.

| Change | Version |
|---|---|
| A new field that may be zero in an older save, and whose loss harms nothing | Stays |
| A field that must not be read as zero | Up |
| A new number of an enum, a higher limit, anything an older build would drop or call damaged | Up |

- **Older saves are not converted.** Every step up ends the saved games of all players, unless the change also teaches the code to read the version before.
- **Never rename or reuse** a part ID, a station's place or an enum number.

**To store something new:** a field in `GameSave`, written by `GameSnapshot`, read by `GameRestore`, and checked by `GameSaves.FindProblem` for values no game can have. If the player would miss it, `OwnSaves.IsSameState` has to compare it. If it is news by itself, it belongs into `GameSnapshot.Mark`.

## Tests

| Change | File |
|---|---|
| What is stored, and that the flight goes on the same | `GameSaveTests.cs` |
| When it saves, the automatic slot, saves that do not open | `GameAutoSaveTests.cs` |
| The player's own saves, the question before a new game | `GameOwnSaveTests.cs`, `SaveQuestionTests.cs` |
| Telling that it cannot save | `SavingTroubleTests.cs` |

A new field needs a test that flies on with and without a save in between and compares both. `GameSaveTests.cs` has them for a trip, a pocket, a refit and an empty battery.

[Orbital salvage](README.md) · [Flight panels](Panels.md) · [Shipyard files](../Shipyard/README.md#blueprints-and-files) · [Documentation](../)
