# Flight panels

What the player sees and touches in flight, and how it stays apart from [the simulation](README.md). A drawing of the ship panel is in [Places and fuel](../Design/Places.md).

```mermaid
flowchart TB
    Sim["Simulation"] -->|"read once a frame"| Bridge["SalvageHudSystem"]
    Bridge -->|"events"| Panels["Panels, map,<br/>signs in space, sound"]
    Panels -->|"Request, RequestSpeed, BuyAgain"| Bridge
    Bridge -->|"CollectRequest, ShipLaunch"| Sim
```

**`SalvageHudSystem` is the only bridge to ships and orders.** Only whether saving works comes from elsewhere, from `AutoSaveSystem`. The bridge reads after the step is over and raises an event when a value changed. Panels never look into the simulation themselves. Under the yard it falls silent, and catches up when the yard closes.

## Where it lives

| On the screen | Types |
|---|---|
| **Everything together** | `SalvageHud`, with `SalvageHud.Refusals.cs` for reasons and `SalvageHudSaves.cs` for saving on the way out |
| **Money**, top left | `SalvageHud`, `NumberDrum` |
| **Ship**, bottom left | `ShipFrame`: `PanelHead`, `ShipCommands`, `ShipReadings`, `StationList`, `PanelSlide` |
| **Messages** above it | `ShipMessages`, `MessageList` |
| **Time**, top right | `TimeControls` |
| **Map** below it | `MapFrame`: `OrbitMap` and `MapStations` |
| **Fleet**, bottom right, from the first sale on | `FleetControls`, `FleetList`, `BuyQuestion` |
| **Paths and signs in space** | `OrbitGuide`, `SpaceMarks`, `LabelTaps`, fed by `TripPrediction` |
| **View** | `FlightCamera`, `FlightLook`, `FlightHands`, `CameraTracker` |

## Room on the screen

