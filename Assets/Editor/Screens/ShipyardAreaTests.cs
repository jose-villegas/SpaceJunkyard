using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The whole build area can be seen, and every part in it reached, by finger and by mouse.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator FarthestViewShowsTheWholeAreaAndEveryPartInIt()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            Vector3 reach = (float3)ShipBlueprint.Reach;
            foreach (var size in new[] { new Vector2Int(1600, 900), new Vector2Int(2400, 1080), new Vector2Int(1200, 900) })
            {
                var screen = new RenderTexture(size.x, size.y, 24);
                try
                {
                    yield return UsePhone(screen);
                    // A folded wing at the far corner and a booster on end at the opposite one.
                    var design = Bare();
                    design.Parts.Add(ShipLaunchTests.Part("solar.wing", reach));
                    design.Parts.Add(Far("drive.booster", -reach.x, -reach.y, -reach.z));
                    OpenDesign(design);
                    // Each screen starts from the usual view.
                    _root.Q("space").Focus();
                    Key(KeyCode.Home);
                    yield return RoomMade();
                    var middle = _root.panel.visualTree.layout.size / 2;
                    var near = _camera.orthographicSize;
                    for (var i = 0; i < 40; i++)
                    {
                        Wheel(middle, 1);
                    }
                    yield return RoomMade();
                    var farthest = _camera.orthographicSize;
                    Wheel(middle, 1);
                    yield return null;
                    Assert.AreEqual(farthest, _camera.orthographicSize, $"{size}: no farther");

                    // The view is no larger than it takes.
                    var free = FreeSpace();
                    Assert.Greater(AssertAreaInSight(free, $"{size} at the farthest"), 0.9f, $"{size}: the area fills the space");

                    // Zoomed out about a point aside from the middle, by wheel or by fingers, and dragged about, it all
                    // stays in sight.
                    var aside = middle + new Vector2(0.6f * middle.y, 0);
                    Key(KeyCode.Home);
                    yield return RoomMade();
                    for (var i = 0; i < 40; i++)
                    {
                        Wheel(aside, 1);
                    }
                    yield return RoomMade();
                    AssertAreaInSight(free, $"{size} zoomed out aside");
                    foreach (var by in new[] { new Vector2(900, 500), new Vector2(-1800, -1000), new Vector2(1800, 0) })
                    {
                        MouseDrag(1, middle, middle + by);
                        AssertAreaInSight(free, $"{size} dragged by {by}");
                    }
                    Key(KeyCode.Home);
                    yield return RoomMade();
                    var pinch = new Vector2(free.center.x + 0.25f * free.width, free.center.y);
                    var apart = new Vector2(0.2f * free.width, 0);
                    for (var i = 0; i < 6; i++)
                    {
                        Touch(0, pinch - apart, TouchPhase.Began);
                        Touch(1, pinch + apart, TouchPhase.Began);
                        var (a, b) = MoveFingers(pinch - apart, pinch + apart, pinch - apart / 10, pinch + apart / 10);
                        Touch(0, a, TouchPhase.Ended);
                        Touch(1, b, TouchPhase.Ended);
                    }
                    yield return RoomMade();
                    Assert.AreEqual(farthest, _camera.orthographicSize, 1e-4f, $"{size}: pinched as far as it goes");
                    AssertAreaInSight(free, $"{size} pinched aside");

                    for (var i = 0; i < 80; i++)
                    {
                        Wheel(middle, -1);
                    }
                    yield return RoomMade();
                    Assert.AreEqual(0.5f * near, _camera.orthographicSize, 0.01f, $"{size}: half the view at the closest");
                }
                finally
                {
                    PutPhoneAway(screen);
                }
            }
        }

        // Zoomed partway out and dragged across, the middle of the view stays above the area, and stays put after.
        [UnityTest]
        public IEnumerator DragsPartwayOutNeverLookPastTheArea()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            var screen = new RenderTexture(1600, 900, 24);
            try
            {
                yield return UsePhone(screen);
                OpenDesign(Bare());
                var middle = _root.panel.visualTree.layout.size / 2;
                foreach (var (notches, button, by) in new[] { (12, 2, new Vector2(180, -180)), (13, 1, new Vector2(-120, 180)) })
                {
                    _root.Q("space").Focus();
                    Key(KeyCode.Home);
                    yield return RoomMade();
                    for (var i = 0; i < notches; i++)
                    {
                        Wheel(middle, 1);
                    }
                    yield return RoomMade();
                    var moment = $"{notches} notches out, button {button}";
                    MouseButton(EventType.MouseDown, middle, button);
                    foreach (var step in new[] { 0.5f, 1 })
                    {
                        MouseButton(EventType.MouseDrag, middle + step * by, button);
                        AssertLookingAtTheArea($"{moment}, dragged {step * by}");
                    }
                    MouseButton(EventType.MouseUp, middle + by, button);
                    var look = LookPoint();
                    for (var i = 0; i < 5; i++)
                    {
                        yield return null;
                        Assert.Less(Vector3.Distance(look, LookPoint()), 1e-4f, $"{moment}: still after {i + 1} frames");
                    }
                }
            }
            finally
            {
                PutPhoneAway(screen);
            }
        }

        // The bare yard zoomed out about a point aside: what is under the cursor stays close to it all the way, and the
        // farthest view shows the whole area.
        [UnityTest]
        public IEnumerator BareYardZoomedOutAsideEndsOnTheWholeArea()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            var screen = new RenderTexture(1600, 900, 24);
            try
            {
                yield return UsePhone(screen);
                OpenDesign(Bare());
                yield return RoomMade();
                var middle = _root.panel.visualTree.layout.size / 2;
                var aside = middle + new Vector2(0.6f * middle.y, 0);
                for (var notch = 1; notch <= 40; notch++)
                {
                    var under = Under(aside);
                    Wheel(aside, 1);
                    Assert.Less(Vector2.Distance(aside, At(under)), 60, $"Notch {notch}");
                    AssertLookingAtTheArea($"Notch {notch}");
                }
                yield return RoomMade();
                AssertAreaInSight(FreeSpace(), "Zoomed out aside");
            }
            finally
            {
                PutPhoneAway(screen);
            }
        }

        [UnityTest]
        public IEnumerator ZoomFollowsTheCursorAndFingersAndDragsPan()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            var screen = new RenderTexture(1600, 900, 24);
            try
            {
                yield return UsePhone(screen);
                OpenDesign(LargerAreaTests.Outrigger());
                yield return RoomMade();
                var hold = _yard.Draft.Blueprint.Parts.Find(part => part.Id == "hold.large").Position;
                var spot = At(hold);
                var size = _camera.orthographicSize;

                // The wheel zooms about the cursor.
                for (var i = 0; i < 4; i++)
                {
                    Wheel(spot, -1);
                }
                yield return null;
                Assert.Less(_camera.orthographicSize, 0.75f * size);
                AssertClose(spot, At(hold), "Zoomed about the cursor");

                // A right or middle drag carries the view along, one way and back.
                foreach (var button in new[] { 1, 2 })
                {
                    var by = new Vector2(-150, 60) * (button == 1 ? 1 : -1);
                    MouseDrag(button, spot, spot + by);
                    AssertClose(spot + by, At(hold), $"Button {button}");
                    spot = At(hold);
                }

                // So do two fingers that move together. They do not zoom until one of them lifts.
                var (a, b) = (spot + new Vector2(-60, 0), spot + new Vector2(60, 0));
                // Not to the right: the next fingers would land on the panel there.
                var move = new Vector2(-60, -40);
                Touch(0, a, TouchPhase.Began);
                Touch(1, b, TouchPhase.Began);
                (a, b) = MoveFingers(a, b, a + move, b + move);
                yield return RoomMade();
                AssertClose(spot + move, At(hold), "Two fingers");
                size = _camera.orthographicSize;
                (a, b) = MoveFingers(a, b, a - new Vector2(60, 0), b + new Vector2(60, 0));
                yield return RoomMade();
                Assert.AreEqual(size, _camera.orthographicSize, 1e-4f, "A move does not turn into a pinch");
                Touch(0, a, TouchPhase.Ended);
                Touch(1, b, TouchPhase.Ended);

                // A pinch keeps what is between the fingers where it was as they began, also beside a thumb that rests and
                // under a hand that drifts. In and out again leads back to the same view.
                spot = At(hold);
                var (kept, usual) = (At(Vector3.zero), _camera.orthographicSize);
                foreach (var (from, to) in new[] { (120, 150), (150, 120) })
                {
                    a = spot - new Vector2(from / 2f, 0);
                    size = _camera.orthographicSize;
                    Touch(0, a, TouchPhase.Began);
                    Touch(1, a + new Vector2(from, 0), TouchPhase.Began);
                    for (var step = 1; step <= 10; step++)
                    {
                        var drift = new Vector2(0, step);
                        Touch(0, a + drift, TouchPhase.Moved);
                        Touch(1, a + drift + new Vector2(Mathf.Lerp(from, to, step / 10f), 0), TouchPhase.Moved);
                        yield return null;
                        Assert.Less(Vector2.Distance(spot, At(hold)), 1, $"Pinch from {from} to {to}, step {step}");
                    }
                    Assert.AreEqual(size * from / to, _camera.orthographicSize, 0.01f * size, "Spread");
                    MoveFingers(a, a + new Vector2(to, 0), a + move, a + move + new Vector2(to, 0));
                    yield return RoomMade();
                    Assert.Less(Vector2.Distance(spot, At(hold)), 1, "A pinch does not turn into a move");
                    Touch(0, a + move, TouchPhase.Ended);
                    Touch(1, a + move + new Vector2(to, 0), TouchPhase.Ended);
                }
                Assert.AreEqual(usual, _camera.orthographicSize, 1e-3f);
                Assert.Less(Vector2.Distance(kept, At(Vector3.zero)), 1, "In and out again");
                Assert.AreEqual(Count(), LargerAreaTests.Outrigger().Parts.Count, "Fingers that pan move no part");

                // Looking elsewhere, the view leaves the framing to the player.
                size = _camera.orthographicSize;
                var wide = Bare();
                wide.Parts.Add(Far("tank.standard", -ShipBlueprint.Reach.x, 0, ShipBlueprint.Reach.z));
                OpenDesign(wide);
                yield return RoomMade();
                Assert.LessOrEqual(_camera.orthographicSize, size + 1e-4f, "Panned away, nothing draws back");

                // A double tap on empty space looks at the hull again, and the ship is framed as usual.
                var free = FreeSpace();
                var empty = new Vector2(free.xMin + 10, free.yMax - 10);
                Touch(0, empty, TouchPhase.Began);
                Touch(0, empty, TouchPhase.Ended);
                Touch(0, empty, TouchPhase.Began);
                Touch(0, empty, TouchPhase.Ended);
                yield return null;
                AssertClose(_root.panel.visualTree.layout.size / 2, At(Vector3.up * 0.26f), "Back on the hull");
                yield return RoomMade();
                Assert.Greater(_camera.orthographicSize, size);
                AssertWholePartsInSight(free, "Framed again");

                // The middle of the view never leaves the area.
                MouseDrag(2, empty, empty + new Vector2(-5000, -5000));
                var look = LookPoint();
                Assert.IsTrue(math.all(math.abs((float3)look) <= ShipBlueprint.Reach + 1e-3f), $"{look}");
                Assert.Greater(Vector3.Distance(look, Vector3.up * 0.26f), 2, "It went as far as it could");

                // The Home key also brings it back.
                _root.Q("space").Focus();
                Key(KeyCode.Home);
                yield return null;
                AssertClose(_root.panel.visualTree.layout.size / 2, At(Vector3.up * 0.26f), "Home");
            }
            finally
            {
                PutPhoneAway(screen);
            }
        }

        [UnityTest]
        public IEnumerator APartCarriedToTheEdgeSlidesTheView()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            var screen = new RenderTexture(1600, 900, 24);
            try
            {
                yield return UsePhone(screen);
                OpenDesign(ShipBlueprintTests.Mochi());
                yield return RoomMade();
                Press("place");
                var index = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == "hold.standard");
                var home = Part(index).Position;
                var from = At(home);
                var free = FreeSpace();
                var edge = new Vector2(free.xMax - 6, from.y);
                var look = LookPoint();
                Touch(0, from, TouchPhase.Began);
                Touch(0, Vector2.Lerp(from, edge, 0.5f), TouchPhase.Moved);
                Touch(0, edge, TouchPhase.Moved);
                // The view slid.
                yield return Within(3, () => Vector3.Distance(look, LookPoint()) > 0.5f);
                AssertUnder(edge, index, "The part stays under the finger");
                Touch(0, edge, TouchPhase.Ended);
                Assert.Greater(Vector3.Distance(home, Part(index).Position), 0.5f, "It stays beside the ship");
                Press("undo");
                Assert.AreEqual(home, Part(index).Position);

                // Away from the edge nothing slides.
                look = LookPoint();
                var middle = free.center;
                Touch(0, At(home), TouchPhase.Began);
                Touch(0, middle, TouchPhase.Moved);
                for (var i = 0; i < 10; i++)
                {
                    yield return null;
                }
                Assert.AreEqual(look, LookPoint());
                Touch(0, middle, TouchPhase.Ended);
            }
            finally
            {
                PutPhoneAway(screen);
            }
        }

        // The tray is at an edge too. The slide waits until the part has been clear of all of them.
        [UnityTest]
        public IEnumerator APartFromTheTrayLeavesTheShipWhereItIs([Values(false, true)] bool phone)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(phone ? 130 : 100);
                yield return phone ? UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi) : UseScreen(1600, 900, 96);
                if (phone)
                {
                    yield return Open("parts");
                }
                OpenDesign(Bare());
                yield return RoomMade();
                var button = _root.Q("tank.standard");
                var card = button.worldBound.center;
                var free = FreeSpace();
                // At this height all of the way lies in the build area.
                Vector2 Beside(float points) => new(free.xMin + points, free.center.y);
                var look = LookPoint();
                Touch(0, card, TouchPhase.Began);
                yield return Within(3, () => button.style.scale.keyword != StyleKeyword.Null);
                // Sideways, or it would slide the list.
                Touch(0, new Vector2(free.xMin + 2, card.y), TouchPhase.Moved);
                foreach (var points in new[] { 2, 12 })
                {
                    Touch(0, Beside(points), TouchPhase.Moved);
                    for (var i = 0; i < 10; i++)
                    {
                        yield return null;
                    }
                    Assert.AreEqual(2, Count(), $"phone {phone}, at {points}: in hand");
                    Assert.IsTrue(math.all(math.abs(Part(1).Position) < ShipBlueprint.Reach), $"phone {phone}, at {points}: the view could follow");
                    Assert.AreEqual(look, LookPoint(), $"phone {phone}, at {points}");
                }
                // The card lets go of the finger that carries the part, and springs back.
                yield return Within(3, () => button.style.scale.keyword == StyleKeyword.Null);

                // Once it has been in the middle, even between two frames, the edges slide the view as ever.
                Touch(0, free.center, TouchPhase.Moved);
                Touch(0, Beside(6), TouchPhase.Moved);
                yield return Within(3, () => Vector3.Distance(look, LookPoint()) > 0.3f);
                Touch(0, Beside(6), TouchPhase.Ended);

                // Dropped where it came in, it stays there. The view makes room for it but does not slide.
                OpenDesign(Bare());
                _root.Q("space").Focus();
                Key(KeyCode.Home);
                yield return RoomMade();
                var pivot = Hidden<Vector3>("_pivot");
                Touch(0, card, TouchPhase.Began);
                Touch(0, new Vector2(free.xMin + 12, card.y), TouchPhase.Moved);
                Touch(0, Beside(12), TouchPhase.Moved);
                yield return null;
                yield return null;
                Touch(0, Beside(12), TouchPhase.Ended);
                yield return null;
                yield return RoomMade();
                Assert.AreEqual(2, Count());
                Assert.AreEqual(pivot, Hidden<Vector3>("_pivot"));
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // Pressing a part at the edge only takes hold of it, until the finger moves. Another finger zooms.
        [UnityTest]
        public IEnumerator APartPressedAtTheEdgeStaysWhereItIs()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            var screen = new RenderTexture(1600, 900, 24);
            try
            {
                yield return UsePhone(screen);
                OpenDesign(ShipBlueprintTests.Mochi());
                yield return RoomMade();
                Press("place");
                var index = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == "hold.standard");
                var free = FreeSpace();
                var from = At(Part(index).Position);
                var edge = new Vector2(free.xMax - 6, from.y);
                MouseDrag(1, from, edge);
                AssertClose(edge, At(Part(index).Position), "In the band along the edge");
                foreach (var second in new[] { false, true })
                {
                    var (place, look, revision, undo) = (Part(index).Position, LookPoint(), _yard.Draft.Revision, _yard.Draft.CanUndo);
                    Touch(0, edge, TouchPhase.Began);
                    for (var i = 0; i < 10; i++)
                    {
                        yield return null;
                    }
                    if (second)
                    {
                        Touch(1, free.center, TouchPhase.Began);
                        yield return null;
                        Touch(1, free.center, TouchPhase.Ended);
                    }
                    Touch(0, edge, TouchPhase.Ended);
                    var moment = second ? "Then another finger" : "Let go";
                    Assert.AreEqual(place, Part(index).Position, moment);
                    Assert.AreEqual(look, LookPoint(), moment);
                    Assert.AreEqual(revision, _yard.Draft.Revision, moment);
                    Assert.AreEqual(undo, _yard.Draft.CanUndo, moment);
                }
            }
            finally
            {
                PutPhoneAway(screen);
            }
        }

        // However the screen orders the two fingers, and however near a limit, two fingers that move together only pan.
        [UnityTest]
        public IEnumerator FingersThatMoveTogetherNeverZoom()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            var screen = new RenderTexture(1600, 900, 24);
            try
            {
                yield return UsePhone(screen);
                OpenDesign(Bare());
                yield return RoomMade();
                var free = FreeSpace();
                var middle = _root.panel.visualTree.layout.size / 2;
                foreach (var notches in new[] { -1, 1 })
                {
                    for (var i = 0; i < 80; i++)
                    {
                        Wheel(middle, notches);
                    }
                    yield return RoomMade();
                    foreach (var first in new[] { 0, 1 })
                    {
                        var size = _camera.orthographicSize;
                        var fingers = new[] { new Vector2(free.center.x - 60, free.yMin + 60), new Vector2(free.center.x + 60, free.yMin + 60) };
                        var by = new Vector2(-60, 0);
                        Touch(0, fingers[0], TouchPhase.Began);
                        Touch(1, fingers[1], TouchPhase.Began);
                        Touch(first, fingers[first] + by, TouchPhase.Moved);
                        Touch(1 - first, fingers[1 - first] + by, TouchPhase.Moved);
                        Touch(0, fingers[0] + by, TouchPhase.Ended);
                        Touch(1, fingers[1] + by, TouchPhase.Ended);
                        Assert.AreEqual(size, _camera.orthographicSize, 1e-4f, $"Zoomed {(notches < 0 ? "in" : "out")}, finger {first} first");

                        // One is late, which looks like a pinch at first.
                        Touch(0, fingers[0], TouchPhase.Began);
                        Touch(1, fingers[1], TouchPhase.Began);
                        for (var way = 8; way <= 80; way += 8)
                        {
                            Touch(first, fingers[first] + way * Vector2.left, TouchPhase.Moved);
                            Touch(1 - first, fingers[1 - first] + Mathf.Max(0, way - 14) * Vector2.left, TouchPhase.Moved);
                            yield return null;
                        }
                        Touch(first, fingers[first] + 80 * Vector2.left, TouchPhase.Ended);
                        Touch(1 - first, fingers[1 - first] + 66 * Vector2.left, TouchPhase.Ended);
                        yield return RoomMade();
                        Assert.AreEqual(size, _camera.orthographicSize, 1e-4f, $"Zoomed {(notches < 0 ? "in" : "out")}, the other finger late");
                    }
                }
            }
            finally
            {
                PutPhoneAway(screen);
            }
        }

        // A notch that moves from one side to the other moves the whole yard and the panels with it.
        [UnityTest]
        public IEnumerator TheViewFollowsTheSafeAreaFromSideToSide()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            var screen = new RenderTexture(1200, 900, 24);
            var yard = _root.Q("yard");
            try
            {
                yield return UsePhone(screen);
                var (x, y, z) = (ShipBlueprint.Reach.x, ShipBlueprint.Reach.y, ShipBlueprint.Reach.z);
                // On one side only, so the view it takes depends on which side has more room.
                var design = Bare();
                design.Parts.Add(Far("drive.booster", x, y, z));
                yard.style.left = 120;
                OpenDesign(design);
                yield return RoomMade();
                AssertWholePartsInSight(FreeSpace(), "Notch on the left");
                // 108 points are a whole 120 pixels here, so both sides leave exactly the same room.
                foreach (var inset in new[] { 120, 108 })
                {
                    foreach (var left in new[] { false, true })
                    {
                        yard.style.left = left ? inset : 0;
                        yard.style.right = left ? 0 : inset;
                        yield return null;
                        yield return RoomMade();
                        AssertWholePartsInSight(FreeSpace(), $"{inset} points {(left ? "on the left" : "on the right")}");
                    }
                }
            }
            finally
            {
                yard.style.left = yard.style.right = 0;
                PutPhoneAway(screen);
            }
        }

        [UnityTest]
        public IEnumerator AHeldPartKeepsTheViewWhenTheScreenChangesShape()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            var wide = new RenderTexture(1600, 900, 24);
            var narrow = new RenderTexture(1200, 900, 24);
            try
            {
                yield return UsePhone(wide);
                OpenDesign(ShipBlueprintTests.Mochi());
                yield return RoomMade();
                Press("place");
                var size = _camera.orthographicSize;
                var hold = _yard.Draft.Blueprint.Parts.Find(part => part.Id == "hold.standard").Position;
                HoldAndMove(hold, hold + Vector3.right * 0.1f);
                yield return UsePhone(narrow);
                for (var i = 0; i < 5; i++)
                {
                    yield return null;
                    Assert.AreEqual(size, _camera.orthographicSize, "Held");
                }
                Touch(0, At(hold), TouchPhase.Ended);
                yield return RoomMade();
                Assert.AreEqual(7f * 900 / 1200, _camera.orthographicSize, 1e-4f, "Let go, the view suits the screen");
            }
            finally
            {
                PutPhoneAway(wide);
                PutPhoneAway(narrow);
            }
        }

        [UnityTest]
        public IEnumerator WideShipIsReachedBuiltLaunchedAndBerthedFartherOut()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            var screen = new RenderTexture(1600, 900, 24);
            try
            {
                yield return UsePhone(screen);
                // At the farthest view, a beam pulled from the tray still lands under the finger.
                yield return StartOver();
                var middle = _root.panel.visualTree.layout.size / 2;
                for (var i = 0; i < 40; i++)
                {
                    Wheel(middle, 1);
                }
                yield return RoomMade();
                var goal = new Vector3(-1.2f, -0.3f, -1.1f);
                Touch(0, _root.Q("frame.beam").worldBound.center, TouchPhase.Began);
                Touch(0, At(Vector3.zero), TouchPhase.Moved);
                Touch(0, At(goal), TouchPhase.Moved);
                Touch(0, At(goal), TouchPhase.Ended);
                Assert.AreEqual("frame.beam", Part(1).Id);
                AssertUnder(At(goal), 1, "From far away");
            }
            finally
            {
                PutPhoneAway(screen);
            }

            var design = LargerAreaTests.Outrigger();
            OpenDesign(design);
            yield return Settle();
            Assert.AreEqual("", Status());
            Press("save");
            yield return StartOver();
            OpenSaved();
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));
            yield return Settle();
            Press("launch");
            yield return EnterFlight();
            var ship = Ship(World);
            CheckAssembly(World, ship, design, Clay());
            CheckClay(design);
            var reach = World.GetComponentData<ShipDesign>(ship).Reach;
            Assert.AreEqual(ShipClay.FlightReach(ShipClay.Build(design)), reach, 1e-5f);
            Assert.Greater(reach, StationBerth.SnugReach);
            var frame = World.GetComponentData<Presentation.Models.ClayShip>(ship).Frame;
            Assert.AreEqual(ShipClay.FlightScale, World.GetComponentData<LocalTransform>(frame).Scale, 1e-6f,
                "The flight draws the ship at the scale its reach was measured in");

            yield return Sell(ship, 20);
            var order = World.GetComponentData<Collector>(ship);
            Assert.IsTrue(StationBerth.TryBuyer(World, order.LastSale.Buyer, reach, out var berth, out var buyer));
            Assert.IsTrue(StationBerth.InFormation(World.GetComponentData<Orbiter>(ship), berth));
            var station = World.GetComponentData<Orbiter>(order.LastSale.Buyer);
            var angle = World.GetComponentData<Orbiter>(ship).CurrentAngle - station.CurrentAngle;
            Assert.AreEqual(buyer.DockDistance + reach - StationBerth.SnugReach, math.atan2(math.sin(angle), math.cos(angle)) * station.Radius,
                1e-3, "Farther from the station than a ship of the old size");

            // The habitat refits it where it waits.
            yield return OpenBay();
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));
            Tap("hold.standard");
            yield return Settle();
            design = JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_yard.Draft.Blueprint));
            Press("launch");
            yield return LeaveBay();
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(ShipDesign.Read(World, ship, design.Name)));
            CheckClay(design);
            Assert.IsTrue(World.GetComponentData<Collector>(ship).Berthed, "Still in its berth");
        }

        private static ShipBlueprint Bare()
        {
            var design = ShipBlueprintTests.Mochi();
            design.Parts.RemoveRange(1, design.Parts.Count - 1);
            return design;
        }

        // Where the view looks, at the height of the hull's middle.
        private Vector3 LookPoint()
        {
            // Seen level there is no such point, and any other along the way shows at the same place.
            return Mathf.Abs(Eye.forward.y) < 0.01f ? Eye.position + Eye.forward * 20 : Meet(Eye.position, Eye.forward);
        }

        private static Rect Grown(Rect rect, float by)
        {
            return Rect.MinMaxRect(rect.xMin - by, rect.yMin - by, rect.xMax + by, rect.yMax + by);
        }

        private static void AssertClose(Vector2 expected, Vector2 actual, string moment)
        {
            Assert.Less(Vector2.Distance(expected, actual), 2, $"{moment}: expected {expected}, got {actual}");
        }

        // Every corner of the area, as far as a part can reach beyond it, and every part are between the panels. Returns
        // how far toward the edges of the space the corners come, from 0 in the middle to 1 at an edge.
        private float AssertAreaInSight(Rect free, string moment)
        {
            Vector3 reach = (float3)ShipBlueprint.Reach;
            var fill = 0f;
            for (var corner = 0; corner < 8; corner++)
            {
                var side = new Vector3((corner & 1) * 2 - 1, (corner >> 1 & 1) * 2 - 1, (corner >> 2) * 2 - 1);
                var spot = At(Vector3.Scale(side, reach + Vector3.one * 1.37f));
                Assert.IsTrue(Grown(free, 1).Contains(spot), $"{moment}: corner {side} at {spot}, outside {free}");
                fill = Mathf.Max(fill, Mathf.Max(Mathf.Abs(spot.x - free.center.x) / (free.width / 2),
                    Mathf.Abs(spot.y - free.center.y) / (free.height / 2)));
            }
            AssertWholePartsInSight(free, moment);
            return fill;
        }

        // The whole of every part, wings too, as far as the camera sees it, is between the panels.
        private void AssertWholePartsInSight(Rect free, string moment)
        {
            for (var i = 1; i < Count(); i++)
            {
                var outline = Outline(Part(i));
                Assert.IsTrue(Grown(free, 1).Contains(outline.min) && Grown(free, 1).Contains(outline.max),
                    $"{moment}: {Part(i).Id} at {Part(i).Position} covers {outline}, outside {free}");
            }
        }

        // What a part takes of the panel.
        private Rect Outline(ShipPart part)
        {
            var look = LookPoint();
            var middle = At(look);
            var scale = _root.panel.visualTree.layout.size.y / (2 * _camera.orthographicSize);
            var across = ShipClay.Span(part, Eye.right) - Vector3.Dot(look, Eye.right);
            var along = ShipClay.Span(part, Eye.up) - Vector3.Dot(look, Eye.up);
            return Rect.MinMaxRect(middle.x + across.x * scale, middle.y - along.y * scale, middle.x + across.y * scale,
                middle.y - along.x * scale);
        }

        // Two fingers on their way, a little at a time and one after the other, as a screen reports them.
        private (Vector2, Vector2) MoveFingers(Vector2 a, Vector2 b, Vector2 toA, Vector2 toB)
        {
            for (var step = 1; step <= 8; step++)
            {
                Touch(0, Vector2.Lerp(a, toA, step / 8f), TouchPhase.Moved);
                Touch(1, Vector2.Lerp(b, toB, step / 8f), TouchPhase.Moved);
            }
            return (toA, toB);
        }

        private void MouseDrag(int button, Vector2 from, Vector2 to)
        {
            foreach (var (type, at) in new[]
                     {
                         (EventType.MouseDown, from), (EventType.MouseDrag, Vector2.Lerp(from, to, 0.5f)), (EventType.MouseDrag, to),
                         (EventType.MouseUp, to)
                     })
            {
                MouseButton(type, at, button);
            }
        }

        private void MouseButton(EventType type, Vector2 at, int button)
        {
            var mouse = new Event { type = type, mousePosition = at, button = button, clickCount = 1 };
            using EventBase pointer = type switch
            {
                EventType.MouseDown => PointerDownEvent.GetPooled(mouse),
                EventType.MouseUp => PointerUpEvent.GetPooled(mouse),
                _ => PointerMoveEvent.GetPooled(mouse)
            };
            _root.panel.visualTree.SendEvent(pointer);
        }

        // The point at the height of the hull's middle that shows at this point of the screen.
        private Vector3 Under(Vector2 position)
        {
            var size = _root.panel.visualTree.layout.size;
            var ray = _camera.ViewportPointToRay(new Vector3(position.x / size.x, 1 - position.y / size.y));
            return Meet(ShipRoot.InverseTransformPoint(ray.origin), ShipRoot.InverseTransformDirection(ray.direction));
        }

        private static Vector3 Meet(Vector3 from, Vector3 forward)
        {
            return from + forward * ((0.26f - from.y) / forward.y);
        }

        private void AssertLookingAtTheArea(string moment)
        {
            var look = LookPoint();
            Assert.IsTrue(math.all(math.abs(new float3(look.x, 0, look.z)) <= ShipBlueprint.Reach + 1e-3f), $"{moment}: looks at {look}");
        }
    }
}
