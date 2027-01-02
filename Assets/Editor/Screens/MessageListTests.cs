using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // What the ship in view has to say, on top of its panel.
    public partial class ShipyardTests
    {
        private const string Flat = "No energy";
        private const string Sold = "Cells sold: 7";

        private Button MessageIcon => _flight.Q<Button>("message-toggle");
        private string MessageCount => MessageIcon.Q<Label>(className: "fold-value").text;

        [UnityTest]
        public IEnumerator ALineLeavesAndItsSignStaysWhileTheReasonLasts()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return CloseShip();
            var ship = Ship(World);
            var panel = _flight.Q("message-panel");
            var badge = _flight.Q("message-state");
            HoldBattery(ship);
            yield return LayoutSettles();
            Assert.IsFalse(Shown(panel), "Nothing to say");

            SetSale(ship);
            yield return Within(5, () => Said() == Sold);
            Assert.AreEqual("+$70", Amount());
            Assert.IsTrue(Says(badge, "info"));
            yield return SetCharge(ship, 0, working: true);
            yield return Within(5, () => Said() == $"{Sold} | {Flat}");
            yield return Arrive();
            Assert.IsTrue(Says(badge, "warning"), "The worse of them");
            Assert.AreEqual("2", MessageCount);
            Assert.AreEqual(MessageIcon.worldBound.center.y, Lines()[1].worldBound.center.y, 1, "The worse beside the icon");
            Assert.Less(Lines()[0].worldBound.yMax, Lines()[1].worldBound.yMin);

            // With one of them pushed away the other moves down, and the next tap brings that one back.
            var (at, under) = (Lines()[1].worldBound.center, Lines()[1].worldBound.yMax);
            var pixel = 1 / Lines()[1].scaledPixelsPerPoint;
            Touch(0, at, TouchPhase.Began);
            Touch(0, at - new Vector2(80, 0), TouchPhase.Moved);
            Touch(0, at - new Vector2(80, 0), TouchPhase.Ended);
            Assert.AreEqual((Sold, "2"), (Said(), MessageCount));
            var place = Lines()[0].worldBound.y;
            yield return null;
            yield return null;
            Assert.Less(Lines()[0].worldBound.y, place + 45, "It moves, it does not jump");
            yield return Within(2, () => Mathf.Abs(Lines()[0].worldBound.yMax - under) < pixel);
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual($"{Sold} | {Flat}", Said());

            // Each in its own time.
            yield return LayoutSettles();
            Release();
            PassLines(MessageTime.Seconds(MessageLevel.Info, Sold + "+$70", false) + 0.1);
            Assert.AreEqual((Flat, "1"), (Said(), MessageCount), "A receipt is over with its line");
            PassLines(MessageTime.Seconds(MessageLevel.Warning, Flat, false));
            Assert.AreEqual("", Said());
            Assert.IsTrue(Shown(panel) && Says(badge, "warning"), "It still cannot go on");
            Assert.AreEqual(("1", PanelSize.Icon), (MessageCount, SizeOf(panel)));

            // A tap brings back what still lasts, and the next one closes the list. Closed is closed.
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual((Flat, PanelSize.Open), (Said(), SizeOf(panel)));
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual(("", "1", PanelSize.Icon), (Said(), MessageCount, SizeOf(panel)));
            yield return SetCharge(ship, 0.9);
            yield return Within(5, () => !Shown(panel));
            yield return SetCharge(ship, 0);
            yield return Within(5, () => MessageCount == "1" && Shown(panel));
            Assert.AreEqual("", Said());

            // It stays closed in the next game, until it is opened.
            yield return LaunchMochi();
            HoldBattery(Ship(World));
            yield return SetCharge(Ship(World), 0, working: true);
            yield return Within(5, () => MessageCount == "1");
            Assert.AreEqual("", Said());
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual(Flat, Said());
        }

        // A line that says it is shown can still be cut off by the list around it, and then nobody sees it.
        [UnityTest]
        public IEnumerator EveryLineIsSeenOnTheScreen()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return CloseShip();
            var ship = Ship(World);
            HoldBattery(ship);
            yield return SetCharge(ship, 0, working: true);
            yield return Within(5, () => Lines().Count == 1);
            yield return Arrive();
            CheckSeen(Lines()[0], "one line");
            SetSale(ship);
            yield return Within(5, () => Lines().Count == 2);
            yield return Arrive();
            foreach (var line in Lines())
            {
                CheckSeen(line, "two lines");
            }

            // With all of them in sight there is nothing to scroll, so up and down on a line is for the game.
            var at = Lines()[^1].worldBound.center;
            Touch(0, at, TouchPhase.Began);
            Touch(0, at + new Vector2(0, 12), TouchPhase.Moved);
            Assert.IsTrue(_flight.Q("space").HasPointerCapture(PointerId.touchPointerIdBase), "The game gets the finger");
            Touch(0, at + new Vector2(0, 12), TouchPhase.Ended);
            Assert.AreEqual(2, Lines().Count);
        }

        // The state line on the open panel says it, so the same words do not also come as a message.
        [UnityTest]
        public IEnumerator TheOpenPanelSaysItAlone()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var other = AddShip(ship);
            HoldBattery(other);
            var panel = _flight.Q("message-panel");
            var badge = _flight.Q("message-state");
            var status = _flight.Q<Label>("status");
            IEnumerator Quiet(string where)
            {
                yield return Within(5, () => status.text == Flat && Shown(panel));
                yield return Holds(() => Said() == "", where);
                Assert.IsTrue(Shown(badge) && Says(badge, "warning"), $"{where}: its sign stays");
                Assert.AreEqual(("1", PanelSize.Icon), (MessageCount, SizeOf(panel)), where);
            }

            yield return SetCharge(ship, 0, working: true);
            yield return Quiet("Open");
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return Within(5, () => status.text == "In orbit" && !Shown(panel));
            selection.SetSingleton(new ShipSelection { Ship = ship });
            yield return Quiet("Another ship and back");

            // A tap shows it all the same, with all of its time.
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual(Flat, Said(), "Asked for");
            yield return LayoutSettles();
            PassLines(MessageTime.Seconds(MessageLevel.Warning, Flat, false) - 1.5);
            Assert.AreEqual(Flat, Said(), "Its time began with the tap");
            yield return SetCharge(ship, 0.9);
            yield return Within(5, () => status.text == "In orbit" && !Shown(panel));
            yield return SetCharge(ship, 0);
            yield return Quiet("Once more");

            foreach (var size in new[] { PanelSize.Line, PanelSize.Icon })
            {
                yield return Fold(null, "ship-toggle", size);
                yield return Quiet($"Closing is no news, {size}");
            }
            yield return SetCharge(ship, 0.9);
            yield return Within(5, () => !Shown(panel));
            yield return SetCharge(ship, 0);
            yield return Within(5, () => Said() == Flat);
        }

        // The lines of one ship have folded the panel, and it opens again for the next ship, whose trouble it says.
        [UnityTest]
        public IEnumerator ThePanelThatOpensForTheNextShipSaysItAlone()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var first = Ship(World);
            HoldBattery(first);
            var second = AddShip(first);
            HoldBattery(second);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var ship = _root.Q("selection-panel");
            var status = _flight.Q<Label>("status");
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Fold(resources, "ship-toggle", PanelSize.Open);
                yield return SetCharge(first, 0, working: true);
                yield return SetCharge(second, 0, working: true);
                yield return Within(5, () => MessageCount == "1");
                SetSale(first);
                yield return Within(5, () => Said() == Sold);
                SpaceJunkyardTests.Submit(MessageIcon);
                yield return Within(5, () => Lines().Count == 2);
                yield return Arrive();
                Assert.AreEqual(PanelSize.Line, SizeOf(ship), "What there is to read takes the room");

                using var selection = World.CreateEntityQuery(typeof(ShipSelection));
                selection.SetSingleton(new ShipSelection { Ship = second });
                yield return Within(5, () => MessageCount == "1");
                yield return Holds(() => Said() == "", "The state line says it");
                Assert.AreEqual((PanelSize.Open, Flat, "1"), (SizeOf(ship), status.text, MessageCount));

                // Read while the panel was closed, it does not come back with a layout whose panel is open.
                yield return Fold(resources, "ship-toggle", PanelSize.Line);
                SpaceJunkyardTests.Submit(MessageIcon);
                Assert.AreEqual(Flat, Said());
                yield return LayoutSettles();
                PassLines(20);
                Assert.AreEqual("", Said());
                yield return UseFlightScreen(("Desktop", 1600, 900, 96f, 0f, 100), resources);
                Assert.AreEqual(PanelSize.Open, SizeOf(ship), "Open in the other layout");
                yield return Holds(() => Said() == "", "The open panel says it there");
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // While a line opens, the list gets to the height from which on it only has room for one. The layout rounds that height to
        // pixels, so whatever followed from it changed it again, and Unity gave up with an error.
        [UnityTest]
        public IEnumerator TheLayoutSettlesWhileALineOpens()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            try
            {
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Fold(resources, "ship-toggle", PanelSize.Open);
                yield return SetCharge(ship, 0, working: true);
                SetSale(ship);
                yield return Within(5, () => Said() == Sold);
                SpaceJunkyardTests.Submit(MessageIcon);
                yield return Within(5, () => Lines().Count == 2);
                yield return Arrive();
                var room = ShipRoom.Room(_root.Q<SafeArea>().layout.size, _root.Q("selection-panel").layout.height);
                Assert.That(room, Is.InRange(54, 106), "Room for one line, and not for two");
                var place = Lines()[1].parent;
                var others = _root.Q("message-lines").layout.height - place.layout.height;
                place.style.transitionDuration = new List<TimeValue> { 0 };
                // Its limit lies between these, as there are 6 points below the list, and 4 above each line. An error ends the test.
                for (var height = room - 4 - others; height <= room - others; height += 0.06f)
                {
                    place.style.height = height;
                    yield return null;
                }
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
        }

        // The line of one ship goes as that of another comes, and the list is as high as before. The one that is gone counts no more:
        // a single line has its shadow, and a swipe up or down on it is for the game.
        [UnityTest]
        public IEnumerator ALineThatTakesThePlaceOfAnotherStandsAlone([Values] bool still)
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var other = AddShip(ship);
            HoldBattery(other);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var reduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = still;
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Fold(resources, "ship-toggle", PanelSize.Open);
                yield return SetCharge(other, 0, working: true);
                SetSale(ship);
                yield return Within(5, () => Said() == Sold);
                using var selection = World.CreateEntityQuery(typeof(ShipSelection));
                selection.SetSingleton(new ShipSelection { Ship = other });
                yield return Within(5, () => Said() == "" && MessageCount == "1");
                SpaceJunkyardTests.Submit(MessageIcon);
                yield return Within(5, () => Said() == Flat);
                yield return LayoutSettles();
                var line = Lines().Single();
                Assert.GreaterOrEqual(line.parent.layout.height, line.layout.height - 0.6f, "Its place is open");
                selection.SetSingleton(new ShipSelection { Ship = ship });
                yield return Within(5, () => Said() == Sold);
                yield return LayoutSettles();
                Assert.AreEqual(1, Lines().Count);
                Assert.AreEqual(PanelSize.Open, SizeOf(_root.Q("selection-panel")), "With room for one line");
                Assert.AreEqual(PickingMode.Ignore, _root.Q("message-lines").pickingMode, "Nothing to scroll");
                Assert.Greater(_root.Q<ScrollView>("messages").contentViewport.resolvedStyle.paddingBottom, 0, "Its shadow");
            }
            finally
            {
                UiMotion.Reduced = reduced;
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
        }

        // The yard has just covered the flight, which goes with a message on it. The list changes no looks then: Unity would begin a
        // transition on an element that is leaving, never end it, and report it again and again, also on later screens.
        [UnityTest]
        public IEnumerator AMessageLeavesNothingRunningWhenItsScreenGoes()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            var ship = Ship(World);
            HoldBattery(ship);
            SetSale(ship);
            yield return Within(5, () => Said() != "");
            ButtonLock.Set(_flight, false);
            yield return null;
            _flight.style.display = DisplayStyle.None;
            yield return null;
            yield return null;
            var place = _flight.Q(className: "taken");
            Assert.IsNotNull(place, "It still stands");
            _flight.RemoveFromHierarchy();
            Assert.IsTrue(place.ClassListContains("taken"), "Its place closes");
            yield return Seconds(0.4f);
        }

        // Its second burn may take the last energy, and it arrives all the same.
        [UnityTest]
        public IEnumerator AnEmptyShipSaysSoOnlyOnceItStands()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return CloseShip();
            var ship = Ship(World);
            var panel = _flight.Q("message-panel");
            var badge = _flight.Q("ship-state");
            var status = _flight.Q<Label>("status");
            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            HoldBattery(ship);
            var orbit = World.GetComponentData<Orbiter>(ship);
            var mass = World.GetComponentData<Orbitable>(World.GetComponentData<OrbiterPoint>(ship).Body).Mass;
            var ahead = new Orbiter(orbit.Radius, orbit.CurrentAngle + 1);
            World.SetComponentData(ship, OrbitTransfer.Plan(orbit, ahead, mass));
            yield return Within(5, () => World.GetComponentData<ShipEnergy>(ship).Kept > 0);
            var energy = World.GetComponentData<ShipEnergy>(ship);
            energy.Remaining = energy.Kept = 0;
            World.SetComponentData(ship, energy);
            yield return Within(5, () => bridge.EnergyPercent == 0);
            yield return Holds(() => !Shown(panel) && Said() == "" && status.text != Flat && !Says(badge, "warning", "empty"), "It goes on");
            Assert.AreEqual(0, bridge.EnergyPercent);
            Assert.Greater(World.GetComponentData<OrbitTransfer>(ship).Remaining, 0, "Still under way");

            World.SetComponentData(ship, default(OrbitTransfer));
            yield return SetCharge(ship, 0);
            yield return Holds(() => !Shown(panel) && Said() == "" && status.text != Flat && Says(badge, "warning", "empty"),
                "Only the ship icon tells of the empty battery at rest");
            Assert.IsTrue(bridge.TryOrderBlock(OrderAction.Collect, out var block));
            Assert.AreEqual(OrderBlock.NoEnergy, block);

            // A trip whose first burn is still ahead needs the energy that is not there.
            World.SetComponentData(ship, OrbitTransfer.Plan(orbit, ahead, mass, preparation: 1000));
            yield return SetCharge(ship, 0, working: true);
            yield return Holds(() => status.text == Flat && MessageCount == "1" && Says(badge, "warning", "empty"), "It waits for its first burn");
        }

        [UnityTest]
        public IEnumerator EachShipHasItsOwnMessages()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return CloseShip();
            var ship = Ship(World);
            HoldBattery(ship);
            var other = AddShip(ship);
            HoldBattery(other);
            yield return SetCharge(ship, 0, working: true);
            yield return Within(5, () => Said() == Flat);
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return Within(5, () => Said() == "");
            Assert.IsEmpty(_flight.Q("messages").Query<PopUp>().Where(line => line.Running).ToList(), "At once");
            selection.SetSingleton(new ShipSelection { Ship = ship });
            yield return Within(5, () => Said() == Flat);
            for (var frame = 0; frame < 4; frame++)
            {
                yield return null;
            }
            var line = Lines()[0];
            Assert.AreEqual((0f, 1f), (line.resolvedStyle.translate.x, line.resolvedStyle.opacity), "There with its ship");
            Assert.AreEqual(52, line.parent.layout.height, 1, "Its place is open");
        }

        // News comes back with its ship while it is new, but not once somebody has sent it away.
        [UnityTest]
        public IEnumerator AReceiptThatWasSentAwayStaysAway()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var other = AddShip(ship);
            HoldBattery(other);
            SetSale(ship);
            yield return Within(5, () => Said() == Sold);
            yield return Visit(other, ship);
            Assert.AreEqual(Sold, Said(), "Still new");
            var at = Lines()[0].worldBound.center;
            Touch(0, at, TouchPhase.Began);
            Touch(0, at - new Vector2(80, 0), TouchPhase.Moved);
            Touch(0, at - new Vector2(80, 0), TouchPhase.Ended);
            Assert.AreEqual("", Said());
            yield return Visit(other, ship);
            Assert.AreEqual("", Said(), "Read already");
        }

        // Its words run for longer than it takes to read them, and until they are through it is news.
        [UnityTest]
        public IEnumerator AnUnreadReceiptComesBackBeforeItsTimeEnds()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var other = AddShip(ship);
            HoldBattery(other);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var text = (Localizer)LocalizerHost.Current;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                _flight.Query<PopUp>().ForEach(message => message.Closable = false);
                text.Use(text.Set.Find("pl"));
                yield return LayoutSettles();
                SetSale(ship);
                yield return Within(5, () => Lines().Count == 1);
                var said = Said();
                yield return Visit(other, ship);
                Assert.AreEqual(said, Said(), "Its time has not ended");
                yield return LayoutSettles();
                PassLines(20);
                Assert.AreEqual("", Said());
                yield return Visit(other, ship);
                Assert.AreEqual("", Said(), "Read to its end");
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // To another ship and back.
        private IEnumerator Visit(Entity other, Entity ship)
        {
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return Within(5, () => Said() == "");
            for (var frame = 0; frame < 3; frame++)
            {
                yield return null;
            }
            selection.SetSingleton(new ShipSelection { Ship = ship });
            for (var frame = 0; frame < 6; frame++)
            {
                yield return null;
            }
        }

        // The open ship leaves no line any room on a small phone: whichever came last has it. A list of stations is never taken away.
        [UnityTest]
        public IEnumerator TheShipAndItsMessagesMakeRoomForEachOther()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var entity = Ship(World);
            HoldBattery(entity);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var ship = _root.Q("selection-panel");
            var rows = _root.Q<ScrollView>("messages");
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                yield return SetCharge(entity, 0, working: true);
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Fold(resources, "ship-toggle", PanelSize.Open);
                yield return Holds(() => Said() == "" && !Shown(MessageIcon), "The panel says it, so there is nothing to read");
                Assert.AreEqual(PanelSize.Open, SizeOf(ship));

                SetSale(entity);
                yield return Within(5, () => Said() == Sold);
                yield return Arrive();
                Assert.AreEqual(PanelSize.Line, SizeOf(ship), "It gives way");
                Assert.IsTrue(Shown(_root.Q("collect")) && Shown(_root.Q("sell")));
                CheckLeftColumn(resources, rows, ship, "one line");
                Assert.AreEqual(_root.Q("ship-head").worldBound.yMin - 6, MessageIcon.worldBound.yMax, 0.6f, "Their icon stands on the tab");
                SpaceJunkyardTests.Submit(MessageIcon);
                yield return Within(5, () => Lines().Count == 2);
                yield return Arrive();
                CheckLeftColumn(resources, rows, ship, "two lines");

                // The player wants the ship, so the messages wait, and have all of their time once there is room.
                SpaceJunkyardTests.Submit(_root.Q<Button>("ship-toggle"));
                yield return LayoutSettles();
                Assert.AreEqual((PanelSize.Open, "", false), (SizeOf(ship), Said(), Shown(MessageIcon)));
                yield return Fold(resources, "ship-toggle", PanelSize.Icon);
                Assert.AreEqual($"{Sold} | {Flat}", Said(), "They have waited");
                yield return Arrive();
                Release();
                PassLines(MessageTime.Seconds(MessageLevel.Info, Sold + "+$70", false) - 1.5);
                StringAssert.StartsWith(Sold, Said(), "With all of its time");
                PassLines(20);
                yield return Within(2, () => MessageCount == "1");
                Assert.AreEqual(PanelSize.Icon, SizeOf(ship), "Closed by the player it stays closed");

                // A receipt that comes over an open list waits until the player is done with it.
                yield return SetCharge(entity, 0.9, working: false);
                yield return SetCells(entity, 5);
                yield return Fold(resources, "ship-toggle", PanelSize.Open);
                yield return Within(5, () => _root.Q("sell").enabledSelf);
                PressFlight("sell");
                SetSale(entity, 2);
                var list = _root.Q(className: "station-list");
                yield return Within(1, () => Shown(list));
                yield return Holds(() => Said() == "" && Shown(list) && SizeOf(ship) == PanelSize.Open, "The list stays");
                SpaceJunkyardTests.Submit(_root.Q<Button>(className: "station-back"));
                yield return Within(5, () => Said() == Sold && !Shown(list));
                Assert.AreEqual(PanelSize.Line, SizeOf(ship), "Now it gives way");
                Release();
                PassLines(20);
                yield return Within(5, () => SizeOf(ship) == PanelSize.Open, "It comes back by itself");
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // The ship's panel has styles for its buttons, which the x of a message must not get.
        [UnityTest]
        public IEnumerator TheMouseClosesALineOnTheShip()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return CloseShip();
            var ship = Ship(World);
            HoldBattery(ship);
            yield return SetCharge(ship, 0, working: true);
            yield return Within(5, () => Said() == Flat);
            yield return Arrive();
            var line = Lines()[0];
            var close = line.Q("pop-up-out");
            // In whole pixels.
            Assert.AreEqual(34, close.layout.width, 1.5f);
            Assert.AreEqual(34, close.layout.height, 1.5f);
            Assert.AreEqual(0, close.resolvedStyle.borderBottomWidth);
            Assert.AreEqual(line.worldBound.center.y, close.worldBound.center.y, 3);
            Assert.IsTrue(Inside(line.worldBound, close.worldBound));
            Assert.LessOrEqual(line.Q(className: "window").worldBound.xMax, close.worldBound.xMin + 0.5f, "Beside the words");
            MoveMouse(close.worldBound.center, Vector2.one);
            MouseButton(EventType.MouseDown, close.worldBound.center, 0);
            MouseButton(EventType.MouseUp, close.worldBound.center, 0);
            Assert.AreEqual(("", "1"), (Said(), MessageCount));
        }

        [UnityTest]
        public IEnumerator LongWordsRunOnOneLineUntilSomeoneHoldsThem()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var line = new PopUp(true) { OnlySideways = true, style = { position = Position.Absolute, left = Length.Percent(40), top = Length.Percent(40), width = 150 } };
            _root.Q("yard").Add(line);
            line.Show(MessageLevel.Error, "Far too many words for a line this short", true);
            yield return LayoutSettles();
            var (words, window) = (line.Q<Label>(className: "words"), line.Q(className: "window"));
            var hidden = words.layout.width - window.layout.width;
            Assert.Greater(hidden, 30);
            Assert.Less(words.layout.height, 30, "One line");
            float At() => words.style.translate.value.x.value;
            void Pass(float seconds)
            {
                for (; seconds > 0; seconds -= 0.02f)
                {
                    line.Pass(Mathf.Min(seconds, 0.02f));
                }
            }

            (bool, bool) Soft() => (line.Q("fade-left").ClassListContains("shown"), line.Q("fade-right").ClassListContains("shown"));
            Pass(1);
            Assert.AreEqual(0, At(), "Time to begin reading");
            Assert.AreEqual((false, true), Soft(), "More to come");
            var (edge, clay) = (line.Q("fade-right"), PaletteTests.Face(line));
            Assert.AreEqual(clay, edge.resolvedStyle.color, "It fades into the clay");
            Assert.AreEqual((window.worldBound.xMax, window.worldBound.height), (edge.worldBound.xMax, edge.worldBound.height));
            Pass(1.5f);
            Assert.Less(At(), -1);
            Assert.AreEqual((true, true), Soft());
            Touch(0, line.worldBound.center, TouchPhase.Began);
            var held = At();
            Pass(5);
            Assert.AreEqual(held, At());
            Touch(0, line.worldBound.center, TouchPhase.Canceled);
            var way = hidden + edge.layout.width + 4;
            Pass(way / 30);
            Assert.AreEqual(-way, At(), 0.5f, "The end is clear of the soft edge");
            Assert.AreEqual((true, false), Soft());
            Pass(2.1f);
            Assert.AreEqual(0, At(), 0.5f, "Back again");
            line.RemoveFromHierarchy();
        }

        [UnityTest]
        public IEnumerator ALongLineStaysUntilItsEndWasSeen()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var line = new PopUp(true) { OnlySideways = true, style = { position = Position.Absolute, left = Length.Percent(40), top = Length.Percent(40), width = 150 } };
            _root.Q("yard").Add(line);
            const string text = "Far too many words for a line this short";
            line.Show(MessageLevel.Info, text);
            yield return LayoutSettles();
            var words = line.Q(className: "words");
            var hidden = words.layout.width - line.Q(className: "window").layout.width;
            var way = hidden + line.Q("fade-right").layout.width + 4;
            Assert.Greater(2 + way / 30, MessageTime.Seconds(MessageLevel.Info, text, false), "Its time alone is too short");
            void Pass(float seconds)
            {
                for (; seconds > 0; seconds -= 0.02f)
                {
                    line.Pass(Mathf.Min(seconds, 0.02f));
                }
            }

            for (var passed = 0f; passed < 30 && words.style.translate.value.x.value > -way + 0.5f; passed += 0.02f)
            {
                Assert.IsTrue(line.Shown, "Gone before its end was seen");
                Pass(0.02f);
            }
            Pass(1);
            Assert.IsTrue(line.Shown, "A moment for its end");
            Assert.AreEqual(-way, words.style.translate.value.x.value, 0.5f);
            Pass(1);
            Assert.IsFalse(line.Shown, "Then it leaves");
            line.RemoveFromHierarchy();
        }

        [UnityTest]
        public IEnumerator AFullHoldReceiptKeepsWordsWholeOnBothPhonesInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var text = (Localizer)LocalizerHost.Current;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var reduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = true;
                var order = World.GetComponentData<Collector>(ship);
                order.LastSale = new CargoSale { Number = 1, Cells = 24, Paid = 240 };
                World.SetComponentData(ship, order);
                yield return Within(5, () => Lines().Count == 1);
                var receipt = Lines()[0];
                receipt.Closable = false;
                yield return Arrive();
                var screens = FlightScreens().Where(screen => screen.Name == "iPhone SE" && screen.Size == 130 ||
                    screen.Name == "Pixel 9 Pro" && screen.Size == 100);
                foreach (var screen in screens)
                {
                    yield return UseFlightScreen(screen, resources);
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        yield return LayoutSettles();
                        CheckReceiptLayout(receipt, text.Format("tip.paid", "n", 24), $"{screen.Name} {screen.Size}% {language.Code}");
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                UiMotion.Reduced = reduced;
                LeaveFlightScreen(settings, saved);
            }
        }

        // A text names the role of a word, and the style sheet gives it its colour.
        [UnityTest]
        public IEnumerator TheWordThatMattersHasTheColourOfItsRole()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var line = new PopUp(true) { style = { position = Position.Absolute, left = 0, top = Length.Percent(40), width = 150 } };
            _root.Q("yard").Add(line);
            var words = line.Q<RoleText>(className: "words");
            const string plain = "Not enough money for 2 < 3 of them";
            line.Show(MessageLevel.Warning, plain, true);
            yield return LayoutSettles();
            Assert.AreEqual((plain, false), (words.text, words.enableRichText), "Without a role nothing changes");
            var width = words.layout.width;

            line.Reword("<fault>Not enough</fault> <money>money</money> for 2 < 3 of them");
            yield return LayoutSettles();
            Assert.AreEqual(plain, words.Words);
            Assert.AreEqual(width, words.layout.width, 0.6f, "The roles take no room, so it runs as far as before");
            Assert.IsTrue(line.Q("fade-right").ClassListContains("shown"));
            string Hex(Color colour) => ColorUtility.ToHtmlStringRGB(colour);
            var gold = Hex(line.Q(className: "value").resolvedStyle.color);
            string Level() => Hex(line.Q(className: "mark").resolvedStyle.unityBackgroundImageTintColor);
            var yellow = Level();
            var others = words.resolvedStyle.color;
            Assert.AreEqual(line.resolvedStyle.color, others, "Only the word that matters is coloured");
            Assert.AreEqual($"<color=#{yellow}>Not enough</color> <color=#{gold}>money</color> for 2 <noparse><</noparse> 3 of them", words.text);

            // A fault has the colour of its level, also when only the level changes.
            var row = line.Q(className: "message");
            row.RemoveFromClassList("warning");
            row.AddToClassList("error");
            yield return LayoutSettles();
            var red = Level();
            Assert.AreNotEqual(yellow, red);
            StringAssert.StartsWith($"<color=#{red}>Not enough</color>", words.text);
            Assert.AreEqual(others, words.resolvedStyle.color);

            // What a player wrote is only ever text.
            const string name = "<money>Tug</money> <b>";
            words.Say($"<fault>Delete</fault> {RoleText.Literal(name)}?");
            Assert.AreEqual($"Delete {name}?", words.Words);
            Assert.AreEqual($"<color=#{red}>Delete</color> {name.Replace("<", "<noparse><</noparse>")}?", words.text);
            words.Say(RoleText.Literal(name));
            Assert.AreEqual((name, false), (words.text, words.enableRichText));
            line.RemoveFromHierarchy();
        }

        // A dynamic font adds a sign it misses while the game runs. This one has them all before anything is drawn, so nothing
        // ever changes its file, and a build has them too.
        [Test]
        public void TheFontOfTheSignsHasThemAllFromTheStart()
        {
            var codes = new uint[]
            {
                0xE049, 0xE055, 0xE06C, 0xE086, 0xE097, 0xE0F9, 0xE0FF, 0xE117, 0xE128, 0xE129, 0xE178, 0xE18E, 0xE193,
                0xE1B2, 0xE1E0, 0xE204, 0xE286, 0xE28F, 0xE2A1, 0xE2AF, 0xE2B5, 0xE2D0, 0xE3E7, 0xE530, 0xE59D
            };
            var font = Resources.Load<FontAsset>("Fonts & Materials/Signs");
            CollectionAssert.AreEquivalent(codes, font.characterTable.Select(sign => sign.unicode));
            foreach (var sign in font.characterTable)
            {
                var at = sign.glyph.glyphRect;
                Assert.IsTrue(at.width > 0 && at.height > 0, $"{sign.unicode:X} is empty");
            }
            CollectionAssert.Contains(codes, (uint)RoleText.Coins);
            Assert.IsFalse(new UnityEditor.SerializedObject(font).FindProperty("m_ClearDynamicDataOnBuild").boolValue, "A build empties it");
        }

        [UnityTest]
        public IEnumerator AnAmountHasACoinBeforeIt()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Assert.IsTrue(Resources.Load<FontAsset>("Fonts & Materials/Signs").HasCharacter(RoleText.Coins));
            var words = new RoleText { style = { position = Position.Absolute, left = 0, top = 0, whiteSpace = WhiteSpace.Normal } };
            _root.Q("yard").Add(words);
            words.Say("<money>-$70</money>");
            yield return LayoutSettles();
            var (bare, size) = (words.layout.size, words.resolvedStyle.fontSize);
            words.Say("<money><coins/>-$70</money>");
            yield return LayoutSettles();
            Assert.AreEqual("-$70", words.Words, "Nobody reads the coin");
            Assert.AreEqual(bare.x + 1.25f * size, words.layout.width, 1.5f, "As wide as the coin and its gap, not as its tag");
            Assert.AreEqual(bare.y, words.layout.height, 0.6f, "The line gets no higher");

            // Also among the letters of other fonts.
            var text = (Localizer)LocalizerHost.Current;
            words.style.whiteSpace = WhiteSpace.NoWrap;
            foreach (var code in new[] { "zh-Hans", "zh-Hant", "ja", "ko" })
            {
                text.Use(text.Set.Find(code));
                var sold = text.Format("tip.paid", "n", 7);
                words.Say($"{sold} <money>+$70</money>");
                yield return LayoutSettles();
                (bare, size) = (words.layout.size, words.resolvedStyle.fontSize);
                words.Say($"{sold} <money><coins/>+$70</money>");
                yield return LayoutSettles();
                Assert.AreEqual(bare.x + 1.25f * size, words.layout.width, 1.5f, code);
                Assert.AreEqual(bare.y, words.layout.height, 0.6f, $"{code}: the line gets no higher");
            }
            text.Use(text.Source);
            words.RemoveFromHierarchy();
        }

        // What is being built stays on its tile, whichever ship is in view meanwhile.
        [UnityTest]
        public IEnumerator TheTileKeepsItsPictureWhileItIsBuilt()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            var ledger = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystem<LedgerSystem>();
            var ship = Ship(World);
            SetSale(ship);
            SetCash(900);
            var again = _flight.Q("again");
            var picture = _flight.Q("again-picture");
            yield return Within(5, () => Shown(again) && again.enabledSelf);
            var photo = picture.style.backgroundImage;
            Unity.Entities.World.DefaultGameObjectInjectionWorld.Unmanaged.ResolveSystemStateRef(ledger).Enabled = false;
            yield return BuyAnother();
            yield return Within(5, () => _flight.Q<WaitingDots>("again-buying").Moving);
            var other = AddShip(ship);
            World.AddComponentData(other, new ShipNumber { Value = 9 });
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return Within(5, () => ShipTiles().Any(tile => tile.ClassListContains("chosen") && tile.ClassListContains("unknown")));
            Assert.IsFalse(again.ClassListContains("unknown"), "Not the ship in view");
            Assert.AreEqual(photo, picture.style.backgroundImage);
        }

        private static void CheckReceiptLayout(PopUp receipt, string expected, string where)
        {
            var words = receipt.Q<RoleText>(className: "words");
            var amount = receipt.Q<RoleText>(className: "value");
            var mark = receipt.Q(className: "mark");
            Assert.AreEqual((expected, "+$240"), (words.Words, amount.Words), where);
            var word = RoleText.WidestWord(words, words.Words);
            Assert.GreaterOrEqual(words.layout.width + 0.5f, word, $"{where}: a word breaks");
            var inline = receipt.contentRect.width - mark.layout.width - mark.resolvedStyle.marginRight -
                amount.layout.width - amount.resolvedStyle.marginLeft;
            var line = RoleText.SizeOf(words, words.Words).y;
            var below = inline < word + 0.5f || RoleText.SizeOf(words, words.Words, inline).y > 2 * line + 0.5f;
            Assert.AreEqual(below, amount.worldBound.yMin >= words.worldBound.yMax - 0.5f, where);
            if (!below)
            {
                Assert.AreEqual(inline, words.layout.width, 1, $"{where}: use the space beside the amount");
            }
            Assert.IsTrue(Inside(receipt.worldBound, words.worldBound) && Inside(receipt.worldBound, amount.worldBound),
                $"{where}: receipt at {receipt.worldBound} clips words at {words.worldBound} or amount at {amount.worldBound}");
        }

        // Closed it does not say its state, so every trouble comes as a message.
        private IEnumerator CloseShip()
        {
            _root = _flight;
            yield return Fold(null, "ship-toggle", PanelSize.Icon);
        }

        // The lines in sight, the least important first.
        private List<PopUp> Lines()
        {
            return _flight.Q("messages").Query<PopUp>().Where(line => line.Shown).ToList();
        }

        private string Said()
        {
            return string.Join(" | ", Lines().Select(line => line.Q<RoleText>(className: "words").Words));
        }

        private string Amount()
        {
            return string.Join("", Lines().Select(line => line.Q<RoleText>(className: "value").Words));
        }

        // Why there is no new ship.
        private string Refused()
        {
            var refusal = _flight.Q<PopUp>("refusal");
            return refusal.Shown ? refusal.Q<RoleText>(className: "words").Words : "";
        }

        // Every line in its place, and there to stay.
        private IEnumerator Arrive()
        {
            foreach (var line in Lines())
            {
                line.Kept = true;
            }
            yield return LayoutSettles();
            PassLines(0.5);
            yield return Seconds(0.25f);
            yield return LayoutSettles();
        }

        private void Release()
        {
            foreach (var line in Lines())
            {
                line.Kept = false;
            }
        }

        private void PassLines(double seconds)
        {
            var lines = Lines();
            for (; seconds > 0; seconds -= 0.05)
            {
                lines.ForEach(line => line.Pass(Math.Min(seconds, 0.05)));
            }
        }

        // Inside everything that cuts it off: the list, and for its words the window they run in.
        private void CheckSeen(PopUp line, string where)
        {
            var list = _flight.Q<ScrollView>("messages").contentViewport.worldBound;
            var words = line.Q<RoleText>(className: "words");
            var scroll = line.Q(className: "window");
            Assert.AreEqual(line.parent.ClassListContains("receipt"), scroll == null, $"{where}: only a receipt wraps without a window");
            var window = scroll?.worldBound ?? words.worldBound;
            Assert.Greater(list.height, 40, $"{where}: the list is closed");
            Assert.IsTrue(Inside(list, line.worldBound), $"{where}: the list at {list} cuts off '{words.Words}' at {line.worldBound}");
            Assert.IsTrue(Inside(_root.panel.visualTree.worldBound, list), $"{where}: the list at {list} leaves the screen");
            Assert.IsTrue(Inside(line.worldBound, window), $"{where}: the words of '{words.Words}' leave their line");
            Assert.GreaterOrEqual(window.height, words.resolvedStyle.fontSize * 1.2f, $"{where}: '{words.Words}' is cut above or below");
            Assert.Greater(words.worldBound.width, 10, $"{where}: no words");
            var value = line.Q(className: "value");
            Assert.LessOrEqual(value.layout.height, value.resolvedStyle.fontSize * 1.8f, $"{where}: an amount is on one line");
            if (scroll != null)
            {
                Assert.AreEqual(window.xMin, words.worldBound.xMin, 0.6f, $"{where}: it begins with its first word");
                Assert.AreEqual(window.center.y, words.worldBound.center.y, 1, $"{where}: '{words.Words}' is off its line");
                Assert.AreEqual(words.worldBound.xMax > window.xMax + 1, line.Q("fade-right").ClassListContains("shown"),
                    $"{where}: '{words.Words}' ends at a soft edge if it goes on");
            }
            else
            {
                Assert.GreaterOrEqual(words.layout.height + 1, RoleText.SizeOf(words, words.Words, words.layout.width + 0.5f).y,
                    $"{where}: '{words.Words}' needs more height");
                Assert.IsTrue(Inside(line.worldBound, value.worldBound), $"{where}: the amount leaves its receipt");
            }
            for (VisualElement part = words; part != null; part = part.parent)
            {
                Assert.IsTrue(Shown(part) && part.resolvedStyle.opacity > 0.9f, $"{where}: {part.name} hides '{words.Words}'");
            }
        }

        // A line of the ship: as far as the column goes, beside its icon, and clear of everything else.
        private void CheckLine(PopUp line, Rect ship, VisualElement[] panels, string where)
        {
            var at = line.worldBound;
            CheckSeen(line, where);
            // The money is as wide as the column.
            Assert.AreEqual(panels[3].worldBound.xMax, at.xMax, 0.6f, $"{where}: as far as the column goes");
            Assert.LessOrEqual(at.yMax, panels[0].worldBound.yMin, $"{where}: on the ship's panel");
            Assert.LessOrEqual(MessageIcon.worldBound.xMax, at.xMin, $"{where}: on its icon");
            Assert.IsFalse(at.Overlaps(ship), $"{where}: the message at {at} covers the ship at {ship}");
            // The head of the ship reaches out of its panel in a line.
            foreach (var panel in panels.Append(_root.Q("ship-head")).Where(Shown))
            {
                Assert.IsFalse(at.Overlaps(panel.worldBound), $"{where}: the message at {at} covers {panel.name} at {panel.worldBound}");
                Assert.IsFalse(MessageIcon.worldBound.Overlaps(panel.worldBound), $"{where}: the icon of the messages covers {panel.name}");
            }
            var words = line.Q<Label>(className: "words");
            var visibleWords = line.Q(className: "window") ?? words;
            Assert.Greater(visibleWords.layout.width, 50, $"{where}: hardly any room for '{words.text}'");
            Assert.LessOrEqual(words.layout.height, line.contentRect.height, $"{where}: '{words.text}' is cut");
        }
    }
}
