using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        private static SalvageHudSystem FlightBridge =>
            Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();

        private static FlightLook MeetingView => Field<FlightCamera>(Object.FindAnyObjectByType<SalvageHud>(), "_flight").Look;

        [UnityTest]
        public IEnumerator TheMeetingClockMakesRoomForARefusalWhilePaused()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = FlightBridge;
            yield return PauseOnTheWay(bridge);
            SetSale(bridge.Selected);
            yield return TestClock.Trip(5, () => Shown(_root.Q("fleet-panel")));
            yield return ZoomOutToMeeting();
            var space = _root.Q("space");
            var map = _root.Q("map-clock");
            var refusal = _root.Q<PopUp>("refusal");
            var left = bridge.Trip.UntilMeeting;
            try
            {
                Assert.IsTrue(refusal.Show(MessageLevel.Error, "No", atOnce: true));
                refusal.Kept = true;
                yield return Within(5, () => Shown(refusal) && refusal.resolvedStyle.opacity == 1);
                var view = MeetingView;
                var distance = 0f;
                yield return Within(5, () =>
                {
                    var stopped = view.Distance == distance;
                    distance = view.Distance;
                    return stopped;
                });
                yield return Seconds(UiMotion.Long);
                // Put the real pop-up across the clock's seat, wherever this screen left it.
                var before = CheckSpaceClock(space, map).worldBound;
                Assert.IsFalse(before.Overlaps(refusal.worldBound));
                var shift = refusal.parent.WorldToLocal(before.center) - refusal.parent.WorldToLocal(refusal.worldBound.center);
                refusal.style.translate = new Translate(shift.x, shift.y);
                yield return LayoutSettles();
                Assert.IsTrue(refusal.worldBound.Contains(before.center));
                yield return Within(3, () => !CheckSpaceClock(space, map).worldBound.Overlaps(refusal.worldBound));
                var after = CheckSpaceClock(space, map);
                Assert.IsFalse(after.worldBound.Overlaps(refusal.worldBound));
                Assert.AreEqual(left, bridge.Trip.UntilMeeting);
                CheckSpaceTail(after);
            }
            finally
            {
                refusal.style.translate = StyleKeyword.Null;
                refusal.Kept = false;
                refusal.Leave(MessageEnd.Aside, true);
                bridge.RequestPause(false);
            }
        }

        [UnityTest]
        public IEnumerator InAPauseTheClockStandsUpAgainByItself()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = FlightBridge;
            yield return PauseOnTheWay(bridge);
            // The refusal hangs on this panel.
            SetSale(bridge.Selected);
            yield return TestClock.Trip(5, () => Shown(_root.Q("fleet-panel")));
            var view = MeetingView;
            view.Turn(Vector2.up * ((75 - view.Tilt) / ViewHands.DegreesPerPoint));
            yield return ZoomOutToMeeting();
            var space = _root.Q("space");
            var refusal = _root.Q<PopUp>("refusal");
            var marks = Field<SpaceMarks>(Field<FlightCamera>(Object.FindAnyObjectByType<SalvageHud>(), "_flight"), "_marks");
            var places = Field<LabelSeats>(marks, "_places");
            var seats = Field<LabelSeat[]>(marks, "_seats");
            try
            {
                Assert.IsTrue(refusal.Show(MessageLevel.Error, "No", atOnce: true));
                refusal.Kept = true;
                yield return Within(5, () => Shown(refusal) && refusal.resolvedStyle.opacity == 1);
                var distance = 0f;
                yield return Within(5, () =>
                {
                    var stopped = view.Distance == distance;
                    distance = view.Distance;
                    return stopped && !places.Moving;
                });
                var above = seats[1];
                Assert.AreEqual(above.Mark.X, above.Bead.X, 0.1f);
                Assert.Less(above.Bead.Y, above.Mark.Y, "Above its ring");
                var clock = CheckSpaceClock(space, _root.Q("map-clock")).worldBound.center;
                var shift = refusal.parent.WorldToLocal(clock) - refusal.parent.WorldToLocal(refusal.worldBound.center);

                // Only for a moment. Then nothing moves any more, and the clock still has to come back.
                refusal.style.translate = new Translate(shift.x, shift.y);
                yield return Within(3, () => !Upright() && !places.Moving);
                refusal.style.translate = StyleKeyword.Null;
                yield return LayoutSettles();
                Assert.IsFalse(Upright(), "It turns instead of jumping to its new place");
                yield return Within(3, Upright);

                bool Upright() => System.Numerics.Vector2.Distance(seats[1].Bead, above.Bead) < 1;
            }
            finally
            {
                refusal.style.translate = StyleKeyword.Null;
                refusal.Kept = false;
                refusal.Leave(MessageEnd.Aside, true);
                bridge.RequestPause(false);
            }
        }

        [UnityTest]
        public IEnumerator StillMeetingMarksRestUntilTheCameraOrTheTripMoves()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = FlightBridge;
            yield return PauseOnTheWay(bridge);
            var space = _root.Q("space");
            var tracks = _root.Q("tracks");
            var left = bridge.Trip.UntilMeeting;
            var budget = FacePictures.Budget;
            var paints = 0;
            var mapPaints = 0;
            var frames = 0;
            bridge.Updated += Frame;
            space.generateVisualContent += Paint;
            tracks.generateVisualContent += PaintMap;
            try
            {
                yield return ZoomOutToMeeting();
                yield return Within(5, () => paints > 0);
                yield return Rest();
                MeetingView.Turn(new Vector2(32, 0));
                yield return Within(5, () => paints > 0);
                Assert.AreEqual(left, bridge.Trip.UntilMeeting);
                yield return Rest();
                // Nothing moves, and still the ring gets a new picture, however long that takes.
                var ring = GameObject.Find("Rendezvous").GetComponent<MeshRenderer>();
                Assert.IsTrue(ring.enabled);
                FacePictures.Budget = 0;
                ClayFaces.AlbumOf(space).Watch(1, "another");
                Assert.IsFalse(ring.enabled);
                yield return Seconds(0.3f);
                Assert.IsFalse(ring.enabled);
                FacePictures.Budget = budget;
                yield return Within(5, () => ring.enabled);
                yield return Rest();
                bridge.RequestPause(false);
                yield return TestClock.Trip(5, () => bridge.Trip.UntilMeeting < left && paints > 0);
            }
            finally
            {
                space.generateVisualContent -= Paint;
                tracks.generateVisualContent -= PaintMap;
                FacePictures.Budget = budget;
                bridge.Updated -= Frame;
                bridge.RequestPause(false);
            }

            void Frame() => frames++;
            void Paint(MeshGenerationContext context) => paints++;
            void PaintMap(MeshGenerationContext context) => mapPaints++;

            IEnumerator Rest()
            {
                // Let the zoom and any real-time glide end. The HUD must still receive updates.
                var last = frames;
                yield return Within(5, () =>
                {
                    if (paints > 0 || mapPaints > 0)
                    {
                        last = frames;
                        paints = mapPaints = 0;
                    }
                    return frames - last >= 5;
                });
            }
        }

        [UnityTest]
        public IEnumerator BothMeetingClocksCountDownTogetherAtEverySpeed()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = FlightBridge;
            yield return PauseOnTheWay(bridge);
            yield return ZoomOutToMeeting();
            var map = _root.Q("map-clock");
            var space = _root.Q("space");
            AdvanceToMeeting(bridge, World.GetComponentData<OrbitTransfer>(bridge.Selected), 599.5);
            yield return TestClock.Trip(5, () => Figures(map) == "10:00");
            // A simulated second can take less real time than the drum turn after the jump.
            yield return Seconds(UiMotion.Long);
            var before = CheckSpaceTail(CheckSpaceClock(space, map));
            Assert.AreEqual(7, before.Padding, 1);
            var mapWidth = map.Q(className: "whole").layout.width;
            var previous = 600;
            try
            {
                foreach (var speed in GameDynamics.Speeds)
                {
                    bridge.RequestSpeed(speed);
                    var start = previous;
                    var frames = 0;
                    var carry = false;
                    yield return TestClock.Trip(5, () =>
                    {
                        if (bridge.Paused || bridge.Speed != speed)
                        {
                            return false;
                        }
                        carry |= CheckClockFrame(bridge, map, space, ref previous);
                        return ++frames >= 10 && previous < start;
                    }, 1f / 12);
                    Assert.AreEqual(speed == 1, carry, $"Minute carry at {speed}x");
                    if (speed == 1)
                    {
                        var clock = CheckSpaceClock(space, map);
                        var after = CheckSpaceTail(clock);
                        Assert.AreEqual(before.Width, after.Width, 1);
                        Assert.AreEqual(before.Padding + 8, after.Padding, 1);
                        Assert.AreEqual(8, clock.Q(className: "whole").layout.width, 1);
                        Assert.AreEqual(mapWidth, map.Q(className: "whole").layout.width);
                    }
                }
            }
            finally
            {
                bridge.RequestSpeed(1);
            }
        }

        [UnityTest]
        public IEnumerator LosingAStationWhilePausedClearsTheTripInBothViews()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = FlightBridge;
            yield return PauseOnTheWay(bridge);
            var ship = bridge.Selected;
            var anchor = World.GetComponentData<Collector>(ship).Target;
            var station = World.GetComponentData<GarbageSpawnControl>(anchor).Station;
            var orbit = World.GetComponentData<Orbiter>(anchor);
            var pocket = World.GetComponentData<GarbagePatch>(anchor).PocketOrbit(orbit);
            var trip = bridge.Trip;
            Assert.IsNotEmpty(bridge.Stations);
            Assert.Less(math.distance(trip.Target.Local, pocket.CalculateCurrentEllipticalPosition(default)), 0.0001f);
            Assert.Greater(math.distance(trip.Target.Local, orbit.CalculateCurrentEllipticalPosition(default)), 1);
            var current = GameObject.Find("Current orbit").GetComponent<LineRenderer>();
            var ring = GameObject.Find("Rendezvous").GetComponent<MeshRenderer>();
            var shipPath = GameObject.Find("Ship path").GetComponent<LineRenderer>();
            var targetPath = GameObject.Find("Target path").GetComponent<LineRenderer>();
            var left = trip.UntilMeeting;
            CheckPathLine(shipPath, trip.ShipPath);
            CheckPathLine(targetPath, trip.TargetPath);
            var space = _root.Q("space");
            yield return ZoomOutToMeeting();
            var properties = new MaterialPropertyBlock();
            var eye = Camera.main;
            yield return Within(5, RingAtFullSize);
            Vector3 meeting = trip.Meeting.Local;
            Assert.Less(Vector3.Distance(current.transform.TransformPoint(meeting), ring.transform.position), 0.02f);
            CheckLies();
            var size = Seen();
            var steep = eye.transform.eulerAngles.x;
            MeetingView.Turn(new Vector2(0, -60));
            yield return Seconds(1);
            Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(steep, eye.transform.eulerAngles.x)), 5, "Another view");
            Assert.AreEqual(size, Seen(), 0.001f, "As large from the side as from above");
            CheckLies();
            Assert.Less(Vector3.Distance(current.transform.TransformPoint(meeting), ring.transform.position), 0.02f);
            MeetingView.Turn(new Vector2(0, 60));
            yield return Seconds(1);

            float Seen() => ring.transform.lossyScale.x / ring.transform.localPosition.z;

            bool RingAtFullSize()
            {
                ring.GetPropertyBlock(properties);
                return ring.enabled && properties.GetFloat("_Opacity") == 1;
            }

            // In the plane of the orbit, or raised out of it just enough to stay open.
            void CheckLies()
            {
                var seen = Vector3.Dot(Vector3.up, (eye.transform.position - ring.transform.position).normalized);
                var open = Vector3.Dot(ring.transform.up, (eye.transform.position - ring.transform.position).normalized);
                Assert.AreEqual(Mathf.Max(Mathf.Abs(seen), MeetingRing.Least), open, 0.002f);
                Assert.IsTrue(Mathf.Abs(seen) < MeetingRing.Least || Mathf.Abs(ring.transform.up.y) > 0.999f, "Flat");
            }

            CheckSpaceClock(space, _root.Q("map-clock"));
            var face = space.Query<FloatingLabel>(className: "shown").First();
            yield return Within(5, () => face.resolvedStyle.scale.value.y == 1);
            Assert.AreEqual(left, trip.UntilMeeting);
            var note = _root.Q<PopUp>("orbit-note");
            Tap(_root.Q("map-clock").worldBound.center);
            yield return Within(3, () => note.Shown && note.resolvedStyle.opacity == 1);
            World.SetEnabled(station, false);
            try
            {
                yield return TestClock.Trip(5, () => trip.Phase == TripPhase.Lost && !Shown(_root.Q("map-clock")));
                Assert.IsFalse(note.Running);
                Assert.IsTrue(current.enabled);
                Assert.IsFalse(ring.enabled || shipPath.enabled || targetPath.enabled || Shown(_root.Q("map-burn")));
                current.GetPropertyBlock(properties);
                Assert.AreEqual(1, properties.GetFloat("_Strength"));
                Assert.AreEqual(left, World.GetComponentData<OrbitTransfer>(ship).UntilArrival);
                foreach (var label in space.Query<FloatingLabel>().ToList())
                {
                    Assert.IsFalse(label.ClassListContains("shown"));
                }
                // There is no longer a point to lead to, so the complete label leaves with it.
                yield return Within(3, () => face.resolvedStyle.visibility == Visibility.Hidden);
            }
            finally
            {
                World.SetEnabled(station, true);
                bridge.RequestPause(false);
            }
            yield return TestClock.Trip(5, () => trip.Approaching && ring.enabled && Shown(_root.Q("map-clock")));
            Assert.IsTrue(targetPath.enabled && shipPath.enabled);
        }

        [UnityTest]
        public IEnumerator OneClockIsSeenInEveryFrameWhileItJoinsAndLeavesTheTarget()
        {
            const float from = 300;
            const float until = 6;
            const int frames = 150;
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = FlightBridge;
            yield return PauseOnTheWay(bridge);
            var marks = Field<SpaceMarks>(Field<FlightCamera>(Object.FindAnyObjectByType<SalvageHud>(), "_flight"), "_marks");
            var seats = Field<LabelSeat[]>(marks, "_seats");
            var presence = Field<LabelPresence[]>(marks, "_presence");
            var ship = bridge.Selected;
            var anchor = World.GetComponentData<Collector>(ship).Target;
            try
            {
                yield return ZoomOutToMeeting();
                AdvanceToMeeting(bridge, World.GetComponentData<OrbitTransfer>(ship), from);
                var start = (World.GetComponentData<Orbiter>(ship), World.GetComponentData<Orbiter>(anchor), World.GetComponentData<OrbitTransfer>(ship));
                yield return Within(3, () => seats[1].IsClock && presence[1].Amount == 1 && presence[0].Amount == 1);
                Assert.IsFalse(seats[0].IsClock, "At first it has a label of its own");
                for (var i = 1; i <= frames; i++)
                {
                    AdvanceToMeeting(bridge, World.GetComponentData<OrbitTransfer>(ship), Mathf.Lerp(from, until, (float)i / frames));
                    yield return null;
                    CheckOneClock($"frame {i}");
                }
                Assert.IsTrue(seats[0].IsClock, "It has joined the target");
                World.SetComponentData(ship, start.Item1);
                World.SetComponentData(anchor, start.Item2);
                World.SetComponentData(ship, start.Item3);
                for (var i = 0; i < 20; i++)
                {
                    yield return null;
                    CheckOneClock($"frame {i} of the way back");
                }
                Assert.IsFalse(seats[0].IsClock, "It has left the target");
            }
            finally
            {
                bridge.RequestPause(false);
            }

            void CheckOneClock(string when)
            {
                var clocks = 0;
                for (var key = 0; key < seats.Length; key++)
                {
                    if (seats[key].IsClock && presence[key].Amount > 0)
                    {
                        clocks++;
                        Assert.AreEqual(1, presence[key].Amount, $"All of it, {when}");
                    }
                }
                Assert.AreEqual(1, clocks, when);
            }
        }

        [UnityTest]
        public IEnumerator TheLineOfALabelBeginsWhereItsTipEnds()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit(false);
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var label = _root.Q("space").Q<FloatingLabel>();
            var board = new VisualElement { pickingMode = PickingMode.Ignore };
            var far = 15f;
            try
            {
                yield return UseFlightScreen(("Pixel 9 Pro", 2142, 960, 371, 0, 100), GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement);
                var colors = OrbitColors.Read(_root.customStyle);
                board.style.position = Position.Absolute;
                board.style.left = board.style.top = 150;
                board.style.width = 40;
                board.style.height = 60;
                board.style.backgroundColor = Color.black;
                board.generateVisualContent += Draw;
                _root.Add(board);
                for (; far < 24; far += 0.5f)
                {
                    board.MarkDirtyRepaint();
                    yield return LayoutSettles();
                    var seen = Pixels(board);
                    var point = seen.GetLength(1) / 60f;
                    for (var y = 12 * point; y < (9 + far) * point; y++)
                    {
                        Assert.Greater(Light(y), 100, $"To a mark {far} away there is a gap at {y / point - 10:F1}");
                    }
                    Assert.Less(Light((10 + far + LabelPointerInk.DotRadius + 2.5f) * point), 40, $"It ends with the rim of its dot, {far} away");

                    int Light(float y)
                    {
                        var pixel = seen[seen.GetLength(0) / 2, (int)y];
                        return Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b));
                    }
                }

                void Draw(MeshGenerationContext context) =>
                    label.Point(context.painter2D, new Vector2(20, 10), new Vector2(20, 10 + far), colors);
            }
            finally
            {
                board.RemoveFromHierarchy();
                LeaveFlightScreen(settings, null);
            }
        }

        [UnityTest]
        public IEnumerator TheLineOfALabelClosesOnARoundDotWithoutASeam()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit(false);
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var label = _root.Q("space").Q<FloatingLabel>();
            var board = new VisualElement { pickingMode = PickingMode.Ignore };
            const float mark = 45;
            var (opacity, dot) = (1f, 1f);
            try
            {
                yield return UseFlightScreen(("Pixel 9 Pro", 2142, 960, 371, 0, 100), GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement);
                var colors = OrbitColors.Read(_root.customStyle);
                board.style.position = Position.Absolute;
                board.style.left = board.style.top = 150;
                board.style.width = 40;
                board.style.height = 60;
                board.style.backgroundColor = Color.black;
                board.generateVisualContent += Draw;
                _root.Add(board);
                yield return LayoutSettles();
                var seen = Pixels(board);
                var point = seen.GetLength(1) / 60f;
                var line = Width(mark - 6);
                var widest = Width(mark);
                Assert.AreEqual(2 * LabelPointerInk.DotRadius, widest, 1.1f / point);
                Assert.Greater(widest, 1.8f * line, "Clearly a dot");
                Assert.Less(Width(mark + 1.2f), 0.9f * widest, "Round on its far side");
                Assert.Less(Width(mark - 1.4f), 0.9f * widest, "And towards the line");

                // Half faded, line and dot have the same light, and so have their rims on a light ground.
                opacity = 0.5f;
                yield return Again();
                Assert.AreEqual(Light(0, mark - 6), Light(0, mark), 6);
                Assert.AreEqual(Light(0, mark - 2), Light(0, mark), 6);
                board.style.backgroundColor = Color.white;
                yield return Again();
                Assert.Less(Light(1.5f, mark - 6), 200, "The rim of the line");
                Assert.AreEqual(Light(1.5f, mark - 6), Light(2.4f, mark), 8);

                // At a mark that is a dot itself, nothing is wider than the line, and its end is round.
                (opacity, dot) = (1, 0);
                board.style.backgroundColor = Color.black;
                yield return Again();
                Assert.AreEqual(line, Width(mark - 0.6f), 1.1f / point);
                Assert.Greater(Light(0, mark + 0.2f), 100, "It reaches a little into the mark");
                Assert.Zero(Width(mark + 1.1f));
                board.style.backgroundColor = Color.white;
                yield return Again();
                Assert.Less(Light(1.9f, mark - 3), 100, "The rim of the line");
                Assert.Greater(Light(2, mark), 200, "The rim has no corners");
                Assert.Greater(Light(0, mark + 1.1f), 200, "And reaches no farther than the line");

                IEnumerator Again()
                {
                    board.MarkDirtyRepaint();
                    yield return LayoutSettles();
                    seen = Pixels(board);
                }

                int Light(float x, float y)
                {
                    var pixel = seen[(int)((20 + x) * point), (int)(y * point)];
                    return Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b));
                }

                float Width(float y)
                {
                    var sum = 0f;
                    for (var x = 0; x < seen.GetLength(0); x++)
                    {
                        var pixel = seen[x, (int)(y * point)];
                        sum += Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b)) > 100 ? 1 : 0;
                    }
                    return sum / point;
                }

                void Draw(MeshGenerationContext context) =>
                    label.Point(context.painter2D, new Vector2(20, 10), new Vector2(20, mark), colors, opacity: opacity, dot: dot);
            }
            finally
            {
                board.RemoveFromHierarchy();
                LeaveFlightScreen(settings, null);
            }
        }

        private IEnumerator PauseOnTheWay(SalvageHudSystem bridge)
        {
            yield return TestClock.Trip(60, () => bridge.Can(OrderAction.Collect));
            Assert.IsTrue(bridge.Request(OrderAction.Collect));
            yield return TestClock.Trip(10, () => bridge.Trip.Approaching);
            bridge.RequestPause(true);
            yield return TestClock.Trip(5, () => bridge.Paused && Shown(_root.Q("map-clock")));
        }

        private static IEnumerator ZoomOutToMeeting()
        {
            var view = MeetingView;
            view.Zoom(10);
            yield return TestClock.Trip(5, () => view.Distance > 120);
            yield return LayoutSettles();
        }

        private static bool CheckClockFrame(SalvageHudSystem bridge, VisualElement map, VisualElement space, ref int previous)
        {
            var seconds = (int)math.ceil(bridge.Trip.UntilMeeting);
            Assert.Greater(seconds, 0);
            Assert.LessOrEqual(seconds, previous);
            previous = seconds;
            Assert.AreEqual($"{seconds / 60}:{seconds % 60:00}", Figures(map));
            CheckSpaceClock(space, map);
            if (bridge.Speed > 1)
            {
                Assert.IsFalse(Rolling(map), $"Rolling at {bridge.Speed}x");
            }
            if (seconds != 599 || !Rolling(map))
            {
                return false;
            }
            CollectionAssert.AreEquivalent(new[] { "10", "00" }, Outgoing(map));
            return true;
        }

        private static (float Width, float Padding) CheckSpaceTail(FloatingLabel label)
        {
            var tail = label.Q(className: "tail");
            Assert.IsNotNull(tail);
            Assert.IsNull(ClayFaces.Colour(label));
            Assert.AreEqual(PaletteTests.Named("panel"), (Color32)ClayFaces.Colour(tail).Value);
            var bead = label.Query<OrbitBead>().Where(item => item.Sign == LabelSign.Timer).First().layout;
            var left = label.ClassListContains("leans-left");
            Assert.AreEqual(21, bead.height, 1);
            Assert.AreEqual(18, tail.layout.height, 1);
            Assert.AreEqual(bead.center.x, left ? tail.layout.xMax : tail.layout.xMin, 1);
            Assert.AreEqual(bead.center.y, tail.layout.center.y, 1);
            var digits = label.Q(className: "whole").layout;
            var fraction = label.Q(className: "fraction").layout;
            Assert.AreEqual(4, left ? bead.xMin - fraction.xMax : digits.xMin - bead.xMax, 1);
            CheckSeparator(label);
            return (tail.layout.width, left ? digits.xMin - tail.layout.xMin : tail.layout.xMax - fraction.xMax);
        }

        private static FloatingLabel CheckSpaceClock(VisualElement space, VisualElement mapClock)
        {
            FloatingLabel clock = null;
            var targets = 0;
            foreach (var label in space.Query<FloatingLabel>(className: "shown").ToList())
            {
                Assert.AreEqual(PickingMode.Ignore, label.pickingMode);
                foreach (var bead in label.Query<OrbitBead>().ToList())
                {
                    if (!Shown(bead))
                    {
                        continue;
                    }
                    if (bead.Sign == LabelSign.Timer)
                    {
                        Assert.AreEqual(Figures(mapClock), Figures(label));
                        CollectionAssert.AreEquivalent(Outgoing(mapClock), Outgoing(label));
                        Assert.IsNull(clock, "Two meeting clocks in space");
                        clock = label;
                    }
                    if (bead.Sign == mapClock.Q<OrbitBead>(className: "prefix").Sign)
                    {
                        targets++;
                    }
                }
            }
            Assert.AreEqual(1, targets);
            Assert.IsNotNull(clock);
            return clock;
        }

        private static void AdvanceToMeeting(SalvageHudSystem bridge, OrbitTransfer flight, double remaining)
        {
            var ship = bridge.Selected;
            var anchor = World.GetComponentData<Collector>(ship).Target;
            var orbit = World.GetComponentData<Orbiter>(ship);
            var target = World.GetComponentData<Orbiter>(anchor);
            var mass = World.GetComponentData<Orbitable>(World.GetComponentData<OrbiterPoint>(ship).Body).Mass;
            var delta = flight.UntilArrival - remaining;
            target.UpdateAngle(default, mass, delta);
            flight.Advance(ref orbit, mass, delta);
            World.SetComponentData(anchor, target);
            World.SetComponentData(ship, orbit);
            World.SetComponentData(ship, flight);
        }

        private static void CheckPathLine(LineRenderer line, TripPath path)
        {
            Assert.IsTrue(line.enabled);
            Assert.IsFalse(line.loop);
            Assert.AreEqual(path.Count, line.positionCount);
            Assert.AreEqual((Vector3)path[0].Local, line.GetPosition(0));
            Assert.AreEqual((Vector3)path[path.LiveIndex].Local, line.GetPosition(path.LiveIndex));
        }
    }
}
