using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // Parts stand on the clay under the finger. Where they do not hold they stay too, see-through, and the ship cannot leave.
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
            yield return AssertRejected("Not attached: Fuel tank");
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
        public IEnumerator PushedTooDeepAPartKeepsTheShipHere()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            yield return RoomMade();
            var tank = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == "tank.standard");
            Select(tank);
            Press("offset");
            _root.Q("space").Focus();
            // Away from the eye is into the hull.
            var (away, closer) = YardView.IsShallow(Eye.forward) ? (KeyCode.PageUp, KeyCode.PageDown) : (KeyCode.UpArrow, KeyCode.DownArrow);
            var steps = 0;
            for (; steps < 40 && Hidden<YardPlaces>("_places").Now.TooDeep.IsEmpty; steps++)
            {
                Key(away);
            }
            yield return Settle();
            Assert.AreEqual(tank, Hidden<YardPlaces>("_places").Now.TooDeep.Next(-1));
            Assert.IsTrue(Hidden<StrayClay>("_strays").Shown(_yard.Draft.Blueprint).Contains(tank));
            yield return AssertRejected("Too deep: Fuel tank");
            for (; steps > 0; steps--)
            {
                Key(closer);
            }
            yield return Settle();
            AssertStray();
            Press("launch");
            yield return Within(10, () => Launches() == 1);
            yield return EnterOrbit();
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
            var spot = At(Part(1).Position);
            Touch(0, spot, TouchPhase.Began);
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
            var design = Bare();
            for (var i = 0; i < count; i++)
            {
                var turn = Quaternion.AngleAxis(i * 360f / count, Vector3.right);
                design.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.14f, 0) + turn * new Vector3(0, 0, 1.62f), turn));
                design.Parts[^1].Group = 1;
            }
            OpenDesign(design);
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

        // Tapped with two chosen there are two. The chain sets them free, then gives the chosen one three of its own.
        [UnityTest]
        public IEnumerator TheCountGivesCopiesAndTheChainChangesThem()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            OpenDesign(Bare());
            yield return RoomMade();
            var chain = _root.Q<Button>("copies-chain");
            var price = _root.Q("tank.standard").Q<Label>("price");
            yield return Choose("copies-2");
            Assert.IsFalse(Shown(_root.Q("count-options")), "With no part chosen there is nothing more to do here");
            Assert.IsTrue(_root.Q("parts-count").ClassListContains("active"));
            Assert.AreEqual("\u00d72 $300", price.text);
            Press("tank.standard");
            Assert.AreEqual(3, Count());
            Assert.AreNotEqual(0, Part(1).Group);
            Assert.IsFalse(chain.enabledSelf, "It has as many already");
            var places = new[] { Part(1).Position, Part(2).Position };
            // Chosen again, two goes back to one.
            yield return Choose("copies-2");
            Assert.IsTrue(Shown(_root.Q("count-options")), "The chain is next");
            Assert.AreEqual("$150", price.text);
            Press("copies-chain");
            CollectionAssert.AreEqual(new[] { 0, 0 }, new[] { Part(1).Group, Part(2).Group });
            CollectionAssert.AreEqual(places, new[] { Part(1).Position, Part(2).Position });
            yield return Rested();
            yield return Choose("copies-3");
            Press("copies-chain");
            Assert.AreEqual(5, Count());
            Assert.AreEqual(3, _yard.Draft.Blueprint.Parts.Count(part => part.Group != 0));
            Assert.AreEqual(places[0], Part(1).Position, "The chosen one stays");
            Press("undo");
            Assert.AreEqual(3, Count());
            Press("undo");
            Assert.AreEqual(Part(1).Group, Part(2).Group);
            Assert.AreNotEqual(0, Part(1).Group);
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

        private IEnumerator Choose(string count)
        {
            Press("parts-count");
            yield return Rested();
            Press(count);
            yield return Rested();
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

        // From the edges inwards, until nothing is near that it could hold on to.
        private Vector2 CarryOff()
        {
            return Carry(-1, () => !FirstHand.Held.OnClay);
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

        // By this much and back again, whether it may stay there or not. No other part moves.
        private void CarryAndPutBack(int index, Vector3 by)
        {
            var before = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var ship = JsonUtility.FromJson<World.Ships.ShipBlueprint>(before);
            var place = Part(index).Position;
            var to = At(place + by);
            // The last one may still be chosen, and would go the way of the finger instead.
            Hold(-1);
            HoldAndMove(place, place + by);
            Assert.Greater(Vector3.Distance(place, Part(index).Position), 0.05f, $"{Part(index).Id} at {place} did not follow");
            AssertUnder(to, index, $"From {place}");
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
        }
    }
}
