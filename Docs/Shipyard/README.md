# Shipyard

Where a ship is designed, checked and paid for. The scene is [Shipyard](../../Assets/Scenes/Shipyard.unity). It opens for a new game, and on top of a paused flight for a refit.

```mermaid
flowchart TB
    Data["Catalogue and part files"] --> Draft["Design on the bench<br/>ShipDraft"]
    Draft --> Clay["Clay on the screen<br/>ClaySurface"]
    Draft --> Check["Check on the workers<br/>ShipCheck"]
    Check --> Verdict["Verdict<br/>ShipInspection"]
    Verdict -->|"new game"| Launch["ShipLaunch"]
    Verdict -->|"docked ship"| Refit["ShipRefit"]
    Launch --> Ledger["LedgerSystem<br/>pays or refuses"]
    Refit --> Ledger
```

| To change | Read |
|---|---|
| What a part is, what it looks like, where it may stay | [Parts](Parts.md) |
| What a design is worth, and what stops a launch | [Figures](#figures-of-a-design), [Launch](#what-stops-a-launch) |
| Refits and files | [Refit](#refit), [Blueprints](#blueprints-and-files) |
| Hands, keys, panels, the view, the dock | [The bench](Bench.md) |
| The hall around the ship, its parts and its bake | [The yard from parts](Yard.md) |
| How clay is made | [Clay workshop](../Clay/) |

## Where it lives

| Job | Types |
|---|---|
| **The design**, without any screen | `ShipBlueprint`, `ShipDraft`, `ShipSpecs`, `ShipCatalog`, `Economy` |
| **Judging it** | `ShipCheck` with `ShipAttachment`, `WingClearance` and `ShipBalance`; `FirstTrip`; `ShipInspection` |
| **The scene** | `Shipyard`, one class in several files: hands, handles, refit, look, cheats |
| **Panels** | `ShipyardHud`, `YardPanel`, `YardVerdict`, `MessageBox`, `PartsFilter`, `PartsCount`, `DesignList` |
| **Files** | `DesignWrites` queues changes, `DesignLibrary` in `ShipFile.cs` checks them, `ShipBlueprintFile` reads and writes |

## Figures of a design

**Nothing derived is ever stored.** A blueprint holds parts and places. Price, weight and abilities are added up from the [catalogue](Parts.md#the-catalogue) each time by `ShipSpecs`:

| Figure | How parts add up |
|---|---|
| Price, dry weight, cargo, fuel, energy, sunlight charge, drain in shadow | Sum |
| Burn time, time to collect a piece | Side by side: two boosters of 16 s need 8 s |
| Time to fold the panels | The slowest one |

- **Burn time** then follows from the balance: `ShipBalance` throttles the engines until they push without turning the ship, and a throttled engine counts for less.
- **Engines lean their push** where no throttles alone find a balance, by up to 10 degrees and by as little as will do (`Throttles`, `ShipBalance`). A booster a little beside the centre of mass then still flies. Ships that balance without it keep straight engines. The part itself never turns: only the push and its flame do. One setting of throttles and leans has to hold for full and empty tanks and holds. The leans follow from the design, so they are not saved.
- **Burn time, weight and flights are shown for a full tank and a full hold,** the heaviest the ship gets. Boosters are rated for 9.6 t, which is Mochi with a full tank and an empty hold.
- **Balance marks** show that same full load: a quartered ball at its centre of mass, a line toward the empty centre when it extends beyond the ball, and an arrow pointing where the engines can push together. Its length follows the balanced push; a dot or cross shows it pointing towards or away from the viewer.
- When a ship has engines but no balanced push, an error-coloured arrow shows the full-throttle line, with a short link from the ball to the closest point on that line. If opposing engines cancel, the ship would mainly twist, or a gap at full load would not explain the error, smaller arrows show what each engine is doing. These are construction guides: the launch check still decides whether one set of throttles and leans works at all four loads.
- A balanced ship with several working engines gets an arrow from each engine's nose as well as the common arrow through the mass. Each engine arrow is proportional to the throttle used for its flame and points along the leaned push. With just one working engine, the common arrow suffices. A quiet hollow ring marks zero throttle. Opposed engines on an unbalanced ship instead show the directions they would push at full throttle.
- The button beside full weight cycles between **when using tools**, **always** and **off**. The first state keeps the marks up while a part is held or selected, or while the balance error is shown. Tapping the error overrides Off until a settled check clears the balance error or the error is tapped again; the view turns to show a hidden gap or direction only on that tap. The preference is shared by the new-ship yard and refits. Marks sit above the clay and behind the handles and do not receive input.
- Full weight and burn time have a row each. In a refit, the previous weight appears above the current one. The file buttons stay below the scrolling figures, except on the smallest layouts, where they scroll with them.

`YardBalancePreview` reads the draft without changing its specs. It updates the centre as a held pose changes and omits loads that are not attached. It schedules at most one `ShipBalanceJob` for the preview and skips a search if the engines are unchanged and all four load centres moved less than 0.02 yard units since the last search. Released designs use the normal `ShipCheck` result.

What the marks show is kept apart from that answer. `YardBalanceTrail` follows it with one damping that covers 95 % of the way in 0.2 s from 20 frames per second, and stays at the last answer while the next is worked out. So a drag is one motion, and an arrow grows or fades only when it really comes or goes. A drag along the limit changes to the error marks and back only once the reason has held for 0.3 s; a finished check counts at once. Only drawing reads the trail: messages, the launch check and the view turned by a tap on the error use the exact answer. With reduced motion the marks jump to each new answer instead of gliding, and the error marks still wait 0.3 s. Another ship starts afresh.
- **Flights** is the range of a full tank with a full hold, divided by a reference transfer: the change of speed from the parking orbit to the first ring. **< 1** means that the tank falls short of that transfer. It does not say whether the ship may launch: `FirstTrip` works that out on its own.

| Design | Price | Cells | Full weight | Flights |
|---|---:|---:|---:|---:|
| Mochi, the reference | $800 | 24 | 12 t | 3 |
| With a second tank | $950 | 24 | 14.4 t | 6 |
| With the large hold instead of the standard one | $950 | 40 | 14.2 t | 2 |

A new game starts with $1,000, so it can have one of the two upgrades, not both. `ShipDraftTests` holds these prices and flights. Each further tank adds fewer flights, because the ship carries that fuel too (`WeightTests`).

**To tune:** [Economy](../../Assets/Settings/Economy.asset) has the starting money, the price of a cell, the weights and the exhaust speed. Prices and abilities of parts are in the catalogue.

## What stops a launch

`ShipInspection.State` holds the order of the reasons, the worst first:

| Order | Reason | Known | Launch |
|---|---|---|---|
| 1 | **Not attached:** a part does not reach the hull, directly or through others. The yard shows it see-through | After the check | Grey |
| 1 | **Solar wings have no room** for the mast or the panels | After the check | Grey |
| 1 | **No balanced push:** no direction in which the engines push without turning the ship. Tanks and holds may be full or empty | After the check | Grey |
| 2 | **Too expensive** | At once | Grey |
| 3 | **Something is missing:** booster, tank, solar wing, collector or hold. The battery must hold two ignitions, 20 units | At once | Grey |
| 3 | **Not enough fuel.** A full tank has to do for the way to every pocket, and from every depot for a sale with a full hold and for a next pickup, each time with enough left to reach a depot (`FirstTrip`) | After the check | Grey |
| 3 | **A refit could not reach a depot** with the fuel and cargo aboard | After the check | Grey |
| 4 | Still checking | | Dots |
| 5 | None | | Green |

- **[Messages](Bench.md#panels) lists every reason,** the worst beside its icon (`YardVerdict`). Launch is only grey, and a press on it opens them.
- **A missing engine partner is no mistake.** The balance is only reported once nothing else is missing, so a half-built ship is not called wrong.
- **One check runs at a time**, on worker threads. A change stops the one under way, and only the newest design is judged. A part in hand is not checked until it is let go, and only shows by itself whether it holds.
- **Launch may be pressed early.** The press waits for queued parts and the check. A design edit cancels it; placing parts already in the queue does not. Opening a question cancels a Launch that is waiting for parts.
- **Then it waits for the clay** of the last edit, but not for the lighter mesh. Money moves only after that.
- `FirstTrip` tries every debris pocket as the first one, because the player may leave at any time. **It has a copy of the ring:** nine stations at radius 44. `ShipyardTests` compares it with the real scene, so both change together.

**Who decides.** The yard asks, and `LedgerSystem` pays or refuses. It looks again at equipment and money, and for a refit also at the berth, the fuel and the cargo. **Three things are caught only by the yard:** loose parts and blocked wings, as the ledger knows no clay, and for a new ship also too little fuel for the first trip. Any new way to buy a design has to run `ShipCheck` and then `ShipInspection.Judge`, which looks at the fuel.

A launch from the yard always starts a new game. The blueprint, its clay and the money left over go to SampleScene with it. A second ship is bought in flight instead, as a copy of one that already flies (`ShipLaunch.RequestTwin`).

## Refit

**Rebuild** on the ship's panel opens the yard on top of the flight (`RefitBay`). As long as it exists, the simulation stands still.

| Rule | Reason |
|---|---|
| At any habitat berth with an empty hold, power, a design and no open order (`RefitBay.Admits`) | A new ship can refit before making a sale; a fuel depot cannot refit it |
| The price of the old parts counts towards the new design, but never turns into cash (`YardBudget`) | Parts can be replaced, not sold |
| Moving parts and changing joins is free | Only the list of parts has a price |
| One paid design for each visit | `RefitBay.Paid` remembers it |
| The tank keeps its share of fuel, the battery its charge, up to the new size | Swapping parts back and forth must not make fuel |
| A hold may not get smaller than the cargo in it | Cargo never vanishes |

- **Cancel** changes nothing. **Reset** goes back to the ship that arrived.
- Cost shows what the refit costs. Cargo and flights show the old value, an arrow and the new one.
- A ship with 128 parts is full: one has to go before another fits.
- **A ship without a blueprint cannot be refitted.** That is the Mochi of a SampleScene opened directly, which keeps its own model and settings.

`ShipRefitTests` holds these rules in a small world, `ShipyardRefitTests.cs` in the real scenes.

## Blueprints and files

A `ShipBlueprint` has a version, a name, how far soft clay flows, the join for new parts, and the parts: ID, position, rotation and join. [Copies](Bench.md#copies) share a `Group` number. Once one of them was removed, the others also store how many places their ring has and which one is theirs (`Ring`, `Slot`). [Mochi.json](../../Assets/Ships/Mochi.json) is the reference. The clay workshop does not read blueprints.

| Limit | Value | Reason |
|---|---|---|
| Parts | 128 with the hull | The fixed lists of the clay and the check hold 127 more |
| Middle of a part, from the hull's | 5.6 along, 5.5 across, 2 up or down | The build area. The camera frames it |
| Name | 61 bytes in UTF-8 | The flight keeps it in a `FixedString64Bytes` |
| File | 128 KB, 64 levels deep | A damaged file must not use up the memory |

**Versions.** The number is 2, and a design of any other version does not open. Raise it with every change of what is stored and with every higher limit, except for a new field whose zero means the same as before. Designs need not survive an update until the game is out.

- Copies are such an exception: a `Group` of 0 is a part that stands alone, as all did before. Numbers that make no sense count as a full ring.
- Designs with the old pair of wings, `solar.wings`, no longer open, whatever their version.

**Saving** keeps personal designs in `Ships/Designs/<id>.json` across games. Each file holds one blueprint, including its display name. The number of designs is unlimited. `Ships/draft.json` and its temporary file are ignored. Mochi is built in and has no bin.

1. Names are trimmed, normalized to NFC and compared ordinally without case. Blank names, control characters, line breaks and names over 61 UTF-8 bytes are refused. Mochi is reserved. The first Save opens the name (`NameView`). If the ship still has the name it came with and a design already uses it, the field proposes the next free number, starting with Mochi 2 for the example.
2. Save snapshots the bench, even if unfinished or too expensive. It updates the opened ID without a question, or creates one for an unsaved ship once its name is confirmed. A single worker orders name checks with writes. A busy file can hide a name, so new names wait until it can be read. Save keeps the name in the file, also one that Rename wrote just before. Rename changes only that name, so edits on the bench still need Save, and it refuses a name in use. A name that cannot be used makes its buttons flat, and a tap says why. The name view belongs to one design and closes when another comes to the bench, as by Undo. Save as new writes the bench to a new file and leaves the old one as it was last saved. While the typed name belongs to another design, Rename is flat and Save as new reads Replace, and a question comes before it is replaced. Replace and delete check the selected file again against its displayed revision.
3. The worker flushes a sibling temporary file before renaming it into place. Deletion renames the file out of the list first. Temporary files left after interruption are discarded. The saving sign follows completion; an error can reach the next screen.
4. Listing and opening wait for earlier writes. Open lists committed files after Mochi. The scan reads names from the first 512 bytes, looking farther only if needed. Larger lists are scanned on a worker. `DesignList` builds rows near the viewport and checks those files for newer versions, missing parts, damage or busy files. A design that cannot be opened is grey and says why; a tap looks at its file again. A busy file has no bin. The list opens at the design on the bench, and choosing that one only closes the list. The mark follows the ship while the list is open, as with Undo. Leaving changes that were not saved asks first (Save, Cancel, Don't save). Changes are measured against the ship as it was last opened or saved (`DesignHome.Differs`). Parts that still look for a place get it first, so Undo brings them back. The other design opens only after the save succeeded, and that save cannot replace it. Leaving the list meanwhile keeps the ship on the bench, and the save goes on. A design whose file changed behind the question does not open, and the list shows it anew. Deleting the current design leaves the bench unsaved. Each step of Undo knows its design (`DesignHome`), so going back past an opened design never saves one ship over another.

Saved games keep their own copies: see [Saved games](../Salvage/Saves.md#what-is-stored).

**Size in flight.** A ship whose clay reaches more than 1.5 flight units from its centre waits that much farther ahead of a station (`StationBerth.Dock`). The feet of its wings count, masts and panels do not. Mochi keeps the usual berth, and so does every design that fits the old area of 2.8 by 2.75, give or take 0.13 for parts in its corners.

## Tests

| Change | Run |
|---|---|
| Prices, weights, abilities | `ShipDraftTests`, `ShipLaunchTests`, `WeightTests` |
| Engines and balance | `ShipBalanceTests`, `EngineLeanTests`, `CentreOfMassTests` |
| Yard balance marks and repair controls | `YardBalanceTests`, `YardBalanceTrailTests`, `ShipyardBalanceTests.cs` |
| Loose parts, joins | `ShipAttachmentTests`, `PartJoinTests` |
| Where a part in hand and its copies stop, wait and stay | `HandSeatTests`, `HandStayTests`, `ShipyardSeatTests.cs` |
| Room for the wings | `ShipLaunchTests`, `PanelSpaceTests` |
| What a part carries along | `ShipCarryTests` |
| Limits, large ships | `BigShipTests`, `LargerAreaTests` |
| Files | `ShipBlueprintTests`, `ShipFileTests` |
| Panels of the yard, their icons and answers | `ShipyardPanelTests.cs`, `ShipyardPartsRowTests.cs`, `ShipyardLaunchTests.cs` |
| The yard as a player uses it | `ShipyardTests`, [one class in many files](../Setup/README.md#verify) |

[Documentation](../) · [Parts](Parts.md) · [The bench](Bench.md) · [Clay workshop](../Clay/) · [Orbital salvage](../Salvage/)
