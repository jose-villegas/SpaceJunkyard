using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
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

namespace SpaceJunkyard.Tests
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
                var station = World.GetComponentData<GarbageSpawnControl>(anchor).Station;
                var place = World.GetComponentData<LocalToWorld>(station).Value;
                var box = World.GetComponentData<RenderBounds>(station).Value;
                var ship = World.GetComponentData<LocalToWorld>(bridge.Selected).Position;
                var berth = ship + (float3)bridge.PlanetFromShip + bridge.Trip.Target.Local;
                for (var i = 0; i < 8; i++)
                {
                    var way = new float3((i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2) - 0.5f) * 2;
                    Assert.LessOrEqual(math.distance(berth, math.transform(place, box.Center + way * box.Extents)), bridge.Trip.TargetReach + 0.3f);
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
            var (target, size) = (Field<Vector2>(marks, "_target"), Field<float>(marks, "_radius") / 14);
            var corners = new List<float[]>();
            for (var i = 0; i < 4; i++)
            {
                corners.Add(System.Array.ConvertAll(AlongACorner, place =>
                {
                    var at = space.LocalToWorld(target + size * place * OrbitMarks.TargetMark.Side(i)) * scale;
                    var pixel = seen[(int)at.x, (int)at.y];
                    return Mathf.Max(pixel.r, Mathf.Max(pixel.g, (float)pixel.b));
                }));
            }
            return corners;
        }
    }
}