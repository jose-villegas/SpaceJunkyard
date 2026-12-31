using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // What the handles must never do: act without a part, count a pose that stayed the same, take the wrong ring,
    // or lose a wheel step.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator KeysAfterTheSelectionEndsChangeNothing()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            foreach (var (mode, how) in new[] { ("offset", "delete"), ("turn", "undo"), ("offset", "tap"), ("turn", "place") })
            {
                yield return StartOver();
                Tap("drive.booster");
                Tap("drive.booster");
                Press(mode);
                yield return null;
                yield return null;
                Assert.IsNotNull(Handle(0), how);
                _root.Q("space").Focus();
                // Within the same frame, before the handles had a chance to go away.
                switch (how)
                {
                    case "delete":
                        Key(KeyCode.Delete);
                        break;
                    case "undo":
                        Key(KeyCode.Z, EventModifiers.Control);
                        break;
                    case "tap":
                        Tap(FreePlace());
                        Assert.IsFalse(_root.Q("remove").enabledSelf, "Nothing is selected");
                        break;
                    default:
                        Press("place");
                        break;
                }
                var draft = JsonUtility.ToJson(_yard.Draft.Blueprint);
                var revision = _yard.Draft.Revision;
                foreach (var key in new[] { KeyCode.RightArrow, KeyCode.UpArrow, KeyCode.PageUp, KeyCode.PageDown })
                {
                    Key(key);
                }
                Assert.AreEqual(draft, JsonUtility.ToJson(_yard.Draft.Blueprint), how);
                Assert.AreEqual(revision, _yard.Draft.Revision, how);
            }
        }

        // On the bench, away from every button, part and handle. Join and Remove count at their full size while they still grow.
        private Vector2 FreePlace()
        {
            const float finger = 48;
            var bench = Bench();
            var actions = Grown(Hidden<ShipyardHud>("_hud").Actions, 6);
            var gizmo = Hidden<YardGizmo>("_gizmo");
            var yard = typeof(Presentation.Yard.Shipyard);
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            for (var y = bench.yMin + 12; y < bench.yMax - 12; y += 12)
            {
                for (var x = bench.xMin + 12; x < bench.xMax - 12; x += 12)
                {
                    var place = new Vector2(x, y);
                    var ray = yard.GetMethod("RayAt", hidden).Invoke(_yard, new object[] { place });
                    if (!actions.Contains(place) && _root.panel.Pick(place) == _root.Q("space") && gizmo.Find(place, finger) < 0 &&
                        (int)yard.GetMethod("Pick", hidden).Invoke(_yard, new[] { ray }) < 0)
                    {
                        return place;
                    }
                }
            }
            Assert.Fail("The bench has no free place");
            return default;
        }

        [UnityTest]
        public IEnumerator ModeButtonsHandTheKeysBackToTheBench()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Tap("drive.booster");
            var home = Part(1).Position;
            foreach (var mode in new[] { "offset", "turn" })
            {
                // The way a keyboard gets there: focus the button, then submit it where the focus is.
                var button = _root.Q(mode);
                button.Focus();
                Assert.AreSame(button, _root.panel.focusController.focusedElement);
                using (var submit = NavigationSubmitEvent.GetPooled())
                {
                    submit.target = button;
                    button.SendEvent(submit);
                }
                yield return null;
                yield return null;
                Assert.AreSame(_root.Q("space"), _root.panel.focusController.focusedElement, mode);
                Key(KeyCode.PageUp);
                Assert.IsTrue(Part(1).Position != home || Part(1).Rotation != Quaternion.identity, $"{mode}: the key did nothing");
                Press("undo");
                Choose(home);
            }
        }

        [UnityTest]
        public IEnumerator HandlesThatChangeNothingAreNoEdit()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            // A full history, made by the keys, that ends at the top of the workspace.
            var design = ShipBlueprintTests.Mochi();
            design.Parts.RemoveRange(1, design.Parts.Count - 1);
            var low = new Vector3(0.4f, ShipBlueprint.Reach.y - ShipDraft.MaxSteps * 0.05f, 1.5f);
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", low));
            OpenDesign(design);
            Choose(low);
            Press("offset");
            _root.Q("space").Focus();
            for (var i = 0; i < ShipDraft.MaxSteps; i++)
            {
                yield return null;
                Key(KeyCode.PageUp);
            }
            Assert.AreEqual(ShipBlueprint.Reach.y, Part(1).Position.y, 1e-4f);
            yield return Settle();
            var revision = _yard.Draft.Revision;
            var top = Part(1).Position;

            void Unchanged(string what)
            {
                Assert.AreEqual(revision, _yard.Draft.Revision, what);
                Assert.IsFalse(_yard.Checking, $"{what}: a new check");
                Assert.AreEqual(top, Part(1).Position, what);
            }

            for (var i = 0; i < 3; i++)
            {
                yield return null;
                Key(KeyCode.PageUp);
                Unchanged("Page Up at the limit");
            }
            yield return null;
            yield return null;
            var from = Arrow(1);
            Drag(from, from + At(top + Vector3.up) - At(top));
            Unchanged("A pull against the limit");
            yield return null;
            yield return null;
            from = Arrow(0);
            var along = At(top + Vector3.right) - At(top);
            Drag(from, from + new Vector2(-along.y, along.x).normalized * 60);
            Unchanged("A pull across the arrow");
            Point(EventType.MouseDown, Arrow(1));
            Scroll(Arrow(1), -1);
            Point(EventType.MouseUp, Arrow(1));
            Unchanged("The wheel at the limit");
            Press("turn");
            yield return DragRing(1, 20, 2);
            Unchanged("A turn that rests where it started");
            Assert.AreEqual(Quaternion.identity, Part(1).Rotation);

            // Not one step was lost.
            for (var i = 0; i < ShipDraft.MaxSteps; i++)
            {
                Assert.IsTrue(_yard.Draft.CanUndo, $"Step {i}");
                Press("undo");
            }
            Assert.IsFalse(_yard.Draft.CanUndo);
            AssertNear(low, Part(1).Position);

            // A launch that waits for its check still goes.
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            try
            {
                SelectPart("drive.booster");
                Press("offset");
                Press("blend");
                Press("blend");
                HoldCheck(true);
                Press("launch");
                Assert.IsTrue(_yard.Checking);
                revision = _yard.Draft.Revision;
                yield return null;
                yield return null;
                top = Part(1).Position;
                from = Arrow(0);
                along = At(top + Vector3.right) - At(top);
                Drag(from, from + new Vector2(-along.y, along.x).normalized * 60);
                Press("turn");
                yield return DragRing(1, 20, 2);
                Assert.AreEqual(revision, _yard.Draft.Revision);
                Gate.Set();
                yield return Settle();
                yield return null;
                Assert.AreEqual(1, Launches(), "The waiting launch was called off");
            }
            finally
            {
                Gate.Set();
            }
        }

        [UnityTest]
        public IEnumerator EachRingIsTakenWhereItIsDrawn()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Tap("tank.standard");
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(Presentation.Yard.Shipyard);
            type.GetField("_pitch", hidden).SetValue(_yard, 20f);
            type.GetField("_yaw", hidden).SetValue(_yard, 0f);
            Press("turn");
            yield return null;
            yield return null;
            var gizmo = Hidden<YardGizmo>("_gizmo");
            var rings = Enumerable.Range(0, 3).Select(axis => Enumerable.Range(0, 720).Select(i => Ring(axis, i / 2f)).ToArray()).ToArray();
            // Only the half of a ring towards the viewer can be taken, up to its very ends, where two rings meet here.
            var near = Enumerable.Range(0, 3).Select(axis => Enumerable.Range(0, 720).Select(i =>
                Vector3.Dot(Handle(axis).TransformPoint(Quaternion.AngleAxis(i / 2f, Vector3.up) * Vector3.right * 92) -
                    Handle(axis).position, _camera.transform.forward) < 1e-4f).ToArray()).ToArray();

            float Nearest(int axis, Vector2 point)
            {
                return rings[axis].Min(each => Vector2.Distance(each, point));
            }

            float NearestTaken(int axis, Vector2 point)
            {
                return rings[axis].Where((_, i) => near[axis][i]).Min(each => Vector2.Distance(each, point));
            }

            var checks = 0;
            var far = 0;
            for (var axis = 0; axis < 3; axis++)
            {
                var others = Enumerable.Range(0, 3).Where(other => other != axis).ToArray();
                for (var i = 0; i < 720; i += 2)
                {
                    var point = rings[axis][i];
                    if (!near[axis][i])
                    {
                        if (Enumerable.Range(0, 3).Min(other => NearestTaken(other, point)) > 14 + 5)
                        {
                            Assert.AreEqual(-1, gizmo.Find(point, 14), $"Ring {axis} at {i / 2f} degrees is on the far side");
                            far++;
                        }
                        continue;
                    }
                    // Even where rings cross, the one under the pointer wins.
                    if (others.Min(other => NearestTaken(other, point)) > 2)
                    {
                        Assert.AreEqual(axis, gizmo.Find(point, 14), $"Ring {axis} at {i / 2f} degrees");
                        checks++;
                    }
                    // Just within reach and just out of it, outwards where nothing else is near.
                    var center = Drawn(Handle(axis).position);
                    var normal = (point - center).normalized;
                    foreach (var reach in new[] { 14f, 35f })
                    {
                        var inside = point + normal * (reach - 0.6f);
                        var outside = point + normal * (reach + 0.6f);
                        if (i % 10 != 0 || others.Min(other => Mathf.Min(NearestTaken(other, inside), NearestTaken(other, outside))) < reach + 5 ||
                            Nearest(axis, outside) < reach + 0.4f)
                        {
                            continue;
                        }
                        Assert.AreEqual(axis, gizmo.Find(inside, reach), $"Ring {axis} at {i / 2f} degrees, {reach - 0.6f} points away");
                        Assert.AreEqual(-1, gizmo.Find(outside, reach), $"Ring {axis} at {i / 2f} degrees, {reach + 0.6f} points away");
                        checks++;
                    }
                }
            }
            Assert.Greater(checks, 250);
            Assert.Greater(far, 50);
        }

        [UnityTest]
        public IEnumerator TheWheelAddsToAnArrowInHandAtBothLimits()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            // Beside the hull, where nothing stops it on its way up and down.
            OpenUnturned("tank.standard", new Vector3(0, -0.14f, -2.6f));
            yield return RoomMade();
            Press("offset");
            var home = Part(1).Position;
            foreach (var end in new[] { 1, -1 })
            {
                yield return null;
                yield return null;
                var grip = Arrow(1);
                var past = grip + (At(home + Vector3.up) - At(home)) * (end * 6);
                Point(EventType.MouseDown, grip);
                Point(EventType.MouseDrag, past);
                Assert.AreEqual(end * ShipBlueprint.Reach.y, Part(1).Position.y, 1e-4f);
                // Back from the limit by one notch, and it stays there when the mouse moves on.
                Scroll(past, end);
                var back = end * (ShipBlueprint.Reach.y - 0.1f);
                Assert.AreEqual(back, Part(1).Position.y, 1e-4f, $"end {end}");
                Point(EventType.MouseDrag, past + Vector2.right * 40);
                Assert.AreEqual(back, Part(1).Position.y, 1e-3f, $"end {end}: the notch was lost");
                Point(EventType.MouseDrag, past + Vector2.right * 40 - (At(home + Vector3.up) - At(home)) * (end * 0.5f));
                Assert.AreEqual(back - end * 0.5f, Part(1).Position.y, 0.09f, $"end {end}: the arrow goes on from there");
                Point(EventType.MouseUp, past);
                Press("undo");
                AssertNear(home, Part(1).Position);
                Choose(home);
            }
        }
    }
}
