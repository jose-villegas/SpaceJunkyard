using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The chosen part moves with a finger anywhere on the bench, so that no finger has to cover it.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator AStrokeAnywhereMovesTheChosenPartTheSameWay()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            yield return OpenTwo();
            // Put there by numbers, it settles onto the clay with the first move.
            Drag(At(Part(1).Position), At(Part(1).Position) + new Vector2(0, 10));
            Hold(-1);
            var (home, other) = (Part(1).Position, Part(2).Position);
            var before = Design();
            var way = new Vector2(-40, 0);
            Drag(At(home), At(home) + way);
            var goal = Part(1).Position;
            Assert.Greater(Vector3.Distance(home, goal), 0.2f);
            Press("undo");

            var slop = way.normalized * ViewHands.TapSlop;
            foreach (var from in new[] { Empty(), At(other) })
            {
                Hold(1);
                Touch(0, from, TouchPhase.Began);
                Touch(0, from + slop * 0.75f, TouchPhase.Moved);
                Assert.AreEqual(home, Part(1).Position, "It may still be a tap");
                Touch(0, from + slop * 1.25f, TouchPhase.Moved);
                Assert.Less(Vector2.Distance(At(home), At(Part(1).Position)), 3, "No jump");
                Touch(0, from + slop + way, TouchPhase.Moved);
                Touch(0, from + slop + way, TouchPhase.Ended);
                Assert.Less(Vector3.Distance(goal, Part(1).Position), 0.03f, $"From {from} as if dragged itself");
                Assert.AreEqual(other, Part(2).Position);
                Assert.AreEqual(1, Hidden<int>("_selected"));
                // Lifted and put down again, it goes on. Each stroke is one step.
                var once = Design();
                Drag(from, from + way / 2);
                Assert.AreNotEqual(once, Design());
                Press("undo");
                Assert.AreEqual(once, Design());
                Press("undo");
                Assert.AreEqual(before, Design());
            }

            // The list takes nothing that a finger only moves from afar.
            Hold(1);
            Drag(Empty(), _root.Q("tank.standard").worldBound.center);
            Assert.AreEqual(3, Count());
        }

        [UnityTest]
        public IEnumerator ATapAnywhereGivesTheFingerBackToTheView()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            yield return OpenTwo();
            var (before, revision) = (Design(), _yard.Draft.Revision);
            Hold(1);
            Tap(At(Part(2).Position));
            Assert.AreEqual(2, Hidden<int>("_selected"), "A tap chooses another part");
            foreach (var spot in new[] { At(Part(2).Position), At(ShipSolid.Hull.Piece.Center), Empty() })
            {
                Hold(2);
                Tap(spot);
                Assert.AreEqual(-1, Hidden<int>("_selected"), $"Let go at {spot}");
                var turn = Eye.rotation;
                Drag(Empty(), Empty() + Vector2.right * 60);
                Assert.Greater(Quaternion.Angle(turn, Eye.rotation), 5);
                Look(DockAngle());
                yield return RoomMade();
            }
            Assert.AreEqual(before, Design());
            Assert.AreEqual(revision, _yard.Draft.Revision, "Nothing to undo");
        }

        // The first one has moved a little when the second lands, as on a real screen.
        [UnityTest]
        public IEnumerator TwoFingersLeaveTheChosenPartAlone()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            yield return OpenTwo();
            Hold(1);
            var before = Design();
            var (turn, look) = (Eye.rotation, Hidden<Vector3>("_pivot"));
            var (one, other) = (Bench().center + Vector2.left * 60, Bench().center + Vector2.right * 60);
            Touch(0, one, TouchPhase.Began);
            Touch(0, one + Vector2.right * 12, TouchPhase.Moved);
            Touch(1, other + Vector2.right * 12, TouchPhase.Began);
            for (var gone = 20; gone <= 80; gone += 10)
            {
                Touch(0, one + Vector2.right * gone, TouchPhase.Moved);
                Touch(1, other + Vector2.right * gone, TouchPhase.Moved);
                yield return null;
            }
            Touch(0, one + Vector2.right * 80, TouchPhase.Ended);
            Touch(1, other + Vector2.right * 80, TouchPhase.Ended);
            yield return null;
            Assert.AreEqual(before, Design());
            Assert.AreEqual(1, Hidden<int>("_selected"));
            Assert.Less(Quaternion.Angle(turn, Eye.rotation), 0.1f);
            Assert.AreNotEqual(look, Hidden<Vector3>("_pivot"), "They move the view");
        }

        // One that was long and came back near its start, and a short one that took its time.
        [UnityTest]
        public IEnumerator AStrokeIsKeptWhenASecondFingerLandsLate([Values] bool far)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            yield return OpenTwo();
            Hold(1);
            var before = Design();
            var from = Empty();
            Touch(0, from, TouchPhase.Began);
            Touch(0, from + Vector2.left * (far ? 40 : 10), TouchPhase.Moved);
            Touch(0, from + Vector2.left * 20, TouchPhase.Moved);
            yield return Wait(far ? 0 : 0.4f);
            var there = Design();
            Assert.AreNotEqual(before, there);
            Touch(1, from + Vector2.right * 60, TouchPhase.Began);
            Assert.AreEqual(there, Design());
            Touch(0, from + Vector2.left * 20, TouchPhase.Ended);
            Touch(1, from + Vector2.right * 60, TouchPhase.Ended);
            Press("undo");
            Assert.AreEqual(before, Design(), "One step");
        }

        [UnityTest]
        public IEnumerator ATapThatRollsOntoTheListThrowsNothingAway()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            var screen = new RenderTexture(1600, 900, 24);
            try
            {
                yield return UsePhone(screen);
                OpenDesign(ShipBlueprintTests.Mochi());
                yield return RoomMade();
                var part = _yard.Draft.Blueprint.Parts.FindIndex(each => each.Id == "collector.scoop");
                var from = At(Part(part).Position);
                var edge = from;
                while (!Hidden<ShipyardHud>("_hud").OverTray(edge))
                {
                    Assert.Greater(edge.x, 0, "No list there");
                    edge.x -= 0.5f;
                }
                MouseDrag(1, from, edge);
                AssertClose(edge, At(Part(part).Position), "Across the edge");
                Hold(part);
                var before = Design();
                Touch(0, edge + Vector2.right * 2, TouchPhase.Began);
                Assert.IsTrue(Hidden<bool>("_holding") && !Hidden<bool>("_afar"), "On the part itself");
                Touch(0, edge + Vector2.left, TouchPhase.Moved);
                Touch(0, edge + Vector2.left, TouchPhase.Ended);
                for (var i = 0; i < 3; i++)
                {
                    yield return null;
                }
                Assert.AreEqual(before, Design());
                Assert.AreEqual(-1, Hidden<int>("_selected"), "It was a tap");
            }
            finally
            {
                PutPhoneAway(screen);
            }
        }

        private static Vector2 DockAngle()
        {
            return new Vector2(YardDock.Pitch, YardDock.Yaw);
        }

        private string Design()
        {
            return JsonUtility.ToJson(_yard.Draft.Blueprint);
        }

        private IEnumerator OpenTwo()
        {
            var design = Bare();
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(0.55f, -0.13f, -1.84f)));
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(-1.2f, -0.3f, -1.4f)));
            OpenDesign(design);
            yield return Settle();
            yield return RoomMade();
        }
    }
}
