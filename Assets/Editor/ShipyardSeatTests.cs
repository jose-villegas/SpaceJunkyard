using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace SpaceJunkyard.Tests
{
    // Parts stand on the clay under the finger. Where they may not stay, the yard says why and takes them back.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator WhereAPartMayNotStayASignSaysWhy()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return OpenYard();
            OpenDesign(Bare());
            yield return RoomMade();
            _heard.Clear();
            var sign = _root.Q<PlaceSign>("place-sign");
            Assert.IsFalse(Displayed(sign));
            var bench = Bench();
            Touch(0, _root.Q("tank.standard").worldBound.center, TouchPhase.Began);
            var empty = CarryOff();
            yield return Within(2, () => Hidden<HandClay>("_handClay").Shown);
            yield return Wait(0.3f);
            Assert.AreEqual(PlaceFault.Apart, sign.Fault);
            Assert.AreEqual(1, sign.resolvedStyle.opacity, 0.01f);
            var plate = sign.Q(className: "place-plate").worldBound;
            Assert.AreEqual(SignSpot.Size, plate.width, 0.5f, "As the sheet has it");
            Assert.IsTrue(bench.Contains(plate.min) && bench.Contains(plate.max), $"{plate} in {bench}");
            Assert.IsFalse(plate.Overlaps(Outline(Part(1))), "Beside the part");
            Assert.IsNotNull(sign.Q(className: "place-icon").resolvedStyle.backgroundImage.texture);
            Assert.AreEqual(0, Hidden<ClayField>("_drawn").Pieces.Length, "It is no clay of the ship");
            var line = (Func<PlaceSign, Rect>)typeof(Shipyard).GetMethod("Outline", BindingFlags.Instance | BindingFlags.NonPublic)!
                .CreateDelegate(typeof(Func<PlaceSign, Rect>), _yard);
            line(sign);
            Assert.That(() => { line(sign); }, Is.Not.AllocatingGCMemory(), "The line around it, every frame");

            var on = CarryUntil(() => true);
            yield return Wait(0.4f);
            Assert.IsFalse(Displayed(sign));
            Assert.IsFalse(Hidden<HandClay>("_handClay").Shown);
            Assert.AreEqual(1, Hidden<ClayField>("_drawn").Pieces.Length, "It is clay of the ship again");
            AssertUnder(on, 1, "On the ship");

            Touch(0, empty, TouchPhase.Moved);
            yield return Wait(0.3f);
            Touch(0, empty, TouchPhase.Ended);
            Assert.AreEqual(1, Count(), "Back on the list at once");
            Assert.IsTrue(Hidden<HandClay>("_handClay").Shown, "One sees it go there");
            yield return Within(2, () => !Hidden<HandClay>("_handClay").Shown);
            Assert.IsFalse(Displayed(sign));
            yield return Hear("a part let go in empty space", "Pick", "Refuse");
            Press("undo");
            Assert.IsFalse(_root.Q("undo").enabledSelf, "Nothing has happened since the ship was opened");
        }

        [UnityTest]
        public IEnumerator LetGoInEmptySpaceAPartGoesBackWhereItWas()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            yield return RoomMade();
            var before = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var tank = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == "hold.standard");
            var from = At(Part(tank).Position);
            Touch(0, from, TouchPhase.Began);
            var empty = CarryOff();
            yield return Wait(0.3f);
            Assert.AreEqual(PlaceFault.Apart, _root.Q<PlaceSign>("place-sign").Fault);
            Touch(0, empty, TouchPhase.Ended);
            Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint));
            Assert.IsFalse(_yard.Settled, "It is still seen on its way");
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            Assert.IsTrue(Hidden<ClayField>("_drawn").Same(Hidden<ClayField>("_field")));
            Press("launch");
            yield return Within(10, () => Launches() == 1);
            yield return EnterOrbit();
        }

        [UnityTest]
        public IEnumerator PastTheBuildAreaItsNearestSideShows()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            OpenDesign(Bare());
            var middle = _root.panel.visualTree.layout.size / 2;
            for (var i = 0; i < 40; i++)
            {
                Wheel(middle, 1);
            }
            yield return RoomMade();
            var bench = Bench();
            Touch(0, _root.Q("tank.standard").worldBound.center, TouchPhase.Began);
            Touch(0, new Vector2(bench.center.x, bench.yMin + 6), TouchPhase.Moved);
            yield return Wait(0.3f);
            var sign = _root.Q<PlaceSign>("place-sign");
            Assert.AreEqual(PlaceFault.Outside, sign.Fault);
            Assert.AreEqual(4, sign.Side.Count);
            Touch(0, bench.center, TouchPhase.Canceled);
            yield return Within(2, () => !Displayed(sign));
        }

        // Carries the part in hand about the bench, from the middle outwards, until it may stay and this holds, and says where
        // the finger is then.
        private Vector2 CarryUntil(Func<bool> done)
        {
            return Carry(1, () => Hidden<Held>("_held").Fits && done());
        }

        // From the edges inwards, until nothing is near that it could hold on to.
        private Vector2 CarryOff()
        {
            return Carry(-1, () => Hidden<Held>("_held").Fault == PlaceFault.Apart);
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
