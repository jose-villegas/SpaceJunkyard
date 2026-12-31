using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // By finger, arrow, ring and key: what hangs on a part goes along.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator WhatHangsOnAPartGoesAlong()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            var (inner, outer) = (new Vector3(0, -0.14f, -1.62f), new Vector3(1.4f, -0.14f, -1.95f));
            OpenDesign(Hanging(inner, outer));
            yield return Settle();
            var before = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var by = new Vector3(-0.5f, 0, -0.3f);
            Drag(At(inner), At(inner + by));
            AssertUnder(At(inner + by), 1, "With what hangs on it");
            // Less than the finger, as it stands on the step next to that.
            Assert.Greater(Vector3.Distance(inner, Part(1).Position), 0.2f);
            AssertRigid(outer - inner);
            Press("undo");
            Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint), "One step for both");

            // The outer one carries nothing.
            Drag(At(outer), At(new Vector3(-1.2f, -0.3f, -1.1f)));
            Assert.AreEqual(inner, Part(1).Position);
            Assert.AreNotEqual(outer, Part(2).Position);
            Press("undo");

            foreach (var mode in new[] { "offset", "turn" })
            {
                Choose(inner);
                Press(mode);
                yield return null;
                yield return null;
                _root.Q("space").Focus();
                Key(KeyCode.PageUp);
                AssertMoved(mode + " by key", inner, outer);
                Press("undo");
                Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint), mode);
                Choose(inner);
                yield return null;
                yield return null;
                if (mode == "offset")
                {
                    Drag(Arrow(1), Arrow(1) + Vector2.down * 40);
                }
                else
                {
                    yield return DragRing(1, 20, 60);
                }
                AssertMoved(mode + " by finger", inner, outer);
                Press("undo");
                Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint), mode);
            }

            // Back on the tray the other one goes along.
            Press("place");
            var card = _root.Q("drive.booster").worldBound.center;
            Drag(At(inner), card);
            Assert.AreEqual(1, _yard.Draft.Blueprint.Parts.Count);
            Press("undo");
            Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint), "One step for both");

            // A new part that comes by a loose one does not take it along.
            OpenDesign(Hanging(outer));
            yield return Settle();
            var free = new Vector3(-1.2f, -0.3f, -1.1f);
            Touch(0, card, TouchPhase.Began);
            foreach (var spot in new[] { At(inner), At(inner + by), At(free) })
            {
                Touch(0, spot, TouchPhase.Moved);
            }
            Touch(0, At(free), TouchPhase.Ended);
            Assert.AreEqual(3, _yard.Draft.Blueprint.Parts.Count);
            Assert.AreEqual(outer, Part(1).Position);
        }

        private static ShipBlueprint Hanging(params Vector3[] places)
        {
            var design = ShipBlueprintTests.Mochi();
            design.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            foreach (var place in places)
            {
                var tank = ShipLaunchTests.Part("tank.standard", place);
                tank.Join = ClayJoin.Hard;
                design.Parts.Add(tank);
            }
            return design;
        }

        private void AssertMoved(string how, Vector3 inner, Vector3 outer)
        {
            Assert.IsTrue(Part(1).Position != inner || Quaternion.Angle(Part(1).Rotation, Quaternion.identity) > 1, $"{how}: nothing moved");
            Assert.IsTrue(Part(2).Position != outer, $"{how}: the outer one stayed");
            AssertRigid(outer - inner);
        }

        // The outer part is still where the inner one had it, as seen from there.
        private void AssertRigid(Vector3 arm)
        {
            AssertNear(Part(1).Position + Part(1).Rotation * arm, Part(2).Position);
            Assert.Less(Quaternion.Angle(Part(1).Rotation, Part(2).Rotation), 0.1f);
        }
    }
}