- **Every panel shrinks to its icon,** and the icon is what opens it (`IconToggle`). It never moves. The ship has a size in between: a line with the four commands, and above them a tab with its picture, its name and what it does. The commands have the same places for every ship and state.
- **The tab depends on the screen alone,** never on words. It runs from the rocket to the end of the panel. A long name ends in dots. What the ship does gets smaller letters instead, down to 11 points, and to 9 only on screens narrower than 530.
- **From one size to the next the clay slides** for 0.2 seconds (`PanelSlide`), with tab and picture, and turns round from where it is. Every curve of its edge keeps the panel's radius on the way. At rest nothing of that runs, and with less motion it is there at once.
- **A switch between two pages fills its row** up to the icon. A groove means choose one, and what acts at once lies on the panel itself.
- **[The yard](../Shipyard/Bench.md#panels) has the same icons and the same slide.**
- **The choice is kept between games,** apart for small screens, which are narrower than 1,000 or lower than 560 points. Which page a panel is on (`PanelFrame`) is the same on every screen.
- **One width for each side:** 206 points on screens narrower than 530, 276 on large ones, 236 in between. The left side has 224 on those in between that are narrower than 600 or lower than 320 (`PanelFrame.LeftSide`).
- **Whoever came last has the room.** On a small phone an open ship panel becomes a line while there is a message, and a tap on the rocket brings it back (`ShipRoom`). Map and fleet share the right side in the same way (`FleetControls.MakeRoom`).
- **Giving way changes no choice.** `IconToggle.GiveWay` keeps what the player had chosen.
- **An open list of stations is never taken away.** Messages wait.

## Sending a ship

A command opens a list and sends nobody. The arrow of a row sends the ship.

| Rule | Reason |
|---|---|
| An order is only sent if the row still shows what it did as the finger came down. If fuel, price or reason have changed, it shows the new offer and waits for another tap (`PlaceRows.Agrees`) | No surprise in the last moment |
| That fixes neither trip nor price. The trip is planned again when the ship leaves, and a depot bills on arrival for what the tank lacks then | The ship may have waited for energy |
| Figures follow four times a second, but rows change places only when the player sorts | Nothing jumps away under a finger |
| Fuel is rounded up, and for Collect and Sell it includes the way on to a depot | The figure decides whether the order works |
| A row out of reach stays, in grey | A missing row would explain nothing |
| Choosing a row draws the way in space and on the map | The player sees the trip before giving the order |
| **Rebuild** has no list and opens the yard at once | The ship is there already |

**What is grey says why.** A tap on it asks `TryOrderBlock` for the ship's reason and the row for that of the place. The ship's comes first, as no other place would help. If the reason is already in sight, such as the ship being busy, that place beats instead of a second message.

## Signs of trouble

- **One limit for all:** `RunningLow` calls fuel low from 20 % down. Energy is low from 20 % until it is back at 30 %, but only while work waits for it, as every long shadow drains the battery. A ship that has too little for its trip is short at any level.
- **Badges** come from `FleetShip.State`, for the rocket and the fleet alike: energy first, then fuel, then what the ship is doing. The fleet's icon shows the worst of the ships that are not in view.
- **The list of messages knows its height before the layout,** from its lines (`MessageList.Content`). A height read from the layout is rounded to pixels by where the list is, which would follow from it again, without end.
- **Messages** leave after 3 seconds and 0.06 for each letter, twice that for warnings and errors, in real time (`MessageTime`). Their reason still counts on the speech bubble.
- **What the open panel says already** is not said again as a message.

## Paths and signs

The same signs stand in space and on the small map:

| Sign | Means |
|---|---|
| Four corners | The pocket or berth the ship is bound for |
| Ring, in space with the flame at it, on the map with a small one in it | Where the ship leaves its orbit |
| Ring, in space with the clock at it | Where they meet |
| Orange arrow out of a ring | Which way the engines push there, and how much |
| Dashed path, amber path | The way of the ship, and that of its target |
| Flame, clock | Time until the engines start to leave, and until they start to arrive. While they burn, the time until they stop |
| **Pe**, **Ap** | Lowest and highest point of the orbit |

- **Long dashes are sunlight, short ones shadow,** for where planets and moons are now. A shadow can move before the ship gets there.
- **Both paths are cut from one set of points** and shorten as the ship flies. They are only worked out again when trip, light or bodies change.
- **Each of the two burns has a ring around its middle,** and both rings are the same (`MeetingRing`). See [below](#the-ring-of-a-burn).
- **In space the ring lies around the paths,** in the plane of the orbit and 33 points wide at any distance. In a low view it is raised, so that it never looks flatter than 1 to 4. The paths run over its far side and under its near side: the order of drawing decides that, not the depth. The map has a small round ring.
- **The clock stands above the ring where there is room,** and its line ends in the middle. When it moves aside, it turns around the ring instead of moving straight across it.
- **Tip and line always come out of the first sign,** on every side: the target, Pe or Ap, or else the clock or flame alone. That sign runs on the circle, and what belongs to it stands on its side away from the point. Above or below the point it may lean either way. So the line never runs behind another sign of its label. Pe or Ap joins the clock or flame within 10 points and leaves beyond 14. It takes over the place on the circle, and the rest folds out beside it.
- **What is covered turns dark and does not go.** That is the part of the ring, of the corners or of a dot behind a planet, a ship or a station, and the part of a path behind a planet. Only the small direction marks still turn dark as a whole, and only behind a planet. Labels stay as they are. For the paths, [the shader of a planet marks its pixels](../Clay/README.md#what-the-shader-of-a-planet-has-to-write).
- **The target never covers its own corners.** `TargetCorners` draws them as near as its front: the reach of a pocket's debris, or of the station beside a berth. There is one exception: while the ship is seen flying in before them, they go back to just behind its hull, so that it covers them, and then debris or a station in front can too. Not when the station beside the berth hides the ship. Once they have met, the corners are at the front again, and at the end of the burn they open around the ship. Both changes take 0.2 seconds of real time, also in a pause (`UiMotion.Middle`).

Flight, map and yard use the same pointer and circular motion (`LabelPointerInk`, `LabelCircle`). A label follows its point, with a straight piece of line after the tip. It turns and changes distance in real time, including in a pause. The yard points to the selected part or to a card that was held.

**The line closes on a small dot,** 3.2 points wide inside its dark rim. Only at Pe and Ap, which are dots already, does it add none: there the line has a round end that reaches 0.6 points past the edge of their dot, so it closes without a gap where the dot is dark. **The dot of a clock or a flame sits in the middle of its closed ring.** As the ring opens, the line draws back to its edge and loses the dot. With the engines on it ends just before the ship, so nothing lies on the ship, and near the target just outside the corners. It stays there while its label fades. The line of a flame that has taken the letters of Pe or Ap ends at their dot while the ring is closed, and its own dot shrinks away on the way. Line and dot are one outline, so they fade without a seam.

### The ring of a burn

```mermaid
flowchart LR
    Closed["Closed"] -->|"3 s before the ship<br/>folds or turns"| Opens["Opens: gap and arrow"]
    Opens -->|"ignition"| Ship["Its label goes<br/>over to the ship"]
    Ship -->|"the ship is at<br/>its middle"| Gone["Widens and fades"]
    Opens -->|"no trip any more"| Closed
```

- **The arrow** points where the engines push, along the orbit. Its length is how much they change the speed, on one scale for both burns and every trip: most are 16 to 38 points long, and none is shorter than 11 or longer than 40.
- **It opens over 3 seconds of real time,** so early that it is open when the ship begins to fold or turn. At 20x that is one minute of the game before, at 120x six. With less time left it starts at once and is open at ignition, but never takes less than 0.25 seconds. Once begun it goes on, also when the time runs slower.
- **Three values decide when:** `OpenSeconds`, `OpenLead` and `LeaveLead` in `MeetingRing`. The last one is how long before the middle of the burn the ring goes, and is 0.
- **The stage comes from the ship** (`SalvageHudSystem.Flight`), not from the trip that is drawn, which may only be looked at. A later stage than the ring's own also counts as passed, as a long step can skip the burn.
- **Any other end is no arrival.** When the trip is lost or another ship is chosen, the ring closes and fades where it is. Planned anew it glides over to a place within 24 points. The labels of the new trip stand at their own places at once.
- **The label stands beside the arrow,** on one side for the whole burn. From the opening to ignition its number also stays on its side of the sign, as long as it has room there. The clock of the second ring turns into its flame as the ring opens, with the same number, as both count to ignition. If the burn is over before the label has reached the ship, as at 120x, it still goes there and only then fades.
- **Never both open at once.** On one orbit both burns share a place, so the second ring comes when the first is gone, and the clock leaves while the first is open.
- **With less motion** the ring fades out, changes out of sight and fades in again. The label goes at the ring and comes at the ship.

**In flight a label stays near its point,** also while the own ship covers that point (`LabelSeats.Search`):

- **It turns to free sky around its point.** With none at its usual distance, about 50 points from the target and 40 from the ring, it rests over the ship there instead of going farther out. It goes back once there are 12 points of sky more than it needs, so it does not go to and fro at the edge.
- **The ship counts as the square around its ball** (`ShipExtent`). A turn does not change that, and a wing that sweeps past hardly does, so they move no label.
- **The ring that a flame has left counts like the ship,** and Pe and Ap never rest on it.
- **Panels and other labels are never covered.** Where they are in the way, it goes up to 34 points farther out. Only squeezed between them, the label of the target or the ring goes on, up to 165 points. It glides back in once there has been room nearer to its point for 0.3 seconds.
- **The arrow is for a target beyond the edge or under a panel,** and for one so squeezed between panels that no place is left.

**In flight a label does not turn across one that ranks before it** (`LabelSeats`, in the order target, clock, burn, Pe, Ap):

- **It stays or turns where the way is free.** If the short way round is not, it takes the other one, which also has to be free of panels. Where a label ranking before it moves in and they already overlap, it may turn out of the overlap.
- **With no way free it first looks up to 34 points farther out,** then fades out, changes its place unseen and fades in, 0.15 seconds each.
- **One clock is shown while a trip is counted.** It joins the target as soon as the meeting point is within 6 points of the corners, or of the arrow of a target beyond the edge, because no line could end there without crossing them. It leaves again 4 points farther out. The label that takes over has the clock from the same frame on. It is missing while the second ring is open, as its flame counts the same time, on one orbit also while the first is, for a moment in the middle of a fade over, and while a target squeezed between panels has no room for it. The map still counts.

Flight labels and numbers on the map plot shrink evenly toward their beads and fade with their marks over 0.15 seconds (`LabelPresence`). In flight a departing label still follows its point while it can be projected, but frees its seat and stops accepting taps immediately. At the edge the target keeps its label while the corners and arrow trade places; a four-point return margin prevents flicker. With reduced motion, only opacity changes as a label comes or goes.

## The view

- **It never touches the simulation** and runs in real time, so it works the same in a pause and at 120×.
- **Two frames.** The usual view stands still in space and the ship turns under it. Once hands turn or move it, it keeps its angle to the ship all the way round (`CameraTracker.Rides`), until two taps, **Home** or a tap on the ship's picture. A zoom changes neither.
- **Only hands turn the view.** Another ship keeps the angle, unless the planet would hide it and no hand holds the view.
- **The camera stays out of the planet.** Where it comes between, a turn gets heavier and the camera slides along it.
- **Limits follow the ship and the ring of stations** (`FlightView`): near enough for any ship to fit, far enough to see the whole orbit and all stations.
- **Two fingers either zoom or move,** until one is lifted. A finger that lands in space takes over those on buttons, so a pinch never presses one.

| Keys | |
|---|---|
| **Space**, **1** to **3** | Pause, speed |
| **+**, **−**, wheel | Zoom |
| **Home** | The usual view |

## To extend

**A panel:** an icon with the class `fold`, an `IconToggle` with a key of its own, and `PanelFrame` if it has pages. Then decide with whom it shares its side of the screen.

**A command:** a button in `ShipCommands`, its title in `StationList`, its reason in `SalvageHud.Refusals.cs`, and its words in every file of [Localization](../../Assets/Localization). [The order behind it](README.md#to-extend) comes first.

**A message about the ship:** a line in `ShipMessages`. Check first whether the panel already says it.

## Tests

| Change | File |
|---|---|
| Sizes and pages of the ship panel | `ShipFrameTests.cs` |
| Its tab, its width and its slide | `ShipRowTests.cs`, `FaceShapeTests.cs`, `PanelHeadTests.cs` |
| Lists of stations | `StationListTests.cs`, `PlaceRowsTests.cs`, `MapFrameTests.cs` |
| Reasons for grey buttons | `FlightRefusalTests.cs` |
| Messages, low fuel and energy | `MessageListTests.cs`, `MessageTimeTests.cs`, `LowPulseTests.cs` |
| Fleet | `FleetListTests.cs`, `ShipyardFleetTests.cs` |
| Paths and numbers of the map | `TripPredictionTests.cs`, `OrbitBeadTests.cs`, `OrbitBeadPanelTests.cs` |
| Rings, corners, dots and labels in space | `MeetingRingTests.cs`, `SpaceMarkTests.cs`, `MeetingMarkTests.cs`, `TargetCornerTests.cs`, `LabelSeatsTests.cs`, `LabelWayTests.cs`, `LabelOverShipTests.cs`, `LabelTapTests.cs` |
| View and hands | `FlightViewTests.cs`, `FlightTurnTests.cs`, `FlightLookTests.cs`, `FlightZoomLimitTests.cs` |
| Whether all of it fits | `FlightPanelTests.cs`, `PhoneSizeTests.cs` |

Some of these files belong to [one class with many files](../Setup/README.md#verify).

HUD icons: [Lucide](https://lucide.dev/) 1.94.0 · [License](../../Assets/StreamingAssets/Lucide-LICENSE.txt)

[Orbital salvage](README.md) · [Saved games](Saves.md) · [Sound](../Sound/) · [Documentation](../)
