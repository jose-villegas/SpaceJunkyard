using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        // Along the roll of a corner, in points of its picture from the middle of the mark: one arm, the bend, the other arm.
        private static readonly Vector2[] AlongACorner =
        {
            new(7, 14), new(8, 13.9f), new(10, 13.2f), new(12.1f, 12.1f), new(13.2f, 10), new(13.9f, 8), new(14, 7)
        };

        [UnityTest]
        public IEnumerator WhatIsInFrontCoversTheTargetCornersPixelByPixel()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var bridge = FlightBridge;
            yield return PauseOnTheWay(bridge);
            var marks = Field<SpaceMarks>(Field<FlightCamera>(Object.FindAnyObjectByType<SalvageHud>(), "_flight"), "_marks");
            var places = Field<LabelSeats>(marks, "_places");
            var black = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.black };
            var solid = GameObject.CreatePrimitive(PrimitiveType.Quad);
            solid.GetComponent<MeshRenderer>().sharedMaterial = black;
            solid.SetActive(false);
            var look = MeetingView;
            try
            {
                yield return UseFlightScreen(("Pixel 9 Pro", 2142, 960, 371, 0, 100), GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement);
                SpaceJunkyardTests.Submit(_root.Q<Button>("orbit-toggle"));
                look.Turn(Vector2.up * ((75 - look.Tilt) / ViewHands.DegreesPerPoint));
                yield return ZoomOutToMeeting();
                yield return Within(5, () => Field<bool>(marks, "_visible") && !places.Moving);
                yield return Seconds(1);
                var usual = CornerLight(marks);
                foreach (var corner in usual)
                {
                    Assert.Greater(Mathf.Min(corner), 120, "Clay all along each corner");
                }

                // Its edge runs through both corners at the right.
                var target = Field<Vector3[]>(marks, "_points")[0];
                var half = 9.5f * Field<float>(marks, "_radius") / 14;
                Cover(target.z / 2);
                yield return null;
                yield return null;
                var covered = CornerLight(marks);
                for (var i = 0; i < 4; i++)
                {
                    for (var j = 0; j < AlongACorner.Length; j++)
                    {
                        var hidden = i % 2 == 0 && AlongACorner[j].x > 9.5f;
                        if (hidden)
                        {
                            Assert.Less(covered[i][j], 0.6f * usual[i][j], $"Dark behind it: corner {i} at {AlongACorner[j]}");
                            Assert.Greater(covered[i][j], 20, $"But there: corner {i} at {AlongACorner[j]}");
                        }
                        else
                        {
                            Assert.AreEqual(usual[i][j], covered[i][j], 12, $"As ever beside it: corner {i} at {AlongACorner[j]}");
                        }
                    }
                }

                // As near as the nearest piece of its debris.
                var anchor = World.GetComponentData<Collector>(bridge.Selected).Target;
                Cover(target.z - 0.95f * World.GetComponentData<GarbagePatch>(anchor).PatchSize);
                yield return null;
                yield return null;
                covered = CornerLight(marks);
                for (var i = 0; i < 4; i++)
                {
                    for (var j = 0; j < AlongACorner.Length; j++)
                    {
                        Assert.AreEqual(usual[i][j], covered[i][j], 12, $"The target does not cover its own corner {i} at {AlongACorner[j]}");
                    }
                }
                solid.SetActive(false);

                yield return OffTheScreenAndBack();
                yield return ShipOverACorner(bridge, marks);

                void Cover(float depth)
                {
                    var eye = Camera.main;
                    var space = _root.Q("space");
                    var edge = space.LocalToWorld(Field<Vector2>(marks, "_target") + Vector2.right * half).x / _root.panel.visualTree.layout.width;
                    var (left, right) = (eye.ViewportToWorldPoint(new Vector3(edge, 0.5f, depth)), eye.ViewportToWorldPoint(new Vector3(edge + 1, 0.5f, depth)));
                    solid.transform.SetPositionAndRotation((left + right) / 2, eye.transform.rotation);
                    solid.transform.localScale = Vector3.one * Vector3.Distance(left, right);
                    solid.SetActive(true);
                }

                IEnumerator OffTheScreenAndBack()
                {
                    var steps = 0;
                    for (; !places.Pointer.HasValue && steps < 200; steps++)
                    {
                        look.Zoom(0.95f);
                        yield return null;
                    }
                    Assert.IsTrue(places.Pointer.HasValue, "The arrow at the edge");
                    yield return Seconds(0.5f);
                    Assert.IsFalse(GameObject.Find("Target corners").GetComponent<MeshRenderer>().enabled, "No corners beside the arrow");
                    look.Zoom(Mathf.Pow(1 / 0.95f, steps));
                    yield return Within(5, () => !places.Pointer.HasValue && GameObject.Find("Target corners").GetComponent<MeshRenderer>().enabled);
                    yield return Seconds(1);
                    foreach (var corner in CornerLight(marks))
                    {
                        Assert.Greater(Mathf.Min(corner), 120, "Back in full");
                    }
                }
            }
            finally
            {
                Object.Destroy(solid);
                Object.Destroy(black);
                bridge.RequestPause(false);
                LeaveFlightScreen(settings, null);
            }
        }

        // The station beside it is part of the target, whatever side it is seen from.
        [UnityTest]
        public IEnumerator ABerthReachesToTheFarEndOfItsStation()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit(false);
            var bridge = FlightBridge;
            var anchor = AnyDepot();
            bridge.ShowWay(OrderAction.Refuel, anchor);
            try
            {
                yield return Within(5, () => bridge.Trip.Active && bridge.Trip.Anchor == anchor);
                bridge.RequestPause(true);
                yield return Within(5, () => bridge.Paused);
                yield return null;
                Assert.AreEqual((TripPhase.OnTheWay, FlightStage.Orbit), (bridge.Trip.Phase, bridge.Flight.Stage), "A way that is only looked at");
                Assert.Greater(bridge.Trip.UntilBurn, 0);
                var station = World.GetComponentData<GarbageSpawnControl>(anchor).Station;
                var place = World.GetComponentData<LocalToWorld>(station).Value;
                var box = World.GetComponentData<RenderBounds>(station).Value;
                var ship = World.GetComponentData<LocalToWorld>(bridge.Selected).Position;
                var berth = ship + (float3)bridge.PlanetFromShip + bridge.Trip.Target.Local;
                for (var i = 0; i < 8; i++)
                {
                    var way = new float3((i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2) - 0.5f) * 2;
                    Assert.LessOrEqual(math.distance(berth, math.transform(place, box.Center + way * box.Extents)), bridge.Trip.TargetReach + 0.02f);
                }
                Assert.Less(bridge.Trip.TargetReach, 9, "And not much farther");
                yield return ZoomOutToMeeting();
                yield return Within(5, () => GameObject.Find("Target berth").GetComponent<MeshRenderer>().enabled &&
                    GameObject.Find("Target corners").GetComponent<MeshRenderer>().enabled);
            }
            finally
            {
                bridge.ShowWay(OrderAction.None, Entity.Null);
                bridge.RequestPause(false);
            }
        }

        // Seen past the station, which hides the ship too, and from beside it, where the ship comes in before the berth.
        [UnityTest]
        public IEnumerator TheTargetCornersOpenAroundAShipThatArrivesAtAStation([Values] bool pastTheStation)
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit(false);
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var bridge = FlightBridge;
            var marks = Field<SpaceMarks>(Field<FlightCamera>(Object.FindAnyObjectByType<SalvageHud>(), "_flight"), "_marks");
            try
            {
                yield return UseFlightScreen(("Pixel 9 Pro", 2142, 960, 371, 0, 100), GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement);
                yield return ShortlyBeforeADepot(bridge, pastTheStation ? 30 : 60, pastTheStation);
                var corners = GameObject.Find("Target corners");
                yield return Within(5, () => corners.GetComponent<MeshRenderer>().enabled);
                var reach = bridge.Trip.TargetReach;
                Assert.Greater(reach, 3);
                if (pastTheStation)
                {
                    Assert.AreEqual(reach, Before(), 0.05f, "In front of the station");
                    CheckLight("Before it arrives");
                }
                else
                {
                    Assert.Less(Before(), 0.2f * reach, $"Behind the ship, {Field<Vector2>(marks, "_vessel")} and {Field<Vector2>(marks, "_target")}");
                }

                bridge.RequestPause(false);
                var flight = World.GetComponentData<OrbitTransfer>(bridge.Selected);
                AdvanceToMeeting(bridge, flight, 1);
                yield return null;
                yield return null;
                Assert.IsTrue(bridge.Trip.Approaching, "Just before they meet");
                var (depth, radius, open) = (Before(), Field<float>(marks, "_radius"), 0f);
                var closed = radius;
                yield return TestClock.Trip(10, () =>
                {
                    var (now, wide) = (Before(), Field<float>(marks, "_radius"));
                    Assert.IsTrue(corners.GetComponent<MeshRenderer>().enabled, "There all the time");
                    Assert.LessOrEqual(Mathf.Abs(now - depth), 0.3f * reach, "No step in one frame");
                    if (pastTheStation)
                    {
                        Face(PastTheStation(bridge));
                        Assert.AreEqual(reach, now, 0.05f, "In front of the station all the time");
                    }
                    open = Mathf.Max(open, Mathf.Abs(wide - radius));
                    (depth, radius) = (now, wide);
                    return bridge.Trip.Phase == TripPhase.Arrived && !Field<bool>(marks, "_revealing") && Mathf.Abs(now - reach) < 0.05f;
                });
                var clearance = Field<float>(marks, "_clearance");
                Assert.AreEqual(Mathf.Max(12, clearance + 4), radius, 0.1f, "Outside the ship");
                Assert.LessOrEqual(open, 0.3f * Mathf.Abs(radius - closed) + 1, "It opens little by little");
                yield return Seconds(0.5f);
                CheckLight("Around the ship");

                var space = _root.Q("space");
                Tap(Enumerable.Range(0, 4).Select(i => space.LocalToWorld(Field<Vector2>(marks, "_target") +
                    OrbitMarks.TargetMark.Side(i) * (Field<float>(marks, "_radius") - 2))).First(at =>
                {
                    var found = new LabelHit(at);
                    marks.Offer(ref found);
                    return found.Source == space;
                }));
                yield return Within(3, () => Field<LabelBeat>(marks, "_beat").Scale(bridge.Trip.TargetSign) > 1.1f);
                yield return null;
                CheckLight("While they beat");

                // How far in front of the middle of the target they are drawn.
                float Before() => Field<Vector3[]>(marks, "_points")[0].z - corners.transform.localPosition.z;

                void CheckLight(string when)
                {
                    var light = CornerLight(marks);
                    for (var i = 0; i < 4; i++)
                    {
                        Assert.Greater(Mathf.Max(light[i]), 120, $"{when}: corner {i}, {string.Join(" ", light[i])}");
                    }
                }
            }
            finally
            {
                bridge.RequestPause(false);
                LeaveFlightScreen(settings, null);
            }
        }

        // In a pause so many seconds before the end of a trip, in a low view past the station or past the ship to the berth.
        private IEnumerator ShortlyBeforeADepot(SalvageHudSystem bridge, float left, bool pastTheStation)
        {
            var ship = bridge.Selected;
            var fuel = World.GetComponentData<ShipFuel>(ship);
            fuel.Remaining = 0.6 * fuel.Capacity;
            World.SetComponentData(ship, fuel);
            yield return TestClock.Trip(60, () => bridge.Can(OrderAction.Refuel));
            Assert.IsTrue(bridge.Request(OrderAction.Refuel));
            yield return TestClock.Trip(10, () => bridge.Trip.Approaching && bridge.Trip.Goal == TripGoal.Depot);
            bridge.RequestPause(true);
            yield return Within(5, () => bridge.Paused);
            AdvanceToMeeting(bridge, World.GetComponentData<OrbitTransfer>(ship), left);
            yield return Seconds(0.5f);
            var way = PastTheStation(bridge);
            if (!pastTheStation)
            {
                // Where the ship is farthest in front of both the berth and the station.
                var (station, from) = (-way, (Vector3)(bridge.Trip.Ship.Local - bridge.Trip.Target.Local));
                way = Enumerable.Range(0, 360).Select(turn => Quaternion.Euler(0, turn, 0) * Vector3.forward)
                    .OrderByDescending(look => Mathf.Min(0, Vector3.Dot(look, station)) - Vector3.Dot(look, from)).First();
                Assert.Less(Vector3.Dot(way, from), Mathf.Min(0, Vector3.Dot(way, station)) - 0.05f, $"Ship at {from}, station at {station}");
            }
            yield return Stand(way, 12, MeetingView.Usual);
        }

        // The way from its middle to the berth.
        private static Vector3 PastTheStation(SalvageHudSystem bridge)
        {
            var station = World.GetComponentData<GarbageSpawnControl>(bridge.Trip.Anchor).Station;
            var way = World.GetComponentData<LocalToWorld>(bridge.Selected).Position + bridge.Trip.Target.Local - bridge.Trip.Ship.Local -
                World.GetComponentData<LocalToWorld>(station).Position;
            return new Vector3(way.x, 0, way.z);
        }

        // At once, as no hand could turn past the planet.
        private static IEnumerator Stand(Vector3 way, float tilt, float distance)
        {
            var look = MeetingView;
            look.Turn(Vector2.right * 0.01f);
            yield return null;
            yield return null;
            look.Frame(distance, tilt, Vector3.zero);
            Face(way);
            yield return Seconds(1);
        }

        private static void Face(Vector3 way)
        {
            typeof(FlightLook).GetField("_yaw", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(MeetingView, Quaternion.LookRotation(way).eulerAngles.y - Camera.main.transform.parent.eulerAngles.y);
        }

        private static Entity AnyDepot()
        {
            using var query = World.CreateEntityQuery(typeof(GarbageSpawnControl), typeof(StationId));
            using var anchors = query.ToEntityArray(Allocator.Temp);
            foreach (var anchor in anchors)
            {
                if (World.HasComponent<FuelDepot>(World.GetComponentData<GarbageSpawnControl>(anchor).Station))
                {
                    return anchor;
                }
            }
            Assert.Fail("No depot");
            return Entity.Null;
        }

        // Shortly before it arrives the ship stands over one of them.
        private IEnumerator ShipOverACorner(SalvageHudSystem bridge, SpaceMarks marks)
        {
            var look = MeetingView;
            look.Zoom(look.Usual / look.Distance);
            yield return Seconds(1);
            var over = false;
            for (var left = 60f; left > 0.5f && !over; left -= 0.5f)
            {
                if (bridge.Trip.UntilMeeting < left)
                {
                    continue;
                }
                AdvanceToMeeting(bridge, World.GetComponentData<OrbitTransfer>(bridge.Selected), left);
                yield return null;
                yield return null;
                over = Field<bool>(marks, "_visible") && Nearest() < 0.8f;
            }
            Assert.IsTrue(over, "The ship over a corner");
            yield return Seconds(1);
            var light = CornerLight(marks);
            for (var i = 0; i < 4; i++)
            {
                Assert.Greater(Mathf.Max(light[i]), 120, $"Corner {i} stays where the ship leaves it free, {string.Join(" ", light[i])}");
            }

            // In shares of the ship's own disc.
            float Nearest()
            {
                var nearest = float.PositiveInfinity;
                for (var i = 0; i < 4; i++)
                {
                    var corner = Field<Vector2>(marks, "_target") + OrbitMarks.TargetMark.Side(i) * Field<float>(marks, "_radius");
                    nearest = Mathf.Min(nearest, Vector2.Distance(corner, Field<Vector2>(marks, "_vessel")) / Field<float>(marks, "_clearance"));
                }
                return nearest;
            }
        }

        // The brightest part of the colour at each of these places, for each corner.
        private List<float[]> CornerLight(SpaceMarks marks)
        {
            var seen = Pixels(_root.panel.visualTree.worldBound);
            var scale = _screen.height / _root.panel.visualTree.layout.height;
            var space = _root.Q("space");
            var (target, radius) = (Field<Vector2>(marks, "_target"), Field<float>(marks, "_radius"));
            var size = Mathf.Min(radius, 17.5f) / 14;
            var corners = new List<float[]>();
            for (var i = 0; i < 4; i++)
            {
                corners.Add(System.Array.ConvertAll(AlongACorner, place =>
                {
                    var at = space.LocalToWorld(target + (size * place + (radius - 14 * size) * Vector2.one) * OrbitMarks.TargetMark.Side(i)) * scale;
                    var pixel = seen[(int)at.x, (int)at.y];
                    return Mathf.Max(pixel.r, Mathf.Max(pixel.g, (float)pixel.b));
                }));
            }
            return corners;
        }
    }
}
