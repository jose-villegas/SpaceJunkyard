using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shared.Localization;
using Shared.Haptics;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // Parts stand on the clay under the finger. Beside it they stay too, see-through, and the ship cannot leave. Nobody can put
    // one too deep into other clay, but a design from before that rule may have it there and still flies.
    public partial class ShipyardTests
    {
        // The one that the finger is on. Its copies have others.
        private YardHand FirstHand => Hidden<List<YardHand>>("_hands")[0];

        [UnityTest]
        public IEnumerator LetGoInTheAirAPartStaysThere()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            OpenDesign(Bare());
            yield return RoomMade();
            Touch(0, _root.Q("tank.standard").worldBound.center, TouchPhase.Began);
            var empty = CarryOff();
            var place = Part(1).Position;
            Touch(0, empty, TouchPhase.Ended);
            Assert.AreEqual(2, Count());
            Assert.AreEqual(place, Part(1).Position);
            yield return Settle();
            Assert.IsFalse(FirstHand.Clay.Shown);
            AssertStray(1);
            yield return AssertRejected("Not attached: Fuel tank\nMissing: Booster, Solar wing, Collector, Hold");
            // Taken from there onto the ship it holds.
            Touch(0, At(Part(1).Position), TouchPhase.Began);
            var on = CarryUntil(() => true);
            Touch(0, on, TouchPhase.Ended);
            yield return Settle();
            AssertStray();
            Press("undo");
            Assert.AreEqual(place, Part(1).Position);
            yield return Settle();
            AssertStray(1);
            Press("undo");
            Assert.AreEqual(1, Count(), "One step each");
            yield return Settle();
            AssertStray();
        }

        [UnityTest]
        public IEnumerator TooDeepAPartWaitsWhereItFittedAndIsFeltOnce()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            yield return RoomMade();
            var motor = new ClayTouchTests.Motor();
            GameHaptics.Use(new Haptics(motor, () => Time.realtimeSinceStartupAsDouble));
            var part = Count();
            Touch(0, _root.Q("hold.large").worldBound.center, TouchPhase.Began);
            CarryUntil(() => true);
            CarryOff();
            motor.Pulses.Clear();
            var deep = Carry(1, () => Hidden<HandStay>("_stay").Waits);
            Assert.AreEqual(1, Thuds(motor));
            for (var i = 0; i < 12; i++)
            {
                Touch(0, deep + (i % 2 * 8 - 4) * Vector2.right, TouchPhase.Moved);
                Assert.IsTrue(Hidden<HandStay>("_stay").Shown.Fits, "It shows where it fits");
                yield return null;
            }
            Touch(0, deep, TouchPhase.Moved);
            var place = Part(part).Position;
            Touch(0, deep, TouchPhase.Ended);
            Assert.AreEqual(place, Part(part).Position);
            Assert.AreEqual((HapticPrimitive.Thud, 0.8f), motor.Pulses.Last());
            Assert.AreEqual(1, Thuds(motor), "Neither trembling nor letting go is felt again");
            yield return Settle();
            AssertStray();

            motor.Pulses.Clear();
            Touch(0, _root.Q("tank.standard").worldBound.center, TouchPhase.Began);
            Touch(0, CarryOff(), TouchPhase.Ended);
            Assert.AreEqual(0, Thuds(motor), "It may stay in the air");
            yield return Settle();
            AssertStray(part + 1);
        }

        [UnityTest]
        public IEnumerator PushedByKeysAPartStopsAsDeepAsItMayGo()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            yield return RoomMade();
            var motor = new ClayTouchTests.Motor();
            GameHaptics.Use(new Haptics(motor, () => Time.realtimeSinceStartupAsDouble));
            var tank = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == "tank.standard");
            Select(tank);
            Press("offset");
            _root.Q("space").Focus();
            motor.Pulses.Clear();
            // It hangs below the hull, so up is into it.
            var up = YardView.IsShallow(Eye.forward) ? KeyCode.UpArrow : KeyCode.PageUp;
            for (var i = 0; i < 6; i++)
            {
                Key(up);
            }
            var (deepest, revision) = (Part(tank).Position, _yard.Draft.Revision);
            for (var i = 0; i < 6; i++)
            {
                Key(up);
            }
            Assert.AreEqual(deepest, Part(tank).Position);
            Assert.AreEqual(revision, _yard.Draft.Revision, "Nothing to undo");
            Assert.AreEqual(1, Thuds(motor));
            yield return Settle();
            AssertStray();
            Press("launch");
            yield return Within(10, () => Launches() == 1);
            yield return EnterOrbit();
        }

        [UnityTest]
        public IEnumerator TheFirstMochiStillFliesWithItsPartsTooDeep()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var design = ShipBlueprintTests.FirstMochi();
            var tank = design.Parts.FindIndex(part => part.Id == "tank.standard");
            OpenDesign(design);
            yield return Settle();
            yield return RoomMade();
            Select(tank);
            Press("offset");
            _root.Q("space").Focus();
            AssertStray();
            Assert.AreEqual("", Status());
            // Too deep already, it may come out of the hull above it, but not go farther in.
            var motor = new ClayTouchTests.Motor();
            GameHaptics.Use(new Haptics(motor, () => Time.realtimeSinceStartupAsDouble));
            var (place, revision) = (Part(tank).Position, _yard.Draft.Revision);
            var shallow = YardView.IsShallow(Eye.forward);
            Key(shallow ? KeyCode.UpArrow : KeyCode.PageUp);
            Assert.AreEqual((place, revision), (Part(tank).Position, _yard.Draft.Revision));
            Assert.AreEqual(1, Thuds(motor));
            Key(shallow ? KeyCode.DownArrow : KeyCode.PageDown);
            Assert.Less(Part(tank).Position.y, place.y - 0.01f);
            Assert.AreEqual(1, Thuds(motor));
            Press("undo");
            Assert.AreEqual(place, Part(tank).Position);
            yield return Settle();
            Press("launch");
            yield return Within(10, () => Launches() == 1);
            yield return EnterOrbit();
        }

        // About its middle, so that one end comes out as the other goes in. Boosters stop where they would burn the hull.
        [UnityTest]
        public IEnumerator EveryPartOfMochiButTheBoostersTurnsByARightAngleBothWays()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            var motor = new ClayTouchTests.Motor();
            GameHaptics.Use(new Haptics(motor, () => Time.realtimeSinceStartupAsDouble));
            var keys = new[] { (KeyCode.RightArrow, KeyCode.LeftArrow), (KeyCode.UpArrow, KeyCode.DownArrow), (KeyCode.PageUp, KeyCode.PageDown) };
            foreach (var part in Enumerable.Range(1, Count() - 1).Where(part => Part(part).Id != "drive.booster"))
            {
                Select(part);
                Press("turn");
                _root.Q("space").Focus();
                foreach (var (there, back) in keys)
                {
                    var (place, turn) = (Part(part).Position, Part(part).Rotation);
                    foreach (var (key, times, angle) in new[] { (there, 6, 90), (back, 12, 90), (there, 6, 0) })
                    {
                        for (var i = 0; i < times; i++)
                        {
                            Key(key);
                        }
                        var where = $"{Part(part).Id} {part}, {times} times {key}";
                        Assert.AreEqual(angle, Quaternion.Angle(turn, Part(part).Rotation), 0.1f, where);
                        Assert.Less(Vector3.Distance(place, Part(part).Position), 0.06f, where);
                    }
                }
            }
            Assert.AreEqual(0, Thuds(motor));
        }

        [UnityTest]
        public IEnumerator TurnedDeepIntoTheHullAPartStaysAsItWasLeft()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            yield return RoomMade();
            var tank = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == "tank.standard");
            var (place, home) = (Part(tank).Position, Part(tank).Rotation);
            Select(tank);
            Press("turn");
            yield return DragRing(2, 20, 90);
            var turn = Part(tank).Rotation;
            Assert.Less(Quaternion.Angle(Quaternion.AngleAxis(90, Vector3.forward) * home, turn), 4);
            AssertNear(place, Part(tank).Position);
            place = Part(tank).Position;
            Press("place");
            Touch(0, At(place), TouchPhase.Began);
            Touch(0, At(place), TouchPhase.Ended);
            Assert.AreEqual((place, turn), (Part(tank).Position, Part(tank).Rotation), "Only touched");
            yield return Settle();
            AssertStray();
            Press("save");
            yield return StartOver();
            OpenSaved();
            AssertNear(place, Part(tank).Position);
            Assert.Less(Quaternion.Angle(turn, Part(tank).Rotation), 0.1f);
        }

        // The hull is above it.
        [UnityTest]
        public IEnumerator WithARingInHandTheWheelTakesAPartOutAndInToTheLimit()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            yield return RoomMade();
            var tank = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == "tank.standard");
            var (home, start) = (Part(tank).Position, Part(tank).Rotation);
            Select(tank);
            Press("turn");
            yield return null;
            yield return null;
            var path = Enumerable.Range(0, 7).Select(i => Ring(2, 20 + 15 * i)).ToArray();
            Point(EventType.MouseDown, path[0]);
            foreach (var point in path)
            {
                Point(EventType.MouseDrag, point);
            }
            Assert.Greater(Quaternion.Angle(start, Part(tank).Rotation), 80);
            AssertNear(home, Part(tank).Position);
            Scroll(path[^1], 1);
            Assert.AreEqual(home.y - 0.1f, Part(tank).Position.y, 1e-3f, "Out");
            Scroll(path[^1], -1);
            Assert.AreEqual(home.y, Part(tank).Position.y, 1e-3f, "And back");
            Scroll(path[^1], -1, 3);
            var deepest = Part(tank).Position.y;
            Assert.Less(deepest, home.y + 0.12f, "A third stays in sight");
            Scroll(path[^1], -1);
            Assert.AreEqual(deepest, Part(tank).Position.y, 5e-3f, "No deeper");
            Point(EventType.MouseUp, path[^1]);
        }

        [UnityTest]
        public IEnumerator WhatHangsOnAMisplacedPartStraysWithIt()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var design = Bare();
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.14f, -1.62f)));
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.14f, -2.52f)));
            OpenDesign(design);
            yield return Settle();
            yield return RoomMade();
            AssertStray();
            var arm = Part(2).Position - Part(1).Position;
            // The other one is in front of it.
            Hold(1);
            Touch(0, At(Part(1).Position), TouchPhase.Began);
            Touch(0, CarryOff(), TouchPhase.Ended);
            yield return Settle();
            AssertStray(1, 2);
            // And back again both in one.
            Hold(1);
            Touch(0, At(Part(1).Position), TouchPhase.Began);
            CarryUntil(() => true);
            Assert.AreEqual(arm.magnitude, Vector3.Distance(Part(1).Position, Part(2).Position), 0.001f);
            Touch(0, Bench().center, TouchPhase.Canceled);
        }

        // From the list, over the middle, where it is one part, and to the side.
        [UnityTest]
        public IEnumerator APairIsCarriedAndLetGoAsOne()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            OpenDesign(Bare());
            yield return RoomMade();
            typeof(Shipyard).GetField("_count", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, 2);
            Touch(0, _root.Q("tank.standard").worldBound.center, TouchPhase.Began);
            CarryUntil(() => FirstHand.Held.Middle);
            var aside = CarryUntil(() => !FirstHand.Held.Middle && Hidden<List<YardHand>>("_hands")[1].Held.Fits);
            Touch(0, aside, TouchPhase.Ended);
            Assert.AreEqual(3, Count());
            Assert.AreEqual(Part(1).Group, Part(2).Group);
            Assert.AreNotEqual(0, Part(1).Group);
            Assert.AreEqual(Vector3.Scale(Part(1).Position, new Vector3(1, 1, -1)), Part(2).Position);
            yield return Settle();
            AssertStray();
            // Taken by one of them, both go, and in the middle one is left.
            Touch(0, At(Part(1).Position), TouchPhase.Began);
            Touch(0, CarryUntil(() => FirstHand.Held.Middle), TouchPhase.Ended);
            Assert.AreEqual(2, Count());
            Assert.AreEqual(0, Part(1).Group);
            Assert.AreEqual(0, Part(1).Position.z, 0.001f);
            yield return Settle();
            AssertStray();
            Press("undo");
            Assert.AreEqual(3, Count());
            Press("undo");
            Assert.AreEqual(1, Count(), "One step each");
        }

        [UnityTest]
        public IEnumerator EveryCopyMakesTheSameMove([Values(2, 3)] int count)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            // Nearer, one of three would be too deep in the cabin, and the arrows could stop.
            OpenDesign(Around(count, count == 2 ? 1.62f : 1.9f));
            yield return RoomMade();
            Select(1);
            yield return Within(3, () => _root.Q<Label>("tag").text.EndsWith($" \u00d7{count}"));
            _root.Q("space").Focus();
            foreach (var tool in new[] { "offset", "turn" })
            {
                Press(tool);
                foreach (var key in new[] { KeyCode.PageUp, KeyCode.RightArrow, KeyCode.UpArrow })
                {
                    var before = Enumerable.Range(1, count).Select(Part).Select(part => part.Copy()).ToArray();
                    var revision = _yard.Draft.Revision;
                    Key(key);
                    Assert.AreEqual(revision + 1, _yard.Draft.Revision, $"{tool} {key}: one step");
                    for (var i = 1; i < count; i++)
                    {
                        var (one, other) = (Part(1), Part(1 + i));
                        Assert.AreEqual(Vector3.Distance(before[0].Position, one.Position), Vector3.Distance(before[i].Position, other.Position), 1e-4f);
                        Assert.AreEqual(Quaternion.Angle(before[0].Rotation, one.Rotation), Quaternion.Angle(before[i].Rotation, other.Rotation), 0.1f);
                        Assert.AreEqual(one.Position.x, other.Position.x, 1e-4f, $"{tool} {key}: side by side");
                    }
                }
            }
            // Only the chosen one goes. The others stay where they are, and go together from then on.
            var others = Enumerable.Range(2, count - 1).Select(part => Part(part).Position).ToArray();
            Press("remove");
            CollectionAssert.AreEqual(others, Enumerable.Range(1, Count() - 1).Select(part => Part(part).Position));
            Press("place");
            Select(1);
            yield return Within(3, () => _root.Q<Label>("tag").text.EndsWith(" \u00d72") == count > 2);
            Press("offset");
            _root.Q("space").Focus();
            Key(KeyCode.PageUp);
            for (var i = 0; i < count - 1; i++)
            {
                Assert.AreEqual(Vector3.Distance(others[0], Part(1).Position), Vector3.Distance(others[i], Part(1 + i).Position), 1e-4f, "Both, or the last one");
            }
            Press("undo");
            Press("undo");
            Assert.AreEqual(1 + count, Count(), "One step");
        }

        // One of three, with a tank on it. A new part and its copies are not placed at all.
        [UnityTest]
        public IEnumerator BackOnTheTrayGoesWhatRemoveTakes()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var design = Around(3, -1.82f);
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", design.Parts[1].Position + new Vector3(1.4f, 0, -0.33f)));
            design.Parts[^1].Join = SpaceJunkyard.World.Ships.ClayJoin.Hard;
            OpenDesign(design);
            yield return Settle();
            var before = JsonUtility.ToJson(_yard.Draft.Blueprint);
            Choose(Part(1).Position);
            Press("remove");
            Assert.AreEqual(3, Count(), "With what hangs on it");
            var removed = JsonUtility.ToJson(_yard.Draft.Blueprint);
            Press("undo");
            var card = _root.Q("tank.standard").worldBound.center;
            Drag(Spot(Part(1).Position), card);
            Assert.AreEqual(removed, JsonUtility.ToJson(_yard.Draft.Blueprint));
            Press("undo");
            Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint), "One step");
            typeof(Shipyard).GetField("_count", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, 2);
            Touch(0, card, TouchPhase.Began);
            Touch(0, At(Part(1).Position), TouchPhase.Moved);
            Assert.AreEqual(7, Count());
            Touch(0, card, TouchPhase.Moved);
            Touch(0, card, TouchPhase.Ended);
            Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint));
        }

        // Right after placing, the count is for the next part. The part on the ship has it from the first tap on it, and keeps it until
        // the second.
        [UnityTest]
        public IEnumerator TheCountIsForTheNextPartUntilOneIsTapped()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            OpenDesign(Bare());
            yield return RoomMade();
            var (chain, sign) = (_root.Q("copies-chain"), _root.Q("parts-count").Q<FilterIcon>());
            yield return Choose("copies-2");
            Press("tank.standard");
            _yard.FinishTaps();
            yield return RoomMade();
            Assert.IsTrue(_root.Q("remove").enabledSelf, "It is chosen");
            Assert.IsFalse(chain.enabledSelf, "But the count is not about it");
            var tag = _root.Q("tag").parent;
            Assert.IsFalse(tag.ClassListContains("counted"));
            Press("parts-count");
            yield return Rested();
            Tap(chain.worldBound.center);
            yield return null;
            Assert.AreEqual(LocalizerHost.Current.Get("yard.tapFirst"), Toast(), "It is chosen and has a copy");
            Press("parts-count");
            yield return Rested();
            yield return Choose("copies-1");
            Assert.AreEqual((3, "copies-1"), (Count(), sign.Sign), "It keeps its copy");
            Assert.AreNotEqual(0, Part(1).Group);

            Tap(Spot(Part(1).Position));
            Assert.AreEqual((true, true, "copies-2"), (_root.Q("remove").enabledSelf, chain.enabledSelf, sign.Sign), "The tap means it");
            Assert.IsTrue(tag.ClassListContains("counted"), "The name on the ship says so too");
            Assert.Greater(sign.style.translate.value.y.value, 0, "The number rolls up");
            yield return Rested();
            Assert.AreEqual(0, sign.style.translate.value.y.value);
            yield return Choose("copies-4");
            Assert.AreEqual((5, "copies-4"), (Count(), sign.Sign), "Changed at once");
            yield return Choose("copies-1");
            Press("parts-count");
            yield return Rested();
            Tap(chain.worldBound.center);
            yield return null;
            Assert.AreEqual((2, LocalizerHost.Current.Get("yard.noCopies")), (Count(), Toast()), "Alone it has nothing to set free");
            Press("parts-count");
            yield return Rested();
            Tap(Spot(Part(1).Position));
            Assert.AreEqual((false, "copies-1"), (_root.Q("remove").enabledSelf, sign.Sign), "The next tap lets it go");

            Press("tank.standard");
            _yard.FinishTaps();
            Assert.AreEqual((3, 0, "copies-1"), (Count(), Part(2).Group, sign.Sign), "The next part comes single");
        }

        // A finger reaches the handles from the middle of the part. Its first tap means the part all the same, unless it is right on one.
        [UnityTest]
        public IEnumerator AFingerBetweenTheHandlesMeansThePartJustPlaced([Values("offset", "turn")] string tool)
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            OpenDesign(Bare());
            Press(tool);
            yield return RoomMade();
            yield return Choose("copies-2");
            Press("tank.standard");
            _yard.FinishTaps();
            yield return RoomMade();
            yield return Choose("copies-1");
            var (tag, sign, gizmo) = (_root.Q("tag").parent, _root.Q("parts-count").Q<FilterIcon>(), Hidden<YardGizmo>("_gizmo"));
            var spots = Enumerable.Range(0, 61 * 61).Select(i => At(Part(1).Position) + new Vector2(i % 61 - 30, i / 61 - 30) * 3).ToArray();
            Tap(spots.First(spot => gizmo.Find(spot, 3) >= 0));
            Assert.AreEqual((false, "copies-1"), (tag.ClassListContains("counted"), sign.Sign), "Right on a handle");
            Tap(spots.First(spot => gizmo.Find(spot, 35) >= 0 && gizmo.Find(spot, 10) < 0 && Hit(spot) == 1));
            Assert.AreEqual((true, "copies-2"), (tag.ClassListContains("counted"), sign.Sign), "Beside them");
            Assert.IsTrue(_root.Q("copies-chain").enabledSelf);
            yield return Choose("copies-4");
            Assert.AreEqual(5, Count());
        }

        // A tank with room for a mirror image, on a ship with one place left or none.
        [UnityTest]
        public IEnumerator ACopyNeedsAPlaceInTheList([Values(ShipBlueprint.MaxParts - 1, ShipBlueprint.MaxParts)] int parts)
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var design = Bare();
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.14f, 1.62f)));
            OpenDesign(BigShipTests.Brimful(design, parts));
            Hold(1);
            var before = (JsonUtility.ToJson(_yard.Draft.Blueprint), _yard.Draft.Revision, _yard.Draft.CanUndo);
            Hands("Count", 2);
            Assert.AreEqual(ShipBlueprint.MaxParts, Count());
            if (parts == ShipBlueprint.MaxParts)
            {
                Assert.AreEqual(LocalizerHost.Current.Get("yard.full"), Toast());
                Assert.AreEqual(before, (JsonUtility.ToJson(_yard.Draft.Blueprint), _yard.Draft.Revision, _yard.Draft.CanUndo), "Nothing happens");
            }
            else
            {
                Assert.AreEqual(2, _yard.Draft.Blueprint.Copies(Hidden<int>("_selected")).Count);
            }
        }

        // Without a part the count is for those still to come, and with one it changes that at once. The chain only sets copies free.
        [UnityTest]
        public IEnumerator TheCountChangesTheChosenPart()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            OpenDesign(Bare());
            yield return RoomMade();
            var (chain, count, price) = (_root.Q<Button>("copies-chain"), _root.Q("parts-count"), _root.Q("tank.standard").Q<Label>("price"));
            yield return Choose("copies-2");
            Assert.IsFalse(chain.enabledSelf, "Nothing is chosen");
            Assert.IsTrue(count.ClassListContains("active"));
            Assert.AreEqual("\u00d72 $300", price.text);
            Press("tank.standard");
            _yard.FinishTaps();
            Assert.AreEqual(3, Count());
            Assert.AreNotEqual(0, Part(1).Group);
            yield return RoomMade();
            Tap(Spot(Part(1).Position));
            var places = new[] { Part(1).Position, Part(2).Position };
            yield return Choose("copies-chain");
            CollectionAssert.AreEqual(new[] { 0, 0 }, new[] { Part(1).Group, Part(2).Group });
            CollectionAssert.AreEqual(places, new[] { Part(1).Position, Part(2).Position });
            Assert.AreEqual((false, "copies-1"), (chain.enabledSelf, count.Q<FilterIcon>().Sign), "It stands alone");
            Press("undo");
            Assert.AreEqual(Part(1).Group, Part(2).Group);
            Assert.AreNotEqual(0, Part(1).Group);
            Assert.IsTrue(count.ClassListContains("active"), "Still two for those to come");
            yield return Choose("copies-2");
            Assert.AreEqual("$150", price.text, "Chosen again, two goes back to one");

            // One stands where the mirror image of the other would go.
            var apart = Around(2, 1.62f);
            apart.Parts.ForEach(part => part.Group = 0);
            OpenDesign(apart);
            yield return RoomMade();
            var place = Part(1).Position;
            Choose(place);
            var (edit, undo) = (_yard.Draft.Revision, _yard.Draft.CanUndo);
            yield return Choose("copies-2");
            Assert.AreEqual((3, edit, undo), (Count(), _yard.Draft.Revision, _yard.Draft.CanUndo), "Nothing happens");
            Assert.AreEqual(LocalizerHost.Current.Get("yard.full"), Toast());
            Assert.AreEqual("copies-1", count.Q<FilterIcon>().Sign);
            yield return Choose("copies-3");
            Assert.AreEqual(5, Count());
            Assert.AreEqual(3, _yard.Draft.Blueprint.Parts.Count(part => part.Group != 0));
            Assert.AreEqual(place, Part(1).Position, "The chosen one stays");
            Assert.IsTrue(count.ClassListContains("active") && chain.enabledSelf);
            Assert.AreEqual("$150", price.text, "Those to come have a count of their own");
            Press("undo");
            Assert.AreEqual(3, Count());
        }

        // One choice takes the place of the other, and the cards stay where they are meanwhile.
        [UnityTest]
        public IEnumerator TheCountTakesThePlaceOfTheFilter()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var shelf = _root.Q("shelf");
            Press("parts-filter");
            yield return Rested();
            var place = shelf.worldBound;
            Touch(0, _root.Q("parts-count").worldBound.center, TouchPhase.Began);
            Touch(0, _root.Q("parts-count").worldBound.center, TouchPhase.Ended);
            yield return null;
            Assert.AreEqual(place.yMin, shelf.worldBound.yMin, 0.5f, "On the way");
            yield return Rested();
            Assert.IsFalse(Shown(_root.Q("filter-options")));
            Assert.IsTrue(Shown(_root.Q("count-options")));
            Assert.AreEqual(place, shelf.worldBound);
            CheckFit(_root.Q("count-options"), "Count");
        }

        // Tanks around the hull as copies of each other, so far from its middle.
        private static ShipBlueprint Around(int count, float far)
        {
            var design = Bare();
            for (var i = 0; i < count; i++)
            {
                var turn = Quaternion.AngleAxis(i * 360f / count, Vector3.right);
                design.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.14f, 0) + turn * new Vector3(0, 0, far), turn));
                design.Parts[^1].Group = 1;
            }
            return design;
        }

        private IEnumerator Choose(string count)
        {
            Press("parts-count");
            yield return Rested();
            Press(count);
            yield return Rested();
        }

        // The same parts in another order need no new clay, but the clay that is there belongs to another place in the list.
        [UnityTest]
        public IEnumerator InADesignOfAnotherOrderTheSamePartStrays()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var on = ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.14f, -1.62f));
            var off = ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.14f, 4));
            foreach (var (parts, stray) in new[] { (new[] { on, off }, 2), (new[] { off, on }, 1), (new[] { on, off }, 2) })
            {
                var design = Bare();
                design.Parts.AddRange(parts);
                OpenDesign(design);
                yield return Settle();
                AssertStray(stray);
                Assert.AreEqual((float3)on.Position, Hidden<ClayField>("_drawn").Pieces[0].Center);
            }
        }

        private static int Thuds(ClayTouchTests.Motor motor)
        {
            return motor.Pulses.Count(pulse => pulse.Item1 == HapticPrimitive.Thud);
        }

        // These show apart from the ship, see-through, and no other does.
        private void AssertStray(params int[] parts)
        {
            var shown = Hidden<StrayClay>("_strays").Shown(_yard.Draft.Blueprint);
            CollectionAssert.AreEqual(parts, Enumerable.Range(0, Count()).Where(shown.Contains));
            Assert.AreEqual(Count() - 1 - parts.Length, Hidden<ClayField>("_drawn").Pieces.Length, "The clay of the ship");
        }

        // Carries the part in hand about the bench, from the middle outwards, until it may stay and this holds, and says where
        // the finger is then.
        private Vector2 CarryUntil(Func<bool> done)
        {
            return Carry(1, () => FirstHand.Held.Fits && done());
        }

        // From the edges inwards, until it is in the air and nothing holds it.
        private Vector2 CarryOff()
        {
            return Carry(-1, () => !FirstHand.Held.OnClay && !FirstHand.Held.Check.Apart.IsEmpty);
        }

        private Vector2 Carry(int outwards, Func<bool> done)
        {
            var bench = Bench();
            var spots = Enumerable.Range(0, 31 * 21)
                .Select(i => bench.center + new Vector2(i % 31 - 15, i / 31 - 10) * new Vector2(bench.width / 34, bench.height / 24));
            foreach (var spot in spots.OrderBy(spot => outwards * Vector2.Distance(spot, bench.center)))
            {
                Touch(0, spot, TouchPhase.Moved);
                if (done())
                {
                    return spot;
                }
            }
            Assert.Fail("There is no such place on the bench");
            return default;
        }

        // The finger is on the part, or as near as clay takes hold of it.
        private void AssertUnder(Vector2 finger, int part, string where)
        {
            var outline = Outline(Part(part));
            Assert.IsTrue(Grown(outline, 33).Contains(finger), $"{where}: the finger at {finger} left {Part(part).Id} at {outline}");
        }

        // By this much and back again, or as far as it fits. No other part moves. Whether it went along to the end.
        private bool CarryAndPutBack(int index, Vector3 by)
        {
            var before = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var ship = JsonUtility.FromJson<World.Ships.ShipBlueprint>(before);
            var place = Part(index).Position;
            var to = At(place + by);
            // The last one may still be chosen, and would go the way of the finger instead.
            Hold(-1);
            HoldAndMove(place, place + by);
            var stay = Hidden<HandStay>("_stay");
            if (!stay.Waits)
            {
                Assert.Greater(Vector3.Distance(place, Part(index).Position), 0.05f, $"{Part(index).Id} at {place} did not follow");
                AssertUnder(to, index, $"From {place}");
            }
            Assert.IsFalse(stay.Shown.Blocked, $"{Part(index).Id} at {place} shows too deep");
            for (var i = 1; i < Count(); i++)
            {
                Assert.IsTrue(i == index || math.all((float3)ship.Parts[i].Position == (float3)Part(i).Position), $"{i} moved too");
            }
            Touch(0, to, TouchPhase.Ended);
            if (before != JsonUtility.ToJson(_yard.Draft.Blueprint))
            {
                Press("undo");
            }
            Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint));
            return !stay.Waits;
        }
    }
}
