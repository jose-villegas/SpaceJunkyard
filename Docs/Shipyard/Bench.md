# The bench

How hands, keys and the view work in the [yard](README.md), and the dock behind the ship. A design starts as a bare hull with its battery and radio. Mouse and touch arrive as the same pointers, so buttons and bench never both react.

## Hands and keys

| Input | Result |
|---|---|
| Drag a card from the parts | The part stands where the finger points |
| Tap a card | It gets the [first good place](Parts.md#a-tapped-part) |
| Long press on a card, or a mouse that rests on it | Only [names](#names) it. The card itself shows the one thing the part adds, and its price |
| The filter above the cards | Shows one kind of part. The same kind again shows all |
| The count beside the filter | How many of a part the list gives at once: 1, 2, 3, 4 or 6. See [Copies](#copies) |
| Drag a part, or slide anywhere while one is chosen | Moves it over the clay, by the way the finger goes, so nothing has to cover it. Only in **Place** |
| Let go of a part | It [stays there](Parts.md#how-a-part-stands), also in the air, see-through until it holds again. Where it would be too deep, it waits at the last place that fitted |
| Tap another part; tap anywhere else, or the part itself | Chooses that one; lets go |
| Drag a part back to the open parts, or **Remove** | Takes it off with what hangs on it. Its [copies](#copies) stay. A new part that was never let go is not placed at all, and neither are its copies |
| Drag empty space | Turns the ship, also to its underside. In **Place** only with no part chosen |
| Two fingers | Zoom or pan, whichever comes first, until one is lifted |
| Double tap on empty space, **Home** | The first view |
| Wheel | Zoom. With a part in hand, how deep it sits. With an arrow or a ring in hand, the part goes up or down |
| Right or middle mouse button | Pan |
| Arrow keys, **Page Up**, **Page Down** | Every arrow and ring. A press moves the part by 0.05 units or turns it by 15° |
| **Delete** or **Backspace**, **Ctrl+Z** | Remove, Undo |
| **Esc** | Closes what is open, such as the list or a question |

## Panels

Every panel shrinks to its icon, and the icon never moves. It uses the parts of [the ship's panel in flight](../Salvage/Panels.md#room-on-the-screen): `IconToggle` remembers the size, apart for small screens, and `PanelSlide` moves the clay. `YardPanel` joins the two, and `ShipyardPanels.cs` holds what the panels have to do with each other.

| Side | Panel | Shut, its icon shows |
|---|---|---|
| Left, from the top | **Parts:** filter, copies, Sculpt, the cards | |
| | **Edit:** Soft joins, Undo, Remove | |
| | **Tools:** Place, Offset, Turn | The tool in use |
| Right, from the top | **Design:** name, figures, Open, Save, Reset | The money left |
| | **Messages:** what the design still needs. Gone while there is nothing | How many, and the worst |
| | **Launch** | Whether the ship is ready or still checked |

- **One width for each side:** 214 and 264 points on large screens, 206 on both sides on phones, 184 below 530. The first panel takes the height the others leave, and it does not grow when they are shut.
- **Design starts shut on the smallest phones only.** All else starts open.
- **What acts at once lies on the panel itself,** in equal cells with the gap to the edge between them. A groove means choose one.
- **The rocket never launches.** It only changes the size of its panel.
- **The most important message stands last,** beside the icon. There is room for one, on a higher phone for two and on a large screen for four; the rest scrolls. The list begins with the first line of a message, clear of the soft edge, and never after the worst one (`MessageBox.ShowFirst`). A press on a grey Launch opens them.
- **What is grey says why** (`ExplainLocked`), such as Reset while there is nothing to reset. These answers and those to Save are toasts. Where no other place is free, they stand over the messages.
- **Sculpt is locked** until sculpting is built.

**To add a panel:** a place in `Shipyard.uxml` with a `panel fold` and its icon, `AddPanel` in `ShipyardHud`, and its room in `Shipyard.uss`. The bench finds it by itself.

## Tools

**Place** follows [the rules of the clay](Parts.md#how-a-part-stands). **Offset** has three arrows, **Turn** three rings around the same axes. Arrows rest lightly at every quarter unit and rings at every 15°, and everything in between is possible. Only the near half of a ring can be taken, as the far one lies behind the ship. A ring turns the part about [the middle of its clay](Parts.md#how-a-part-stands), where the handles stand. Both stop where less than a third of the part would stay in sight.

**Soft joins** melts the chosen part into its neighbours or keeps it crisp. A seam is soft only if both sides are, so a hard part needs real contact to hold. New parts start with the last choice, also after a reset.

## Names

**Only a part in the scene has a label that points at it.** The chosen part gets it, also in the hand. The label waits 0.25 s from the moment the part comes off the list or is chosen, then grows out of its point in 0.3 s: the dot, the line, the bead with the icon, the name. It goes back the same way in half that time, also from halfway, and the label of another part starts only once the last one is gone. Turning, zooming and moving the part do not start it anew. With less motion it only fades. `LabelGrowth` holds the time and the order, `PartLabelPlace` the place and `PartNameLabel` draws it. A card has none, so the label goes when a part is dragged back over the list.

**In the hand the label goes along with the part.** Its point is fixed on the part, and it stays on its side, clear of the part and the finger. It looks for another place only where that one gets worse, at most ten times a second, and then glides around the part. So a drag costs no search for a visible spot of the part with every frame: that waits until the part is put down. Putting it down changes nothing about the label, and its point glides if the part is hidden there. The label also stays clear of the mark on clay that blocks the solar panels. `ShipyardHands.PointInHand` and `PointAtRest` are the two ways.

Labels in flight keep their own way to appear: they swell from their bead.

**Cards and icons have a plain name instead** (`#name-tip`). It stands beside the panel for cards and tools, and above or below all other icons.

| Input | Names |
|---|---|
| A finger that rests, or keys and controllers that get there | Always |
| A mouse | An icon at once, a card after it rests for 0.45 s |
| A tap on an icon | Only the first one ever, or the first in each state for the balance. It does not count if the player asked before |
| A tap on a card, a click, focus the game gives back | Never |

A button that opens something is not named by the tap that opens it: the name is used up by it, and a resting finger shows it. A click on the balance with the mouse also names a state that is still new.

What was named is remembered with the tips (`TipRules.Introduce`), by the IDs in `ShipyardHud.IconNames`. A new icon with `NameOnRequest` has to be in that list. Switching the tips off stops the unasked names, and switching them on again lets all begin anew.

## Copies

With a count above 1 the list gives that many of a part, and each card shows the price of all. The count starts at 1 on every visit, and the chosen count again goes back to 1. **Right after a part was placed the count is still for the next one.** Once a part is tapped on the ship, the count is about that part: it shows how many there are, and another count changes them at once, as one undo step (`CopyPlan`). The number rolls when it changes. While it is about that part, the button and the name at the part are both mint. The first tap on a part just placed keeps it chosen, and the next one lets it go. New parts keep a count of their own. The parts belong together from then on: the tag on the chosen one says how many there are, such as **Booster ×2**.

- **They move as one.** Place, the arrows, the rings, the keys and the wheel move all copies the same way, mirrored or turned around the ship. That is one undo step.
- **Around the ship a part goes in steps** of 15°, counted from the top, also one without copies. Small dots show them while it is dragged. Along the ship it is free. The Offset arrows know no such steps. A part that stands beside a step stays there as it is picked up, until the finger is nearer to a step.
- **In the middle copies become one part,** unless something hangs on them. Let go there, only one is left.
- **Another count makes a full, even ring** from where the chosen part stands. Copies that have a place in the new ring stay, with what hangs on them. All others go with what hangs on them, and only Undo brings that back. 1 keeps only the chosen part.
- **The chain** beside the counts only sets the copies free, each where it stands.
- **All or none are added.** If there is no room for all of them, one would be too deep in other clay, or the ship would get too many parts, nothing is.
- **At the edge of the build area all stop together,** so they keep their places around the ship. Under the ceiling a copy in a ring may first go deeper into its clay.
- **What is even in a ring is the foot of each copy on the hull.** The part itself stands along its own clay, as everywhere. Copies that are uneven by now, as after a turn, stay so while a finger moves them. Another count evens them out.
- **A copy that is taken off leaves a gap.** The others stay where they were and move as if the missing one were still there. The same count again fills only the gap. The last one is a part of its own.

How they stand on the clay is told in [Parts](Parts.md#copies-on-the-clay).

## What a change must respect

- **One finger's edit ends before another begins.** Every edit first lets go of what is held, as an undo step of its own.
- **From picking up to letting go is one undo step.** One that comes to nothing leaves none. There are 64 steps.
- **A part takes along what hangs on it:** everything that would not reach the hull without it (`ShipLoad`). Places are worked out from where it was picked up, so small moves never add up to an error.
- **Undo is free.** Reset asks first and waits for tapped parts that still look for a place. One Undo brings all of it back. For a new ship it keeps the name.
- Reset, Delete and the development-only overwrite of a cheated design use the same `Question` card as the launcher and flight. Focus starts on Cancel. Back, Escape or lifting a tap beside the card dismisses it; the keys return to the opener or the row now in its place.
- The question, launcher choices and part filters use `FocusRing`. It draws outside the clay using the same capped corner radii as the face, so it leaves the layout alone.
- **While a part is held, the view keeps its size.** Otherwise it would slide out from under the finger.
- **The view draws back on its own** until every part is clear of the panels. A shut panel leaves its room to the ship: at each side that is all beside the icons, or all beside the column, whichever shows the ship larger (`ShipyardHud.Bench`).
- **The camera shifts, and the ship turns.** The dock is one picture and fits only one direction.

## The dock

The ship floats over a platform. The dock is a picture with the light of its lamps in it, so it fits only one way of looking: 29° from above and 31.8° around, as the yard opens. `YardDock` does the rest:

- **Height:** the dock sinks as far as the lowest part needs at this tilt, however the ship is turned, and leaves 0.35 units free. Turning alone never moves it. While a part is held it stands still, then settles within 0.4 seconds.
- **Shadow:** when the ship moves or changes, it is drawn once as the lamp sees it. A small picture of 256 by 256 pixels gets the soft shadow from that. The light from above throws a second one almost straight down, from a view of the ship from there. At rest nothing is drawn again.
- **Cost:** only `DockQuality` sets it. The cheapest step draws a soft spot instead of each shadow and loads the pictures at half their width and height.

**To change the dock,** change [the yard's own file](Yard.md) and bake it. These pictures come out, with the top of the platform at a height of -2.78. All but the second share one view of 32 by 14.4 units:

| Picture | Holds |
|---|---|
| [Dock.png](../../Assets/Art/Clay/Dock.png) | Half the square root of the light, already multiplied by how much the dock covers of the sky. That cover is the alpha |
| [Dock around.png](<../../Assets/Art/Clay/Dock around.png>) | The same for the whole hall, 116 by 50 units, for all that lies beyond |
| [Dock lamp.png](<../../Assets/Art/Clay/Dock lamp.png>) | How much of that light comes from the lamp that throws the shadow |
| [Dock overhead.png](<../../Assets/Art/Clay/Dock overhead.png>) | How much of it comes from the [light from above](Yard.md#the-light-from-above). Optional |

All are data, not colours, so they are imported without sRGB. Their sides are powers of two, or Unity leaves pictures with mip levels uncompressed on the desktop. The tests are in `ShipyardDockTests.cs`.

Icons: [Lucide](https://lucide.dev/) 1.94.0 · [License](../../Assets/StreamingAssets/Lucide-LICENSE.txt). Place, Offset and Turn are our own, drawn by [signs.cjs](../../Assets/UI/Icons/Source~/signs.cjs).

[Shipyard](README.md) · [Parts](Parts.md) · [Clay workshop](../Clay/) · [Documentation](../)
