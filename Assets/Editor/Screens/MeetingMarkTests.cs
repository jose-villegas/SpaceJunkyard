using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.Tools.Camera;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;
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
            var flight = World.GetComponentData<OrbitTransfer>(bridge.Selected);
            AdvanceToMeeting(bridge, flight, 599.5 + flight.UntilArrival - flight.BurnWindows().z);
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
                yield return Within(1, () => !ring.enabled);
                Assert.IsFalse( shipPath.enabled || targetPath.enabled || Shown(_root.Q("map-burn")));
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
            // Later the second ring opens, and the clock becomes its flame.
            const float until = 25;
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

        // As painted, against the place in space through the camera that draws this very frame.
        [UnityTest]
        public IEnumerator EveryLineEndsOnItsPlaceInEveryDrawnFrame()
        {
            const float within = 0.5f;
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = FlightBridge;
            yield return PauseOnTheWay(bridge);
            yield return UsePhone();
            var marks = Field<SpaceMarks>(Field<FlightCamera>(Object.FindAnyObjectByType<SalvageHud>(), "_flight"), "_marks");
            var seats = Field<LabelSeat[]>(marks, "_seats");
            var presence = Field<LabelPresence[]>(marks, "_presence");
            var space = _root.Q("space");
            var ship = bridge.Selected;
            var planetEntity = World.GetComponentData<OrbiterPoint>(ship).Body;
            var (first, second) = (Field<MeetingRing>(marks, "_first"), Field<MeetingRing>(marks, "_second"));
            var burns = Field<SpaceMarks.BurnLabel[]>(marks, "_burns");
            var steps = new MarkSteps(space, takeCamera: false);
            var tracker = Camera.main.GetComponentInParent<CameraTracker>();
            var ends = new (Vector2 Mark, Vector2 End, bool OnPlace, float Aboard, float Presence, float Ink, float Clearance, bool Line)[seats.Length];
            // For each burn on its own, by the key of its label.
            var (waiting, there) = (new int[3], new int[3]);
            string wrong = null;
            var measured = 0;
            space.generateVisualContent += Paint;
            RenderPipelineManager.beginCameraRendering += Measure;
            try
            {
                // The camera follows the real tracker while we turn it. Check the marks against the view it actually draws.
                bridge.RequestSpeed(1);
                for (var i = 0; i < 30; i++)
                {
                    MeetingView.Turn(Vector2.right * (0.7f / ViewHands.DegreesPerPoint));
                    yield return null;
                }
                Assert.IsNull(wrong, "With the live tracker");
                Assert.Greater(measured, 0, "The live camera drew a label");

                bridge.RequestPause(true);
                steps.TakeCamera();
                tracker.enabled = false;
                System.Array.Clear(waiting, 0, waiting.Length);
                System.Array.Clear(there, 0, there.Length);
                System.Array.Clear(ends, 0, ends.Length);
                steps.Speed(20);
                yield return Fly(steps.Burn(arriving: false).Ignition);
                yield return Fly(steps.Burn(arriving: true).Ignition);
                Assert.IsNull(wrong);
                foreach (var key in new[] { 1, 2 })
                {
                    Assert.Greater(waiting[key], 3, $"Label {key} at its ring");
                    Assert.Greater(there[key], 3, $"Label {key} at the ship");
                }
            }
            finally
            {
                space.generateVisualContent -= Paint;
                RenderPipelineManager.beginCameraRendering -= Measure;
                if (!tracker.enabled)
                {
                    steps.GiveCameraBack();
                }
                tracker.enabled = true;
                bridge.RequestSpeed(1);
            }

            IEnumerator Fly(double ignition)
            {
                // Both the orbit samples and the gliding label take the same steps on every machine. Render each step.
                for (var i = 0; i < 90; i++)
                {
                    steps.Go(ignition - 10 + i / 3d);
                    steps.Step(World.GetComponentData<LocalToWorld>(planetEntity).Position);
                    yield return null;
                }
            }

            void Paint(MeshGenerationContext context)
            {
                for (var key = 0; key < ends.Length; key++)
                {
                    var seat = seats[key];
                    var end = seat.LineEnd(false, 1, out _);
                    ends[key] = (new Vector2(seat.Mark.X, seat.Mark.Y), new Vector2(end.X, end.Y),
                        seat.LettersShare == 0 && seat.Stop == 0, burns[key].Aboard, presence[key].Amount,
                        seat.Arrow ? 0 : presence[key].Amount * seat.Opacity, Field<float>(marks, "_clearance"), end != seat.Bead);
                }
            }

            void Measure(ScriptableRenderContext context, Camera eye)
            {
                var trip = bridge.Trip;
                if (eye != Camera.main || !trip.Active)
                {
                    return;
                }
                var planet = World.GetComponentData<LocalToWorld>(planetEntity).Position;
                var (pe, ap) = MapApsis.Ends(bridge.Exposure.Path);
                Check(0, trip.Target.Local);
                CheckBurn(1, second, trip.Meeting.Local, trip.MeetingSeconds > 0);
                CheckBurn(2, first, trip.Departure, trip.UntilBurn > 0);
                Check(3, new float3(pe.x, 0, -pe.y));
                Check(4, new float3(ap.x, 0, -ap.y));

                // At its ring, on the way over, or at the ship.
                void CheckBurn(int key, MeetingRing ring, float3 place, bool waits)
                {
                    var aboard = ends[key].Aboard;
                    if (aboard > 0 || waits)
                    {
                        Check(key, waits ? place : math.lerp(ring.Place, trip.Ship.Local, Mathf.SmoothStep(0, 1, aboard)));
                    }
                }

                void Check(int key, float3 local)
                {
                    var (mark, end, onPlace, aboard, shown, ink, clearance, line) = ends[key];
                    if (ink <= 0)
                    {
                        return;
                    }
                    var view = eye.WorldToViewportPoint(planet + local);
                    if (view.z <= 0)
                    {
                        // After a jump in time a label can fade whose place is behind the camera now.
                        return;
                    }
                    measured++;
                    var place = space.WorldToLocal(new Vector2(view.x, 1 - view.y) * space.panel.visualTree.layout.size);
                    // The target's line ends at its corners, that of Pe and Ap at the edge of their dot, and so does one with their letters.
                    // That of a flame ends at the edge of its open ring, and then of the ship.
                    var burn = key is 1 or 2;
                    var named = burn && onPlace;
                    var off = Vector2.Distance(named ? end : mark, place);
                    if (off > within)
                    {
                        wrong ??= $"Label {key} is {off:F1} points off, {trip.Phase}, shown {shown:F2}, {trip.UntilBurn:F1} s before the burn, {trip.ToCutoff:F1} s to its end";
                    }
                    if (burn)
                    {
                        waiting[key] += aboard == 0 ? 1 : 0;
                        there[key] += aboard == 1 ? 1 : 0;
                        if (aboard == 1 && line && Vector2.Distance(end, place) < clearance - within)
                        {
                            wrong ??= $"The line of label {key} ends {Vector2.Distance(end, place):F1} points from the ship, not {clearance:F1}, {trip.Phase}, shown {shown:F2}";
                        }
                    }
                }
            }
        }

        // Until the test is over, however it ends.
        private IEnumerator UsePhone()
        {
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            _leavePhone = () => LeaveFlightScreen(settings, saved);
            yield return UseFlightScreen(("Pixel 9 Pro", 2142, 960, 371, 66, 100), resources);
        }

        // The engines can be off again before the label has got there.
        [UnityTest]
        public IEnumerator TheLabelOfABurnReachesTheShipAt120x([Values] bool arriving)
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            yield return PauseOnTheWay(FlightBridge);
            yield return UsePhone();
            var steps = new MarkSteps(_root.Q("space"));
            var key = arriving ? 1 : 2;
            var (ignition, cutoff) = steps.Burn(arriving);
            steps.Speed(120);
            steps.Go(ignition - 20);
            steps.Rest(1);
            Assert.AreEqual((1f, 0f), (steps.Shown(key), steps.Burns[key].Aboard));
            var ring = arriving ? steps.Trip.Meeting.Local : steps.Trip.Departure;
            var (late, there, gone, last) = (0, 0, 0, 0f);
            for (var at = ignition - 18; at < cutoff + 80; at += 2)
            {
                steps.Go(at);
                steps.Step();
                if (steps.Shown(key) == 0)
                {
                    continue;
                }
                var aboard = steps.Burns[key].Aboard;
                Assert.GreaterOrEqual(aboard, last, "Never back");
                last = aboard;
                var ship = steps.Seen(steps.Trip.Ship.Local);
                var place = steps.Seen(math.lerp(ring, steps.Trip.Ship.Local, Mathf.SmoothStep(0, 1, aboard)));
                Assert.Less(Vector2.Distance(steps.Mark(key), place), 0.5f, $"{at - ignition} s after ignition");
                late += at > cutoff && aboard < 1 ? 1 : 0;
                if (aboard == 1)
                {
                    there++;
                    gone += steps.Shown(key) < 1 ? 1 : 0;
                    var off = Vector2.Distance(steps.End(key), ship);
                    Assert.Greater(off, steps.Hull() - 0.5f, "The line ends before the ship");
                    if (!arriving)
                    {
                        Assert.Less(off, steps.Hull() + 0.5f, "And at its edge");
                    }
                }
            }
            Assert.Greater(late, 3, "The burn was over on the way");
            Assert.Greater(there, 3);
            Assert.Greater(gone, 3, "It fades at the ship");
            Assert.AreEqual((0f, 1f), (steps.Shown(key), last));
        }

        [UnityTest]
        public IEnumerator ARingGoesAtTheMiddleOfItsBurn([Values] bool arriving)
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            yield return PauseOnTheWay(FlightBridge);
            var steps = new MarkSteps(_root.Q("space"));
            var (ring, stage) = arriving ? (steps.Second, FlightStage.Arrival) : (steps.First, FlightStage.Departure);
            var (ignition, cutoff) = steps.Burn(arriving);
            var middle = (ignition + cutoff) / 2;
            Open();
            steps.Go(middle - 0.1);
            steps.Step();
            Assert.AreEqual((stage, 0f, 1f), (steps.Bridge.Flight.Stage, Leaving(), ring.Opened));
            steps.Go(middle + 0.1);
            steps.Step();
            Assert.AreEqual(stage, steps.Bridge.Flight.Stage);
            Assert.Greater(Leaving(), 0);
            steps.Rest(1);
            Assert.AreEqual((stage, false), (steps.Bridge.Flight.Stage, ring.Visible));

            // A step over all of the burn.
            Open();
            steps.Go(cutoff + 10);
            steps.Step();
            Assert.AreEqual(arriving ? FlightStage.Orbit : FlightStage.Coast, steps.Bridge.Flight.Stage);
            Assert.Greater(Leaving(), 0);
            steps.Rest(1);
            Assert.IsFalse(ring.Visible);

            // No trip any more. It closes, and does not go as if the ship had come.
            Open();
            steps.Cancel();
            for (var i = 0; i < 60; i++)
            {
                steps.Step();
                Assert.Zero(Leaving());
            }
            Assert.AreEqual((FlightStage.Orbit, false), (steps.Bridge.Flight.Stage, ring.Visible));

            float Leaving() => Field<float>(ring, "_leaving");

            void Open()
            {
                steps.Go(ignition - 1);
                // The time stands still, so it gets slower towards the end.
                steps.Rest(MeetingRing.OpenSeconds + 0.5f);
                Assert.AreEqual((1f, 0f), (ring.Opened, Leaving()));
                Assert.IsFalse(steps.First.Opening && steps.Second.Opening, "Never both");
            }
        }

        [UnityTest]
        public IEnumerator TheLabelsOfAnotherWayStandAtItsRingsAtOnce()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit(false);
            yield return UsePhone();
            var steps = new MarkSteps(_root.Q("space"));
            using var query = World.CreateEntityQuery(typeof(GarbageSpawnControl), typeof(StationId));
            using var stations = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            var moved = new int[3];
            var old = new float3?[3];
            for (var i = 0; i < 2 * stations.Length; i++)
            {
                // Its ring lies above the planet then, in the middle of the screen, where no panel is.
                var key = 1 + i / stations.Length;
                float3 Place() => key == 1 ? steps.Trip.Meeting.Local : steps.Trip.Departure;
                steps.Bridge.ShowWay(OrderAction.Refuel, stations[i % stations.Length]);
                steps.StepFromAfar(Place);
                if (!steps.Trip.Approaching)
                {
                    continue;
                }
                if (steps.Shown(key) > 0)
                {
                    var place = steps.Seen(Place());
                    Assert.Less(Vector2.Distance(steps.Mark(key), place), 0.5f, $"Label {key} of way {i}");
                    moved[key] += old[key] is { } before && Vector2.Distance(place, steps.Seen(before)) > 24 ? 1 : 0;
                }
                old[key] = Place();
                for (var frame = 0; frame < 60; frame++)
                {
                    steps.StepFromAfar(Place);
                }
            }
            Assert.Greater(Mathf.Min(moved[1], moved[2]), 0, $"Had another place before: {moved[1]} and {moved[2]} of {stations.Length}");
        }

        [UnityTest]
        public IEnumerator TheLabelOfAnotherShipThatBurnsIsAtThatShipAtOnce()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            yield return PauseOnTheWay(FlightBridge);
            yield return UsePhone();
            var steps = new MarkSteps(_root.Q("space"));
            var ship = steps.Bridge.Selected;
            steps.Go(steps.Burn(false).Ignition + 1);
            var other = World.Instantiate(ship);
            var anchor = World.GetComponentData<Collector>(ship).Target;
            var orbit = new Orbiter(World.GetComponentData<Orbiter>(ship).Radius, 1);
            World.SetComponentData(ship, orbit);
            World.SetComponentData(ship, OrbitTransfer.Plan(orbit, World.GetComponentData<GarbagePatch>(anchor).PocketOrbit(World.GetComponentData<Orbiter>(anchor)),
                World.GetComponentData<Orbitable>(World.GetComponentData<OrbiterPoint>(ship).Body).Mass, preparation: 60));
            for (var frame = 0; frame < 60; frame++)
            {
                steps.StepFromAfar(() => steps.Trip.Departure);
            }
            Assert.Greater(steps.Trip.UntilBurn, 0);
            Assert.AreEqual((1f, 0f), (steps.Shown(2), steps.Burns[2].Aboard));
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            steps.StepFromAfar(() => steps.Trip.Ship.Local);
            Assert.AreEqual((other, FlightStage.Departure), (steps.Bridge.Selected, steps.Trip.Burn));
            Assert.AreEqual((1f, 1f), (steps.Shown(2), steps.Burns[2].Aboard));
            Assert.Less(Vector2.Distance(steps.Mark(2), steps.Seen(steps.Trip.Ship.Local)), 0.5f);
        }

        // Between two frames of the game: no clock runs, and nothing else moves the ship, the camera or the marks.
        private sealed class MarkSteps
        {
            private const float Frame = 1f / 60;
            private readonly SpaceMarks _marks;
            private readonly LabelSeat[] _seats;
            private readonly LabelPresence[] _presence;
            private readonly VisualElement _space;
            private readonly Camera _camera = Camera.main;
            private readonly Unity.Entities.Entity _ship, _target;
            private readonly OrbitTransfer _plan;
            private readonly Orbiter _from, _to;
            private readonly System.Action _updateCamera;
            private Vector3 _center;

            internal MarkSteps(VisualElement space, bool takeCamera = true)
            {
                _space = space;
                var flight = Field<FlightCamera>(Object.FindAnyObjectByType<SalvageHud>(), "_flight");
                _updateCamera = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), flight, "Update");
                if (takeCamera)
                {
                    TakeCamera();
                }
                _marks = Field<SpaceMarks>(flight, "_marks");
                _seats = Field<LabelSeat[]>(_marks, "_seats");
                _presence = Field<LabelPresence[]>(_marks, "_presence");
                Burns = Field<SpaceMarks.BurnLabel[]>(_marks, "_burns");
                (First, Second) = (Field<MeetingRing>(_marks, "_first"), Field<MeetingRing>(_marks, "_second"));
                _ship = Bridge.Selected;
                _target = World.GetComponentData<Collector>(_ship).Target;
                _plan = World.GetComponentData<OrbitTransfer>(_ship);
                _from = World.GetComponentData<Orbiter>(_ship);
                _to = World.HasComponent<Orbiter>(_target) ? World.GetComponentData<Orbiter>(_target) : default;
            }

            internal SalvageHudSystem Bridge { get; } = FlightBridge;
            internal TripPrediction Trip => Bridge.Trip;
            internal MeetingRing First { get; }
            internal MeetingRing Second { get; }
            internal SpaceMarks.BurnLabel[] Burns { get; }

            internal void TakeCamera() => Bridge.Updated -= _updateCamera;

            internal void GiveCameraBack() => Bridge.Updated += _updateCamera;

            internal (double Ignition, double Cutoff) Burn(bool arriving)
            {
                var windows = _plan.BurnWindows();
                return arriving ? (windows.z, windows.w) : (windows.x, windows.y);
            }

            internal void Speed(int speed)
            {
                ref var clock = ref Clock(World).ValueRW;
                clock.RequestedSpeed = speed;
                clock.Tick(0);
            }

            // So many seconds into the trip.
            internal void Go(double seconds)
            {
                World.SetComponentData(_ship, _from);
                World.SetComponentData(_target, _to);
                AdvanceToMeeting(Bridge, _plan, _plan.UntilArrival - seconds);
            }

            internal void Cancel() => World.SetComponentData(_ship, _plan.StopWaiting());

            internal void Rest(float seconds)
            {
                for (var time = Frame / 2; time < seconds; time += Frame)
                {
                    Step();
                }
            }

            // From straight above the ship, which flies up the screen.
            internal void Step(float3? planet = null)
            {
                Bridge.Update();
                float3 ship = -Bridge.PlanetFromShip;
                Project(ship, 15, new float3(ship.z, 0, -ship.x));
                if (planet is { } origin)
                {
                    _camera.transform.position = (Vector3)origin - _center;
                }
            }

            // All orbits, with this way from the planet up the screen.
            internal void StepFromAfar(System.Func<float3> up)
            {
                Bridge.Update();
                var way = up();
                Project(default, 110 / Mathf.Tan(0.5f * Mathf.Deg2Rad * _camera.fieldOfView), math.lengthsq(way) > 0 ? way : new float3(0, 0, 1));
            }

            private void Project(float3 over, float height, float3 up)
            {
                _camera.transform.rotation = Quaternion.LookRotation(Vector3.down, up);
                _center = -((Vector3)over + height * Vector3.up);
                _marks.Project(_center, Frame);
            }

            internal Vector2 Seen(float3 local)
            {
                var view = _camera.WorldToViewportPoint(_camera.transform.position + _center + (Vector3)local);
                return _space.WorldToLocal(new Vector2(view.x, 1 - view.y) * _space.panel.visualTree.layout.size);
            }

            // Where the outline of the ball around the ship is seen, from its middle.
            internal float Hull()
            {
                float3 ship = Trip.Ship.Local;
                var (eye, radius) = ((float3)(-_center) - ship, Bridge.ShipRadius);
                var share = radius * radius / math.lengthsq(eye);
                return Vector2.Distance(Seen(ship), Seen(ship + share * eye + radius * math.sqrt(1 - share) * (float3)_camera.transform.right));
            }

            internal float Shown(int key) => _presence[key].Amount * _seats[key].Opacity;

            internal Vector2 Mark(int key) => new(_seats[key].Mark.X, _seats[key].Mark.Y);

            internal Vector2 End(int key)
            {
                var end = _seats[key].LineEnd(false, 1, out _);
                return new Vector2(end.X, end.Y);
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
            var seconds = bridge.Trip.MeetingSeconds;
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
