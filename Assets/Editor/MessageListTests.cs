using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // What the ship in view has to say, on top of its panel.
    public partial class ShipyardTests
    {
        private const string Stuck = "No fuel route";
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
            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return SetCharge(ship, 0);
            yield return Within(5, () => Said() == $"{Sold} | {Flat} | {Stuck}");
            yield return Arrive();
            Assert.IsTrue(Says(badge, "error"), "The worst of them");
            Assert.AreEqual("3", MessageCount);
            Assert.AreEqual(MessageIcon.worldBound.center.y, Lines()[2].worldBound.center.y, 1, "The worst beside the icon");
            Assert.Less(Lines()[1].worldBound.yMax, Lines()[2].worldBound.yMin);
            Assert.Less(Lines()[0].worldBound.yMax, Lines()[1].worldBound.yMin);

            // Each in its own time, and the others move down.
            var above = Lines()[1].worldBound.y;
            Release();
            PassLines(MessageTime.Seconds(MessageLevel.Info, Sold + "+$70", false) + 0.1);
            Assert.AreEqual($"{Flat} | {Stuck}", Said());
            Assert.AreEqual("2", MessageCount, "A receipt is over with its line");
            PassLines(MessageTime.Seconds(MessageLevel.Error, Stuck, false));
            Assert.AreEqual("", Said());
            Assert.IsTrue(Shown(panel) && Says(badge, "error"), "It still cannot go on");
            Assert.AreEqual(("2", PanelSize.Icon), (MessageCount, SizeOf(panel)));

            // A tap brings back what still lasts. With one of them pushed away, the next tap brings that one back.
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual($"{Flat} | {Stuck}", Said());
            Assert.AreEqual(PanelSize.Open, SizeOf(panel));
            yield return Arrive();
            // To the pixel, which is 1.7 points in the small window of a test.
            Assert.AreEqual(above, Lines()[0].worldBound.y, 2);
            var (at, under) = (Lines()[1].worldBound.center, Lines()[1].worldBound.y);
            var pixel = 1 / Lines()[1].scaledPixelsPerPoint;
            Touch(0, at, TouchPhase.Began);
            Touch(0, at - new Vector2(80, 0), TouchPhase.Moved);
            Touch(0, at - new Vector2(80, 0), TouchPhase.Ended);
            Assert.AreEqual((Flat, "2"), (Said(), MessageCount));
            var place = Lines()[0].worldBound.y;
            yield return null;
            yield return null;
            Assert.Less(Lines()[0].worldBound.y, place + 45, "It moves, it does not jump");
            yield return Within(2, () => Mathf.Abs(Lines()[0].worldBound.y - under) < pixel);
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual($"{Flat} | {Stuck}", Said());

            // With all of them there, a tap closes the list. Closed is closed.
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual(("", "2", PanelSize.Icon), (Said(), MessageCount, SizeOf(panel)));
            SetPhase(ship, CollectionPhase.NoBuyer);
            yield return SetCharge(ship, 0.9);
            yield return Within(5, () => MessageCount == "1");
            Assert.AreEqual("", Said());
            Assert.IsTrue(Says(badge, "error"));
            SetPhase(ship, CollectionPhase.Idle);
            yield return Within(5, () => !Shown(panel));

            // It stays closed in the next game, until it is opened.
            yield return LaunchMochi();
            HoldBattery(Ship(World));
            SetPhase(Ship(World), CollectionPhase.NoFuelRoute);
            yield return Within(5, () => MessageCount == "1");
            Assert.AreEqual("", Said());
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual(Stuck, Said());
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
            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return Within(5, () => Lines().Count == 1);
            yield return Arrive();
            CheckSeen(Lines()[0], "one line");
            SetSale(ship);
            yield return SetCharge(ship, 0);
            yield return Within(5, () => Lines().Count == 3);
            yield return Arrive();
            foreach (var line in Lines())
            {
                CheckSeen(line, "three lines");
            }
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
            IEnumerator Quiet(string says, string where)
            {
                yield return Within(5, () => status.text == says && Shown(panel));
                yield return Holds(() => Said() == "", where);
                Assert.IsTrue(Shown(badge) && Says(badge, "error"), $"{where}: its sign stays");
                Assert.AreEqual(("1", PanelSize.Icon), (MessageCount, SizeOf(panel)), where);
            }

            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return Quiet(Stuck, "Open");
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return Within(5, () => status.text == "In orbit" && !Shown(panel));
            selection.SetSingleton(new ShipSelection { Ship = ship });
            yield return Quiet(Stuck, "Another ship and back");

            // A tap shows it all the same, with all of its time.
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual(Stuck, Said(), "Asked for");
            yield return LayoutSettles();
            PassLines(MessageTime.Seconds(MessageLevel.Error, Stuck, false) - 1.5);
            Assert.AreEqual(Stuck, Said(), "Its time began with the tap");
            // Stuck for another reason, the panel says that one.
            SetPhase(ship, CollectionPhase.NoBuyer);
            yield return Within(5, () => status.text == "No buyer" && Said() == "");
            yield return Quiet("No buyer", "Another reason");

            foreach (var size in new[] { PanelSize.Line, PanelSize.Icon })
            {
                yield return Fold(null, "ship-toggle", size);
                yield return Quiet("No buyer", $"Closing is no news, {size}");
            }
            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return Within(5, () => Said() == Stuck);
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
                SetPhase(first, CollectionPhase.NoFuelRoute);
                SetPhase(second, CollectionPhase.NoFuelRoute);
                yield return Within(5, () => MessageCount == "1" && Shown(MessageIcon));
                SpaceJunkyardTests.Submit(MessageIcon);
                SetSale(first);
                yield return Within(5, () => Lines().Count == 2);
                yield return Arrive();
                Assert.AreEqual(PanelSize.Line, SizeOf(ship), "Two lines take the room");

                using var selection = World.CreateEntityQuery(typeof(ShipSelection));
                selection.SetSingleton(new ShipSelection { Ship = second });
                yield return Within(5, () => MessageCount == "1");
                yield return Holds(() => Said() == "", "The state line says it");
                Assert.AreEqual((PanelSize.Open, Stuck, "1"), (SizeOf(ship), status.text, MessageCount));

                // Read while the panel was closed, it does not come back with a layout whose panel is open.
                yield return Fold(resources, "ship-toggle", PanelSize.Line);
                SpaceJunkyardTests.Submit(MessageIcon);
                Assert.AreEqual(Stuck, Said());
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

        // The state line has room for one of them, so the other comes as a message.
        [UnityTest]
        public IEnumerator WhatTheOpenPanelDoesNotSayStillComes()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var status = _flight.Q<Label>("status");
            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return Within(5, () => status.text == Stuck && MessageCount == "1");
            Assert.AreEqual("", Said());
            yield return SetCharge(ship, 0);
            yield return Within(5, () => MessageCount == "2");
            Assert.AreEqual((Stuck, Flat), (status.text, Said()), "The state line keeps the worse one");
            yield return LayoutSettles();
            PassLines(20);
            Assert.AreEqual(("", "2"), (Said(), MessageCount));
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual($"{Flat} | {Stuck}", Said(), "Asked for");

            // The other way round, and what has come once does not come again.
            SetPhase(ship, CollectionPhase.Idle);
            yield return SetCharge(ship, 0.9);
            yield return Within(5, () => Said() == "" && !Shown(_flight.Q("message-panel")));
            yield return SetCharge(ship, 0);
            yield return Within(5, () => status.text == Flat && MessageCount == "1");
            Assert.AreEqual("", Said());
            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return Within(5, () => status.text == Stuck && MessageCount == "2");
            Assert.AreEqual(Flat, Said(), "It lost its place to the worse one");
            yield return LayoutSettles();
            PassLines(20);
            SetPhase(ship, CollectionPhase.Idle);
            yield return Within(5, () => status.text == Flat);
            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return Within(5, () => status.text == Stuck);
            yield return Holds(() => Said() == "", "Seen before");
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

        // Its second burn may take the last energy, and it arrives all the same. Badge, state line and message agree.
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
            yield return Within(5, () => Said() == Flat);
            Assert.AreEqual((Flat, "1"), (status.text, MessageCount));
            Assert.IsTrue(Says(badge, "warning", "empty"));

            // A trip whose first burn is still ahead needs the energy that is not there.
            World.SetComponentData(ship, OrbitTransfer.Plan(orbit, ahead, mass, preparation: 1000));
            yield return Holds(() => status.text == Flat && MessageCount == "1" && Says(badge, "warning", "empty"), "It waits for its first burn");
        }

        [UnityTest]
        public IEnumerator ARefusedOrderSaysWhyThoughTheListIsClosed()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return CloseShip();
            var ship = Ship(World);
            var panel = _flight.Q("message-panel");
            HoldBattery(ship);
            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return Within(5, () => Said() == Stuck);
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual("", Said());
            var order = World.GetComponentData<Collector>(ship);
            order.Finish();
            World.SetComponentData(ship, order);
            yield return SetCells(ship, 5);
            SetFuel(ship, 0);
            yield return Within(5, () => _flight.Q("collect").enabledSelf && !Shown(panel));

            PressFlight("collect");
            yield return Within(5, () => Said() == Stuck);
            Assert.AreEqual(PanelSize.Open, SizeOf(panel));
            yield return LayoutSettles();

            // The next try fails for another reason, which takes the place of the first.
            SetPhase(ship, CollectionPhase.NoBuyer);
            yield return Within(3, () => Said() == "No buyer");
            Assert.AreEqual("1", MessageCount);
            yield return LayoutSettles();
            PassLines(20);
            Assert.AreEqual(("", "1", PanelSize.Icon), (Said(), MessageCount, SizeOf(panel)), "Closed again");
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
            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return Within(5, () => Said() == Stuck);
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return Within(5, () => Said() == "");
            Assert.IsEmpty(_flight.Q("messages").Query<PopUp>().Where(line => line.Running).ToList(), "At once");
            selection.SetSingleton(new ShipSelection { Ship = ship });
            yield return Within(5, () => Said() == Stuck);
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
        public IEnumerator ALongReceiptComesBackWhileItStillRuns()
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
                yield return Seconds((float)MessageTime.Seconds(MessageLevel.Info, said + "+$70", false) + 0.3f);
                Assert.AreEqual(said, Said(), "Its words still run");
                yield return Visit(other, ship);
                Assert.AreEqual(said, Said(), "Not read to its end");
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

        // On a small phone the list and the ship share little height: whichever came last has it.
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
                SetPhase(entity, CollectionPhase.NoFuelRoute);
                yield return Within(5, () => MessageCount == "1" && Shown(MessageIcon));
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Fold(resources, "ship-toggle", PanelSize.Open);
                yield return Holds(() => Said() == "", "Another layout is no news");
                SpaceJunkyardTests.Submit(MessageIcon);
                Assert.AreEqual(Stuck, Said());
                yield return Arrive();
                Assert.AreEqual(PanelSize.Open, SizeOf(ship), "One line always has room");
                CheckLeftColumn(resources, rows, ship, "one line");

                SetSale(entity);
                yield return Within(5, () => Lines().Count == 2);
                yield return Arrive();
                Assert.AreEqual(PanelSize.Line, SizeOf(ship), "It gives way");
                Assert.IsTrue(Shown(_root.Q("collect")) && Shown(_root.Q("sell")));
                CheckLeftColumn(resources, rows, ship, "two lines");

                // The player wants the ship, so the messages get shorter. The worst stays in sight, and the rest scrolls.
                SpaceJunkyardTests.Submit(_root.Q<Button>("ship-toggle"));
                yield return Arrive();
                Assert.AreEqual(PanelSize.Open, SizeOf(ship));
                Assert.AreEqual(52, rows.layout.height, 0.6f);
                Assert.IsTrue(Inside(rows.worldBound, Lines()[1].worldBound), "The worst");
                CheckLeftColumn(resources, rows, ship, "scrolls");
                Assert.IsFalse(Shown(rows.verticalScroller), "No scroll bar");
                Assert.IsNull(rows.hierarchy.Children().FirstOrDefault(part => part.ClassListContains("fade")), "No box on the sky");

                // The ship's panel goes on with the worse one, so this one comes. It takes the room again.
                yield return SetCharge(entity, 0);
                yield return Within(5, () => MessageCount == "3");
                Assert.AreEqual(3, Lines().Count);
                yield return Arrive();
                Assert.AreEqual(PanelSize.Line, SizeOf(ship));
                CheckLeftColumn(resources, rows, ship, "three lines");
                yield return SetCharge(entity, 0.9);
                Release();
                PassLines(20);
                yield return Within(2, () => SizeOf(ship) == PanelSize.Open);
                Assert.AreEqual("1", MessageCount);

                // Closed by the player it stays closed.
                yield return Fold(resources, "ship-toggle", PanelSize.Icon);
                SpaceJunkyardTests.Submit(MessageIcon);
                yield return Arrive();
                Assert.AreEqual(Stuck, Said());
                Assert.AreEqual(PanelSize.Icon, SizeOf(ship));
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // A line that opens passes every height, also the one where the list begins to scroll. The open panel of the ship gives
        // way to the lines on it, which moves them. It folds on the smallest phone.
        [UnityTest]
        public IEnumerator TheOpenShipSettlesWhereItFolds()
        {
            yield return new EnterPlayMode();
            yield return SweepOpenShip(Phones[0], 130);
            Assert.IsTrue(_swept.Folds && _swept.Opens, "Both sizes");
        }

        // With more room it cuts its values first.
        [UnityTest]
        public IEnumerator TheOpenShipSettlesWhereItCutsItsValues()
        {
            yield return new EnterPlayMode();
            yield return SweepOpenShip(Phones[2], 100);
            Assert.IsTrue(_swept.Cuts, "Some values out of sight");
        }

        // With less motion the lines are as high as their words need. Only around the limit of the list, as the rest is the same.
        [UnityTest]
        public IEnumerator TheOpenShipSettlesUnderWrappedLines()
        {
            yield return new EnterPlayMode();
            var reduced = UiMotion.Reduced;
            UiMotion.Reduced = true;
            try
            {
                yield return SweepOpenShip(Phones[0], 130, 2);
                Assert.IsTrue(_swept.Wraps, "More than one row of words");
            }
            finally
            {
                UiMotion.Reduced = reduced;
            }
        }

        private (bool Folds, bool Opens, bool Cuts, bool Wraps) _swept;

        // Three lines on the ship, through every height up to the limit of the list and back, a little further between two
        // pixels each time. Or only from so many pixels below that limit. The layout settles at once.
        private IEnumerator SweepOpenShip((string Name, int Width, int Height, float Dpi) phone, int size, int? below = null)
        {
            yield return LaunchMochi();
            _root = _flight;
            _swept = default;
            var entity = Ship(World);
            HoldBattery(entity);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var ship = _root.Q("selection-panel");
            var values = _root.Q<ScrollView>("ship-values");
            var rows = _root.Q<ScrollView>("messages");
            var lines = _root.Q("message-lines");
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var heights = new List<string>();
            try
            {
                UiSize.Choose(size);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, phone.Width, phone.Height, phone.Dpi);
                yield return Fold(resources, "ship-toggle", PanelSize.Open);
                SetPhase(entity, CollectionPhase.NoFuelRoute);
                yield return SetCharge(entity, 0);
                SetSale(entity);
                yield return Within(5, () => MessageCount == "3");
                if (Lines().Count < 3)
                {
                    SpaceJunkyardTests.Submit(MessageIcon);
                }
                yield return Arrive();
                Assert.AreEqual(3, Lines().Count);
                _swept.Wraps = Lines().Select(line => line.Q<RoleText>(className: "words"))
                    .Any(words => words.layout.height > 1.8f * words.resolvedStyle.fontSize);
                var pixel = _root.panel.visualTree.layout.width / phone.Width;
                var most = 0.4f * _root.Q<SafeArea>().layout.height + 4;
                lines.RegisterCallback<GeometryChangedEvent>(evt =>
                {
                    heights.Add($"{evt.newRect.height} ({SizeOf(ship)} {ship.layout.height}, values {values.layout.height})");
                    if (heights.Count == 5)
                    {
                        Debug.Log($"HEIGHTS {string.Join(" ", heights)}");
                    }
                });
                var least = below == null ? 50 : most - below.Value * pixel;
                var steps = Mathf.CeilToInt(3 * (most - least) / pixel) + 6;
                for (var way = 0; way < 4; way++)
                {
                    ship.style.bottom = 8 + 0.25f * way * pixel;
                    for (var step = 0; step <= steps; step++)
                    {
                        lines.style.height = least + (way % 2 == 0 ? step : steps - step) * pixel / 3;
                        heights.Clear();
                        yield return null;
                        var where = $"way {way}, {lines.style.height.value.value} high";
                        Assert.Less(heights.Count, 4, $"{where}: {string.Join(" ", heights)}");
                        Assert.AreEqual(Mathf.Min(most, lines.layout.height), rows.layout.height, 1.1f * pixel, $"{where}: the list");
                        var open = SizeOf(ship) == PanelSize.Open;
                        _swept.Opens |= open;
                        _swept.Folds |= !open;
                        _swept.Cuts |= open && values.layout.height < values.Q("meters").layout.height - 1;
                    }
                }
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
            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return Within(5, () => Said() == Stuck);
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
            var (edge, clay) = (line.Q("fade-right"), line.resolvedStyle.backgroundColor);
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

        // The receipt of a full hold on the smallest phone, in every language. Its last letter stands clear of the soft edge for
        // a moment before it leaves. Three of the longest take the time they take in the game, and the others are stepped.
        [UnityTest]
        public IEnumerator AFullHoldIsReadToItsEndOnTheSmallestPhone()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var text = (Localizer)LocalizerHost.Current;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                _flight.Query<PopUp>().ForEach(message => message.Closable = false);
                var sales = 0;
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    yield return LayoutSettles();
                    yield return LinesAreGone();
                    var order = World.GetComponentData<Collector>(ship);
                    order.LastSale = new CargoSale { Number = ++sales, Cells = 24, Paid = 240 };
                    World.SetComponentData(ship, order);
                    yield return Within(5, () => Lines().Count == 1);
                    var line = Lines()[0];
                    Assert.AreEqual("+$240", line.Q<RoleText>(className: "value").Words, language.Code);
                    if (language.Code is "de" or "pl" or "ru")
                    {
                        yield return CheckReadToItsEnd(line, language.Code);
                        continue;
                    }
                    yield return null;
                    yield return null;
                    StepToItsEnd(line, language.Code);
                }
                Assert.AreEqual(text.Set.All.Count, sales);
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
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
            PressFlight("again");
            yield return Within(5, () => _flight.Q<WaitingDots>("again-buying").Moving);
            var other = AddShip(ship);
            World.AddComponentData(other, new ShipNumber { Value = 9 });
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return Within(5, () => ShipTiles().Any(tile => tile.ClassListContains("chosen") && tile.ClassListContains("unknown")));
            Assert.IsFalse(again.ClassListContains("unknown"), "Not the ship in view");
            Assert.AreEqual(photo, picture.style.backgroundImage);
        }

        private static void StepToItsEnd(PopUp line, string where)
        {
            const float step = 0.02f;
            var words = line.Q(className: "words");
            var window = line.Q(className: "window");
            var runs = words.layout.width > window.layout.width + 0.5f;
            // Words that fit are in sight all the time.
            var right = runs ? line.Q("fade-right").layout.xMin : window.layout.width + 0.5f;
            var clear = 0f;
            for (var passed = 0f; line.Shown; passed += step)
            {
                Assert.Less(passed, 30, $"{where}: it never leaves");
                clear += words.layout.width + words.style.translate.value.x.value < right ? step : 0;
                line.Pass(step);
            }
            Assert.Greater(clear, 1, $"{where}: {words.layout.width} points of words in {window.layout.width}, read to their end");
            if (runs)
            {
                CheckNumberIsClear(line, where);
            }
        }

        // Where the words rest at their end, which is also where they are when the line leaves.
        private static void CheckNumberIsClear(PopUp line, string where)
        {
            var words = line.Q<RoleText>(className: "words");
            var number = words.MeasureTextSize("24", 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
            var right = words.layout.width + words.style.translate.value.x.value;
            var (from, to) = (line.Q("fade-left").layout.xMax, line.Q("fade-right").layout.xMin);
            Assert.Greater(number, 8, where);
            Assert.IsTrue(right - number >= from && right <= to,
                $"{where}: the number from {right - number} to {right} is not clear of the soft edges at {from} and {to}");
        }

        private static IEnumerator CheckReadToItsEnd(PopUp line, string where)
        {
            StringAssert.EndsWith("24", line.Q<RoleText>(className: "words").Words, where);
            var words = line.Q(className: "words");
            var window = line.Q(className: "window");
            var (before, after) = (line.Q("fade-left"), line.Q("fade-right"));
            yield return null;
            yield return null;
            Assert.Greater(words.layout.width, window.layout.width + 1, $"{where}: it fits, so it shows nothing");
            Assert.AreEqual(window.worldBound.xMin, words.worldBound.xMin, 0.6f, $"{where}: it begins with its first letter");
            Assert.IsFalse(before.ClassListContains("shown"), $"{where}: no soft edge on the first letter");
            var end = Time.realtimeSinceStartup + 30;
            var clear = 0f;
            while (line.Shown)
            {
                Assert.Less(Time.realtimeSinceStartup, end, $"{where}: it never leaves");
                Assert.IsFalse(line.Kept || line.Held, where);
                clear += words.worldBound.xMax < after.worldBound.xMin ? Time.unscaledDeltaTime : 0;
                yield return null;
            }
            Assert.Greater(clear, 1, $"{where}: the last letter stands clear of the soft edge");
            CheckNumberIsClear(line, where);
        }

        // As a line it does not show its state, so every trouble comes as a message.
        private IEnumerator CloseShip()
        {
            _root = _flight;
            yield return Fold(null, "ship-toggle", PanelSize.Line);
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

        // A line on its way out keeps its words, also while the next one already waits for its place.
        private IEnumerator LinesAreGone()
        {
            yield return Within(5, () => _flight.Q("messages").Query<PopUp>().ToList().All(line => !line.Running));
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
            var window = line.Q(className: "window").worldBound;
            Assert.Greater(list.height, 40, $"{where}: the list is closed");
            Assert.IsTrue(Inside(list, line.worldBound), $"{where}: the list at {list} cuts off '{words.Words}' at {line.worldBound}");
            Assert.IsTrue(Inside(_root.panel.visualTree.worldBound, list), $"{where}: the list at {list} leaves the screen");
            Assert.IsTrue(Inside(line.worldBound, window), $"{where}: the words of '{words.Words}' leave their line");
            Assert.GreaterOrEqual(window.height, words.resolvedStyle.fontSize * 1.2f, $"{where}: '{words.Words}' is cut above or below");
            Assert.Greater(words.worldBound.width, 10, $"{where}: no words");
            var value = line.Q(className: "value");
            Assert.LessOrEqual(value.layout.height, value.resolvedStyle.fontSize * 1.8f, $"{where}: an amount is on one line");
            Assert.AreEqual(window.xMin, words.worldBound.xMin, 0.6f, $"{where}: it begins with its first word");
            Assert.AreEqual(window.center.y, words.worldBound.center.y, 1, $"{where}: '{words.Words}' is off its line");
            Assert.AreEqual(words.worldBound.xMax > window.xMax + 1, line.Q("fade-right").ClassListContains("shown"),
                $"{where}: '{words.Words}' ends at a soft edge if it goes on");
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
            Assert.AreEqual(panels[0].worldBound.xMax, at.xMax, 0.6f, $"{where}: as far as the column goes");
            Assert.LessOrEqual(at.yMax, panels[0].worldBound.yMin, $"{where}: on the ship's panel");
            Assert.LessOrEqual(MessageIcon.worldBound.xMax, at.xMin, $"{where}: on its icon");
            Assert.IsFalse(at.Overlaps(ship), $"{where}: the message at {at} covers the ship at {ship}");
            foreach (var panel in panels)
            {
                Assert.IsFalse(at.Overlaps(panel.worldBound), $"{where}: the message at {at} covers {panel.name} at {panel.worldBound}");
                Assert.IsFalse(MessageIcon.worldBound.Overlaps(panel.worldBound), $"{where}: the icon of the messages covers {panel.name}");
            }
            var (words, window) = (line.Q<Label>(className: "words"), line.Q(className: "window"));
            // Beside an amount on the smallest phone they run.
            Assert.Greater(window.layout.width, 50, $"{where}: hardly any room for '{words.text}'");
            Assert.LessOrEqual(words.layout.height, line.contentRect.height, $"{where}: '{words.text}' is cut");
        }
    }
}
