using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The three modes, and the handles on the selected part.
    public partial class ShipyardTests
    {
        private static readonly string[] Modes = { "place", "offset", "turn" };
        private static readonly Vector3[] ShipAxes = { Vector3.right, Vector3.up, Vector3.forward };

        [UnityTest]
        public IEnumerator ModesAreIconsWithOneActiveAndAName()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            AssertMode("place");
            var tip = _root.Q<Label>("name-tip");
            foreach (var mode in Modes)
            {
                Assert.AreEqual("", _root.Q<Button>(mode).text);
                Assert.AreEqual("tool-" + (mode == "offset" ? "move" : mode), _root.Q(mode).resolvedStyle.backgroundImage.texture.name);
                Tap(mode);
                AssertMode(mode);
                Assert.IsTrue(tip.ClassListContains("shown"), mode);
                Assert.AreEqual(_root.Q(mode).tooltip, tip.text);
                Press("place");
                Click(_root.Q(mode).worldBound.center);
                AssertMode(mode);
                Press("place");
                Press(mode);
                AssertMode(mode);
            }
            yield return Within(5, () => !tip.ClassListContains("shown"));
            // Once is enough.
            foreach (var mode in Modes)
            {
                Tap(mode);
                Assert.IsFalse(tip.ClassListContains("shown"), $"{mode} again");
            }
            // A mouse that gets there asks. Its clicks do not.
            Click(_root.Q("turn").worldBound.center);
            Assert.IsTrue(tip.ClassListContains("shown"), "The mouse is over it");
            yield return Within(5, () => !tip.ClassListContains("shown"));
            Click(_root.Q("turn").worldBound.center);
            Assert.IsFalse(tip.ClassListContains("shown"), "Clicked where the mouse already was");
            // A new part keeps the mode, also when it is carried across the bench.
            Tap("drive.booster");
            AssertMode("turn");
            var spot = new Vector3(-0.6f, -0.13f, -1.5f);
            Drag(_root.Q("tank.standard").worldBound.center, At(spot));
            AssertMode("turn");
            AssertUnder(At(spot), 2, "Carried across the bench");
        }

        // Once ever, also after the panel was shut and after another start of the game. Whoever asks still gets the name.
        [UnityTest]
        public IEnumerator ATapNamesAnIconOnlyTheFirstTime()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            foreach (var start in new[] { "the first start", "the next start" })
            {
                var tip = _root.Q<Label>("name-tip");
                // Shut, and open again.
                for (var tap = 0; tap < 2; tap++)
                {
                    Tap("tools-toggle");
                    yield return null;
                    Assert.AreEqual(start == "the first start" && tap == 0, tip.ClassListContains("shown") && tip.text == _root.Q("tools-toggle").tooltip,
                        $"{start}, tap {tap}");
                    yield return Within(5, () => !tip.ClassListContains("shown"));
                }
                yield return Rested();
                Tap("turn");
                Assert.AreEqual(start == "the first start", tip.ClassListContains("shown"), $"{start}: a tool");
                yield return Within(5, () => !tip.ClassListContains("shown"));
                _root.Q("tools-toggle").Focus();
                yield return null;
                Assert.IsFalse(tip.ClassListContains("shown"), "The focus came back");
                // A finger that rests asks.
                Touch(0, _root.Q("turn").worldBound.center, TouchPhase.Began);
                yield return Within(3, () => tip.ClassListContains("shown") && tip.text == _root.Q("turn").tooltip);
                Touch(0, _root.Q("turn").worldBound.center, TouchPhase.Ended);
                if (start == "the first start")
                {
                    yield return OpenYard();
                }
            }
        }

        [UnityTest]
        public IEnumerator EachArrowMovesThePartAlongItsAxisOnly()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            foreach (var id in new[] { "drive.booster" })
            {
                yield return StartOver();
                Tap(id);
                // A turned part still moves along the ship.
                Press("turn");
                yield return DragRing(1, 30, 50);
                Press("offset");
                foreach (var mouse in new[] { false, true })
                {
                    for (var axis = 0; axis < 3; axis++)
                    {
                        yield return null;
                        yield return null;
                        var part = _yard.Draft.Blueprint.Parts[1];
                        var start = part.Position;
                        var turn = part.Rotation;
                        // Halfway between two rests. A pull that starts off a rest may end up to one and a half rests away. Not
                        // across the ship, where the hull would stop it.
                        var goal = start;
                        goal[axis] = (Mathf.Floor((start[axis] + (start[axis] > 0 == (axis == 2) ? 0.6f : -0.6f)) * 4) + 0.5f) / 4;
                        var from = Arrow(axis);
                        Pull(from, from + At(goal) - At(start), mouse);
                        part = _yard.Draft.Blueprint.Parts[1];
                        var where = $"{id}, axis {axis}, mouse {mouse}, {start} to {part.Position}";
                        Assert.AreEqual(goal[axis], part.Position[axis], 0.06f, where);
                        for (var other = 0; other < 3; other++)
                        {
                            Assert.IsTrue(other == axis || part.Position[other] == start[other], where);
                        }
                        Assert.AreEqual(turn, part.Rotation, where);
                        Press("undo");
                        Assert.AreEqual(start, Part(1).Position, where);
                        Choose(start);
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator EachRingTurnsThePartAroundItsAxisOnly()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            foreach (var id in new[] { "tank.standard" })
            {
                OpenUnturned(id, new Vector3(1.9f, -0.1f, -1.6f));
                Press("turn");
                var start = Part(1).Position;
                yield return null;
                for (var axis = 0; axis < 3; axis++)
                {
                    foreach (var (angle, mouse) in new[] { (40, false), (-80, true), (370, false) })
                    {
                        yield return DragRing(axis, 20, angle, mouse);
                        var where = $"{id}, axis {axis}, {angle} degrees";
                        var goal = Quaternion.AngleAxis(angle, ShipAxes[axis]);
                        Assert.Less(Quaternion.Angle(goal, Part(1).Rotation), 4, where);
                        AssertNear(start, Part(1).Position);
                        Press("undo");
                        Assert.AreEqual(Quaternion.identity, Part(1).Rotation, where);
                        Choose(start);
                    }
                }
                // Close to an even step it rests there, and anything else is possible too.
                yield return DragRing(1, 20, 47);
                Assert.Less(Quaternion.Angle(Quaternion.Euler(0, 45, 0), Part(1).Rotation), 0.1f);
                yield return DragRing(1, 20, 7.5f);
                Assert.AreEqual(52.5f, Part(1).Rotation.eulerAngles.y, 4);
                Assert.Greater(Quaternion.Angle(Quaternion.Euler(0, 45, 0), Part(1).Rotation), 2);
                yield return DragRing(0, -30, 90);
                Assert.Less(Quaternion.Angle(Part(1).Rotation, Quaternion.AngleAxis(90, Vector3.right) *
                    Quaternion.Euler(0, 52.5f, 0)), 6, "Around the ship's axis, not its own");
            }
        }

        [UnityTest]
        public IEnumerator KeysReachEveryHandle()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return OpenYard();
            OpenUnturned("drive.booster", new Vector3(0.55f, -0.13f, -1.84f));
            var home = Part(1).Position;
            yield return null;
            _heard.Clear();
            _root.Q("space").Focus();
            Key(KeyCode.RightArrow);
            Assert.AreEqual(home, Part(1).Position, "Place has no handles");
            foreach (var mode in new[] { "offset", "turn" })
            {
                Press(mode);
                yield return Hear(mode, "Tap");
                yield return null;
                var axes = new HashSet<int>();
                foreach (var (key, back) in new[] { (KeyCode.RightArrow, KeyCode.LeftArrow), (KeyCode.UpArrow, KeyCode.DownArrow),
                    (KeyCode.PageUp, KeyCode.PageDown) })
                {
                    yield return null;
                    Key(key);
                    var moved = Part(1).Position - home;
                    if (mode == "offset")
                    {
                        axes.Add(Enumerable.Range(0, 3).Single(axis => Mathf.Abs(Mathf.Abs(moved[axis]) - 0.05f) < 1e-4f));
                        Assert.AreEqual(0.05f, moved.magnitude, 1e-4f);
                        var across = At(home + moved) - At(home);
                        Assert.IsTrue(key == KeyCode.RightArrow ? across.x > 0 : across.y < 0, $"{key} goes {across}");
                    }
                    else
                    {
                        Part(1).Rotation.ToAngleAxis(out var angle, out var around);
                        Assert.AreEqual(15, angle, 0.01f);
                        axes.Add(Enumerable.Range(0, 3).Single(axis => Mathf.Abs(Mathf.Abs(around[axis]) - 1) < 1e-3f));
                        AssertNear(home, Part(1).Position);
                    }
                    yield return Hear($"{key}", "Place");
                    yield return null;
                    Key(back);
                    AssertNear(home, Part(1).Position);
                    Assert.Less(Quaternion.Angle(Quaternion.identity, Part(1).Rotation), 0.05f, $"{back}");
                    yield return Hear($"{back}", "Place");
                }
                Assert.AreEqual(3, axes.Count, $"{mode}: every handle has its keys");
            }
            var space = _root.Q("space");
            space.Focus();
            using (var go = NavigationMoveEvent.GetPooled(NavigationMoveEvent.Direction.Right))
            {
                go.target = space;
                space.SendEvent(go);
            }
            Assert.AreSame(space, space.focusController.focusedElement, "The arrow keys belong to the part");
            for (var i = 0; i < 12; i++)
            {
                Press("undo");
            }
            Assert.AreEqual(Quaternion.identity, Part(1).Rotation, "Every key press is one step");
            AssertNear(home, Part(1).Position);
            Assert.AreEqual(2, Count());
        }

        [UnityTest]
        public IEnumerator HandlesShareTheScreenWithOtherFingersAndParts()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            OpenUnturned("drive.booster", new Vector3(0.55f, -0.13f, 1.84f), BesideNose);
            var first = Part(1).Position;
            var second = Part(2).Position;
            AssertNoHandles("Place");
            foreach (var mode in new[] { "offset", "turn" })
            {
                Press(mode);
                yield return null;
                yield return null;
                // A second finger ends the drag and zooms. It starts towards the middle, clear of the panels.
                typeof(Presentation.Yard.Shipyard).GetField("_zoom", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).SetValue(_yard, 1f);
                yield return null;
                yield return null;
                var size = _camera.orthographicSize;
                var from = mode == "offset" ? Arrow(1) : Ring(1, 20);
                var to = mode == "offset" ? from + Vector2.down * 50 : Ring(1, 60);
                Touch(0, from, TouchPhase.Began);
                Touch(0, to, TouchPhase.Moved);
                var place = Part(2).Position;
                var turn = Part(2).Rotation;
                Assert.IsTrue(place != second || turn != Quaternion.identity, "The handle works");
                var middle = (_root.Q("tray").worldBound.xMax + _root.Q("design").worldBound.xMin) / 2;
                var inwards = from.x > middle ? Vector2.left : Vector2.right;
                Touch(1, from + inwards * 100, TouchPhase.Began);
                Touch(1, from + inwards * 200, TouchPhase.Moved);
                Touch(1, from + inwards * 200, TouchPhase.Ended);
                Touch(0, to + Vector2.down * 60, TouchPhase.Moved);
                Touch(0, to + Vector2.down * 60, TouchPhase.Ended);
                yield return null;
                Assert.Less(_camera.orthographicSize, size * 0.9f, mode);
                Assert.AreEqual(place, Part(2).Position);
                Assert.AreEqual(turn, Part(2).Rotation);
                Press("undo");
                Assert.AreEqual(second, Part(2).Position, "One step");
                Assert.AreEqual(Quaternion.identity, Part(2).Rotation, "One step");
                yield return null;
                AssertNoHandles("Nothing is selected after an undo");
                // The fingers also carried the view along. Look at the hull again.
                _root.Q("space").Focus();
                Key(KeyCode.Home);

                // A button pressed meanwhile finishes it too, and so does the system.
                Choose(second);
                yield return null;
                yield return null;
                from = mode == "offset" ? Arrow(1) : Ring(1, 20);
                to = mode == "offset" ? from + new Vector2(30, -50) : Ring(1, 60);
                Touch(0, from, TouchPhase.Began);
                Touch(0, to, TouchPhase.Moved);
                Assert.IsTrue(Part(2).Position != second || Part(2).Rotation != Quaternion.identity, $"The handle works again: {mode}");
                TapButton("remove", 1);
                Assert.AreEqual(2, Count());
                FinishFirstFinger(second);
                Press("undo");
                Press("undo");
                Assert.AreEqual(second, Part(2).Position);
                Assert.AreEqual(Quaternion.identity, Part(2).Rotation);
                Choose(second);
                yield return null;
                yield return null;
                Touch(0, from, TouchPhase.Began);
                Touch(0, from, TouchPhase.Canceled);
                Touch(0, from + Vector2.down * 60, TouchPhase.Moved);
                Assert.AreEqual(second, Part(2).Position);

                // Next to the handles a drag looks around, over a part as well. Only a tap chooses.
                var draft = JsonUtility.ToJson(_yard.Draft.Blueprint);
                var view = Eye.rotation;
                Drag(At(first), At(first) + Vector2.right * 40);
                Assert.Greater(Quaternion.Angle(view, Eye.rotation), 5, mode);
                Assert.AreEqual(draft, JsonUtility.ToJson(_yard.Draft.Blueprint));
                yield return null;
                var handles = Handle(1).position;
                Tap(At(first));
                yield return null;
                yield return null;
                Assert.Greater(Vector3.Distance(handles, Handle(1).position), 0.5f, "Another part, the same handles");
                // The hull holds the design together and never gets any.
                Look(FromHigher + Vector2.up * 20);
                yield return null;
                Tap(At(new Vector3(-1.9f, -0.1f, 0)));
                yield return null;
                yield return null;
                AssertNoHandles("The hull stays where it is");
                Assert.IsFalse(_root.Q("remove").enabledSelf);
                OpenUnturned("drive.booster", new Vector3(0.55f, -0.13f, 1.84f), BesideNose);
            }
        }

        [UnityTest]
        public IEnumerator HandlesStopAtTheLimitsAndFollowTheWheel()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return OpenYard();
            Tap("tank.standard");
            Press("offset");
            for (var axis = 0; axis < 3; axis++)
            {
                foreach (var end in new[] { 1, -1 })
                {
                    yield return null;
                    yield return null;
                    var start = Part(1).Position;
                    var from = Arrow(axis);
                    var to = from + (At(start + ShipAxes[axis]) - At(start)) * (end * 20);
                    Drag(from, to);
                    Assert.AreEqual(end * ShipBlueprint.Reach[axis], Part(1).Position[axis], 1e-4f, $"axis {axis}");
                    yield return null;
                    yield return null;
                    _heard.Clear();
                    var revision = _yard.Draft.Revision;
                    from = Arrow(axis);
                    Drag(from, from + (At(start + ShipAxes[axis]) - At(start)) * end);
                    yield return Hear("pushing on at the limit");
                    Assert.AreEqual(revision, _yard.Draft.Revision, "Nothing changed, so nothing is checked or kept");
                }
                // The far ends of the area are out of the usual view until it draws back.
                Press("undo");
                yield return RoomMade();
                Choose(Part(1).Position);
                Press("undo");
                yield return RoomMade();
                Choose(Part(1).Position);
            }

            yield return null;
            yield return null;
            var home = Part(1).Position;
            var grip = Arrow(0);
            Point(EventType.MouseDown, grip);
            // Up is the hull.
            Scroll(grip, 1);
            Assert.AreEqual(home.y - 0.1f, Part(1).Position.y, 1e-4f, "The wheel lowers whatever is held");
            Point(EventType.MouseDrag, grip + (At(home + Vector3.left * 0.5f) - At(home)));
            Assert.AreEqual(home.y - 0.1f, Part(1).Position.y, 1e-4f);
            Assert.AreEqual(home.x - 0.5f, Part(1).Position.x, 0.05f);
            Point(EventType.MouseUp, grip);
            Press("undo");
            Assert.AreEqual(home, Part(1).Position, "One step");
            var size = _camera.orthographicSize;
            Scroll(grip, 1);
            yield return null;
            Assert.Greater(_camera.orthographicSize, size, "Otherwise it zooms");
        }

        [UnityTest]
        public IEnumerator EveryHandleCanBeReachedFromEverywhere()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var corner = (Vector3)ShipBlueprint.Reach;
            var spots = new[] { Vector3.zero, corner, -corner, new Vector3(corner.x, corner.y, -corner.z),
                new Vector3(-corner.x, -corner.y, corner.z) };
            foreach (var shape in new[] { new Vector2Int(1600, 900), new Vector2Int(1600, 720) })
            {
                var screen = new RenderTexture(shape.x, shape.y, 24);
                var panel = _yard.GetComponent<UIDocument>().panelSettings;
                try
                {
                    panel.targetTexture = _camera.targetTexture = screen;
                    yield return Within(10, () =>
                    {
                        var size = _root.panel.visualTree.layout.size;
                        return Mathf.Abs(size.x / size.y - (float)shape.x / shape.y) < 0.01f && _root.Q("tools").worldBound.yMax <= size.y;
                    });
                    foreach (var zoom in new[] { -30, 30 })
                    {
                        Scroll(Vector2.zero, zoom, 30);
                        foreach (var spot in spots)
                        {
                            foreach (var view in new[] { new Vector2(20, 0), new Vector2(20, 45), new Vector2(39, 23), new Vector2(88, 180), new Vector2(50, 270),
                                new Vector2(0, 90), new Vector2(0, 135), new Vector2(0, 315), new Vector2(-3, 40), new Vector2(-39, 23), new Vector2(-88, 180) })
                            {
                                yield return CheckHandles(spot, view, $"{shape}, zoom {zoom}, part {spot}, view {view}");
                            }
                        }
                    }
                }
                finally
                {
                    panel.targetTexture = null;
                    _camera.targetTexture = null;
                    screen.Release();
                }
            }
        }

        [UnityTest]
        public IEnumerator HandlesAreHeardOnlyWhenTheyMoveSomething()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return OpenYard();
            OpenUnturned("drive.booster", BesideNose);
            var home = Part(1).Position;
            yield return null;
            _heard.Clear();
            foreach (var mode in new[] { "offset", "turn" })
            {
                Press(mode);
                yield return Hear(mode, "Tap");
                var grip = mode == "offset" ? Arrow(1) : Ring(1, 20);
                var goal = mode == "offset" ? grip + Vector2.down * 60 : Ring(1, 70);
                Touch(0, grip, TouchPhase.Began);
                Touch(0, grip + Vector2.right * 2, TouchPhase.Moved);
                Touch(0, grip + Vector2.right * 2, TouchPhase.Ended);
                yield return Hear("a handle that was only touched");
                Assert.AreEqual(home, Part(1).Position);
                Assert.AreEqual(Quaternion.identity, Part(1).Rotation);
                Assert.IsTrue(_root.Q("remove").enabledSelf, "Still selected");
                Touch(0, grip, TouchPhase.Began);
                Touch(0, goal, TouchPhase.Moved);
                yield return Hear("pulling it");
                Touch(0, goal, TouchPhase.Ended);
                yield return Hear("letting go", "Place");
                Press("undo");
                yield return Hear("undo", "Tap");
                Assert.AreEqual(home, Part(1).Position);
                Assert.AreEqual(Quaternion.identity, Part(1).Rotation);
                Tap(At(home));
                yield return Hear("choosing a part", "Pick");
            }
        }

        [UnityTest]
        public IEnumerator HandlesWorkInARefitAndStayInTheYard()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            OpenDesign(ShipLaunchTests.Traveller());
            SelectPart("drive.booster");
            Press("offset");
            yield return null;
            yield return null;
            Assert.IsNotNull(Handle(0));
            yield return Settle();
            Press("launch");
            yield return null;
            AssertNoHandles("Paid for");
            yield return EnterFlight();
            AssertNoHandles("In flight");
            var ship = Ship(World);
            yield return Sell(ship, 10);
            yield return OpenBay();
            AssertNoHandles("Nothing is selected yet");
            SelectPart("hold.standard", 0.5f);
            var index = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == "hold.standard");
            var home = Part(index).Position;
            Press("offset");
            yield return null;
            yield return null;
            Assert.AreEqual("Yard", LayerMask.LayerToName(Handle(1).gameObject.layer));
            var grip = Arrow(1);
            Drag(grip, grip + At(home + Vector3.up * 0.1f) - At(home));
            Assert.Greater(Part(index).Position.y, home.y + 0.03f);
            Assert.IsTrue(_yard.Draft.Changed);
            Assert.AreEqual("$0", _root.Q<Label>("cost").text);
            var moved = Part(index).Position;
            yield return Settle();
            Assert.AreEqual("ready", Look(), Status());
            yield return null;
            grip = Arrow(1);
            Press("launch");
            yield return null;
            AssertNoHandles("While the habitat decides");
            yield return LeaveBay();
            AssertNoHandles("Back in flight");
            Assert.AreEqual(moved, ShipDesign.Read(World, ship, "Traveller").Parts[index].Position);
        }

        [UnityTest]
        public IEnumerator ModeNamesFitInEveryLanguageAndShape()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Tap("drive.booster");
            Press("offset");
            var text = (Localizer)LocalizerHost.Current;
            var panel = _yard.GetComponent<UIDocument>().panelSettings;
            try
            {
                foreach (var width in new[] { 900, 720 })
                {
                    var screen = new RenderTexture(1600, width, 24);
                    panel.targetTexture = _camera.targetTexture = screen;
                    yield return Within(10, () =>
                    {
                        var size = _root.panel.visualTree.layout.size;
                        return Mathf.Abs(size.x / size.y - 1600f / width) < 0.01f;
                    });
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        yield return null;
                        yield return null;
                        var where = $"{language.Code} at {width}";
                        Assert.IsFalse(language.Table.TryGet("yard.blendNew", out _), where);
                        CheckFit(_root.Q("modes"), where);
                        CheckFit(_root.Q("launch"), where);
                        Assert.AreEqual(text.Get("yard.blend"), _root.Q<Button>("blend").tooltip, where);
                        Assert.Less(_root.Q("modes").worldBound.xMax, _root.Q("launch").worldBound.xMin, "Set apart");
                        foreach (var each in Modes)
                        {
                            KeysTo(_root.Q(each));
                            yield return null;
                            yield return null;
                            var tip = _root.Q<Label>("name-tip");
                            Assert.AreEqual(text.Get("yard." + each), tip.text, where);
                            // On the bench beside the modes, clear of the tray above them.
                            Assert.GreaterOrEqual(tip.worldBound.xMin, _root.Q("tools").worldBound.xMax, where);
                            Assert.IsFalse(tip.worldBound.Overlaps(_root.Q("modes").worldBound), where);
                            Assert.IsTrue(Inside(Bench(), tip.worldBound), $"{where}: {tip.worldBound} on {Bench()}");
                        }
                        Press("offset");
                    }
                    panel.targetTexture = _camera.targetTexture = null;
                    screen.Release();
                }
            }
            finally
            {
                text.Use(text.Source);
                panel.targetTexture = null;
            }
        }

        private IEnumerator OpenYard()
        {
            // The test goes on before the scene is there. Until then a yard that was open is still found.
            var before = GameObject.Find("Shipyard");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return Within(60, () => before == null);
            yield return EnterYard();
        }

        private void AssertMode(string mode)
        {
            CollectionAssert.AreEqual(new[] { mode }, Modes.Where(each => _root.Q(each).ClassListContains("active")));
        }

        // Here a booster holds beside the nose.
        private static readonly Vector3 BesideNose = new(1.9f, -0.1f, -1.84f);

        // Parts of one kind that are turned like the ship, whatever the clay under them. The last one is chosen.
        private void OpenUnturned(string id, params Vector3[] places)
        {
            var design = Bare();
            foreach (var place in places)
            {
                design.Parts.Add(ShipLaunchTests.Part(id, place));
            }
            OpenDesign(design);
            Select(places.Length);
        }

        private static void AssertNoHandles(string reason)
        {
            Assert.IsNull(GameObject.Find("Yard handles"), reason);
        }

        private static Transform Handle(int axis)
        {
            var handle = GameObject.Find("Handle " + "XYZ"[axis]);
            Assert.IsNotNull(handle, "There is no handle");
            return handle.transform;
        }

        // Halfway along the arrow as it is drawn.
        private Vector2 Arrow(int axis)
        {
            return Drawn(Handle(axis).TransformPoint(0, 71, 0));
        }

        private Vector2 Ring(int axis, float angle)
        {
            return Drawn(Handle(axis).TransformPoint(Quaternion.AngleAxis(angle, Vector3.up) * Vector3.right * 92));
        }

        private IEnumerator DragRing(int axis, float from, float angle, bool mouse = false)
        {
            yield return null;
            yield return null;
            var path = new List<Vector2>();
            var steps = Mathf.CeilToInt(Mathf.Abs(angle) / 20);
            for (var i = 0; i <= steps; i++)
            {
                path.Add(Ring(axis, from + angle * i / steps));
            }
            for (var i = 0; i <= steps; i++)
            {
                if (mouse)
                {
                    Point(i == 0 ? EventType.MouseDown : EventType.MouseDrag, path[i]);
                }
                else
                {
                    Touch(0, path[i], i == 0 ? TouchPhase.Began : TouchPhase.Moved);
                }
            }
            if (mouse)
            {
                Point(EventType.MouseUp, path[^1]);
            }
            else
            {
                Touch(0, path[^1], TouchPhase.Ended);
            }
        }

        private void Pull(Vector2 from, Vector2 to, bool mouse)
        {
            if (!mouse)
            {
                Drag(from, to);
                return;
            }
            Point(EventType.MouseDown, from);
            Point(EventType.MouseDrag, Vector2.Lerp(from, to, 0.5f));
            Point(EventType.MouseDrag, to);
            Point(EventType.MouseUp, to);
        }

        private void Choose(Vector3 part)
        {
            // A tap on the chosen one would let it go.
            if (_yard.Draft.Blueprint.Parts.FindIndex(each => each.Position == part) != Hidden<int>("_selected"))
            {
                Tap(Spot(part));
            }
            Assert.IsTrue(_root.Q("remove").enabledSelf, $"No part at {part}");
        }

        // Where the yard itself finds the part, as with the wings, whose middle is covered by the hull.
        private Vector2 Spot(Vector3 part)
        {
            var index = _yard.Draft.Blueprint.Parts.FindIndex(each => each.Position == part);
            var spot = Enumerable.Range(0, 31 * 31).Select(i => At(part) + new Vector2(i % 31 - 15, i / 31 - 15) * 10)
                .OrderBy(each => Vector2.Distance(each, At(part)))
                .FirstOrDefault(each => Hit(each) == index);
            Assert.AreNotEqual(Vector2.zero, spot, $"No part at {part}");
            return spot;
        }

        // The part that the yard finds there, or -1.
        private int Hit(Vector2 spot)
        {
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(Presentation.Yard.Shipyard);
            return (int)type.GetMethod("Pick", hidden).Invoke(_yard, new[] { type.GetMethod("RayAt", hidden).Invoke(_yard, new object[] { spot }) });
        }

        private void Tap(Vector2 position)
        {
            Touch(0, position, TouchPhase.Began);
            Touch(0, position, TouchPhase.Ended);
        }

        // Every handle of a part here is on the free part of the screen and moves it.
        private IEnumerator CheckHandles(Vector3 spot, Vector2 view, string where)
        {
            var design = ShipBlueprintTests.Mochi();
            design.Parts.RemoveRange(1, design.Parts.Count - 1);
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", spot));
            OpenDesign(design);
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(Presentation.Yard.Shipyard);
            type.GetField("_pitch", hidden).SetValue(_yard, view.x);
            type.GetField("_yaw", hidden).SetValue(_yard, view.y);
            type.GetField("_selected", hidden).SetValue(_yard, 1);
            var bench = Bench();
            foreach (var mode in new[] { "offset", "turn" })
            {
                Press(mode);
                for (var axis = 0; axis < 3; axis++)
                {
                    type.GetField("_selected", hidden).SetValue(_yard, 1);
                    yield return null;
                    yield return null;
                    var what = $"{where}, {mode} {axis}";
                    var turning = mode == "turn";
                    var from = turning ? Ring(axis, 20) : Arrow(axis);
                    // Every ring as drawn this time, every 5 degrees.
                    var rings = turning ? Enumerable.Range(0, 3).Select(each => Rings(each, 72)).ToArray() : null;
                    for (var angle = 0; angle < 360; angle += 45)
                    {
                        Assert.IsTrue(bench.Contains(turning ? rings[axis][angle / 5] : Drawn(Handle(axis).TransformPoint(0, 112, 0))), what);
                    }
                    if (turning)
                    {
                        // Wherever rings cross, one of them may win. Start where this one is alone, on its half towards the
                        // viewer. Only those halves can be taken: seen level, one ring hides the far half of another.
                        var handles = Enumerable.Range(0, 3).Select(Handle).ToArray();
                        float Depth(int ring, float angle) => Vector3.Dot(handles[ring].TransformPoint(Quaternion.AngleAxis(angle,
                            Vector3.up) * Vector3.right * 92) - handles[ring].position, _camera.transform.forward);
                        var deepest = Enumerable.Range(0, 24).Max(i => Mathf.Abs(Depth(axis, i * 15f)));
                        var others = Enumerable.Range(0, 3).Where(other => other != axis).SelectMany(other =>
                            rings[other].Where((_, i) => Depth(other, i * 5f) < 1e-4f)).ToArray();
                        var lone = Enumerable.Range(0, 24).Select(i => i * 15f).Where(angle => Depth(axis, angle) <= -0.25f * deepest)
                            .OrderByDescending(angle => others.Min(point => Vector2.Distance(rings[axis][(int)angle / 5], point)))
                            .First();
                        var last = JsonUtility.ToJson(Part(1));
                        yield return DragRing(axis, lone, 40);
                        Assert.Less(Quaternion.Angle(Quaternion.AngleAxis(40, ShipAxes[axis]), Part(1).Rotation), 4, what);
                        Assert.AreNotEqual(last, JsonUtility.ToJson(Part(1)), what);
                    }
                    else
                    {
                        var length = Drawn(Handle(axis).TransformPoint(0, 112, 0)) - Drawn(Handle(axis).TransformPoint(0, 30, 0));
                        Assert.Greater(length.magnitude, 35, $"{what}: long enough for a finger");
                        // Towards the middle, where there is room.
                        var inwards = At(spot - ShipAxes[axis] * Mathf.Sign(spot[axis] + 0.01f)) - At(spot);
                        if (inwards.magnitude < 1)
                        {
                            // The axis points straight at the viewer, so only the arrow shows a way.
                            var points = Vector3.Dot(ShipRoot.InverseTransformDirection(Handle(axis).up), ShipAxes[axis]);
                            inwards = length * -Mathf.Sign(points * (spot[axis] + 0.01f));
                        }
                        Drag(from, from + inwards.normalized * 60);
                        var moved = Part(1).Position - spot;
                        Assert.Less(moved[axis] * Mathf.Sign(spot[axis] + 0.01f), -0.05f, what);
                        Assert.AreEqual(Mathf.Abs(moved[axis]), moved.magnitude, 1e-4f, what);
                    }
                    Press("undo");
                }
            }
        }

        // Points on a ring as drawn, all at once.
        private Vector2[] Rings(int axis, int count)
        {
            var handle = Handle(axis);
            return Enumerable.Range(0, count)
                .Select(i => Drawn(handle.TransformPoint(Quaternion.AngleAxis(i * 360f / count, Vector3.up) * Vector3.right * 92))).ToArray();
        }

        // A key goes wherever the focus is, as on a real keyboard.
        private void Key(KeyCode code, EventModifiers modifiers = EventModifiers.None)
        {
            var focused = _root.panel.focusController.focusedElement as VisualElement;
            Assert.IsNotNull(focused, "Nothing has the focus");
            using var key = KeyDownEvent.GetPooled('\0', code, modifiers);
            key.target = focused;
            focused.SendEvent(key);
        }

        // As the keys or a controller get there. Focus() alone is how the game gives the focus back.
        private static void KeysTo(VisualElement item)
        {
            item.Focus();
            using var focus = FocusEvent.GetPooled(item, null, VisualElementFocusChangeDirection.right, item.focusController);
            item.SendEvent(focus);
        }

        private void Point(EventType type, Vector2 position)
        {
            var mouse = new Event { type = type, mousePosition = position, clickCount = 1 };
            using EventBase pointer = type switch
            {
                EventType.MouseDown => PointerDownEvent.GetPooled(mouse),
                EventType.MouseUp => PointerUpEvent.GetPooled(mouse),
                _ => PointerMoveEvent.GetPooled(mouse)
            };
            _root.panel.visualTree.SendEvent(pointer);
        }

        private void Scroll(Vector2 position, float notches, int times = 1)
        {
            var space = _root.Q("space");
            for (var i = 0; i < times; i++)
            {
                using var wheel = WheelEvent.GetPooled(new Event
                {
                    type = EventType.ScrollWheel, mousePosition = position, delta = new Vector2(0, notches)
                });
                wheel.target = space;
                space.SendEvent(wheel);
            }
        }
    }
}
