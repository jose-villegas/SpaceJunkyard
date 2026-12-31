using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // Every legal part stays in sight and in reach, and tapped parts never hide each other.
    public partial class ShipyardTests
    {
        private static readonly Quaternion Upright = Quaternion.Euler(0, 0, 90);

        [UnityTest]
        public IEnumerator PartsAtEveryLimitStayBetweenTheControls()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            var (x, y, z) = (ShipBlueprint.Reach.x, ShipBlueprint.Reach.y, ShipBlueprint.Reach.z);
            var designs = new[]
            {
                new[] { Far("tank.standard", x, 0.8f, -z) }, new[] { Far("tank.standard", x, y, -z) },
                new[] { Far("drive.booster", -x, -1.2f, -z) },
                new[] { Far("drive.booster", x, y, z), Far("drive.booster", -x, -y, -z) },
                new[] { Far("drive.booster", -x, y, -z), Far("drive.booster", x, -y, z) },
                new[] { Far("drive.booster", -x, 1.2f, z), Far("hold.large", x, -0.8f, -z) },
                new[] { Far("frame.beam", x, -y, z), Far("frame.beam", -x, y, 0) }
            };
            foreach (var size in new[] { new Vector2Int(1600, 900), new Vector2Int(1200, 900), new Vector2Int(1600, 720) })
            {
                var screen = new RenderTexture(size.x, size.y, 24);
                try
                {
                    // The last design is still on the bench, so this also has to follow the new layout.
                    yield return UsePhone(screen);
                    AssertInSight($"{size} after a change of layout");
                    OpenDesign(ShipBlueprintTests.Mochi());
                    yield return RoomMade();
                    Assert.AreEqual(Mathf.Max(3.94f, 7f * size.y / size.x), _camera.orthographicSize, 1e-4f, "The usual view");
                    AssertInSight($"{size} Mochi");
                    var followed = 0;
                    // The first extreme design must fit after the ordinary camera glide.
                    _yard.FrameAtOnce = false;
                    foreach (var parts in designs)
                    {
                        var design = ShipBlueprintTests.Mochi();
                        design.Parts.RemoveRange(1, design.Parts.Count - 1);
                        design.Parts.AddRange(parts);
                        OpenDesign(design);
                        yield return RoomMade();
                        AssertInSight($"{size}");
                        _yard.FrameAtOnce = true;
                        Press("place");
                        for (var i = 1; i < Count(); i++)
                        {
                            // With one finger, and only the part that was touched may follow it.
                            followed += CarryAndPutBack(i, -0.2f * Mathf.Sign(Part(i).Position.x) * Vector3.right) ? 1 : 0;
                            yield return RoomMade();
                        }
                    }
                    Assert.Greater(followed, 0, $"{size}: every part waited");

                    // The bare middle of the hull never gets hold of a part. The view follows the turn, and the last one
                    // goes all the way back.
                    foreach (var turn in new[] { new Vector2(140, 30), new Vector2(140, -60), new Vector2(-280, 30) })
                    {
                        Drag(At(Vector3.zero), At(Vector3.zero) + turn);
                        yield return RoomMade();
                        AssertInSight($"{size} turned to {Eye.rotation.eulerAngles}");
                    }
                }
                finally
                {
                    PutPhoneAway(screen);
                }
            }
        }

        // The room and its light stay where they are, and what the finger drags across is the ship.
        [UnityTest]
        public IEnumerator LookingAroundTurnsTheShipAndNotTheCamera()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return RoomMade();
            var camera = _camera.transform.rotation;
            Assert.Less(Quaternion.Angle(DockView, Eye.rotation), 0.05f, "At first it stands level on the dock");
            var middle = Vector3.up * 0.26f;
            Assert.Less(Vector3.Distance(middle, ShipRoot.TransformPoint(middle)), 1e-3f);
            var stand = ShipRoot.TransformPoint(middle);
            var eye = Eye.rotation;
            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
            Drag(empty, empty + new Vector2(60, -20));
            yield return RoomMade();
            Assert.AreEqual(camera, _camera.transform.rotation);
            Assert.Less(Vector3.Distance(stand, ShipRoot.TransformPoint(middle)), 1e-3f, "Around its middle");
            var turned = Eye.rotation.eulerAngles - eye.eulerAngles;
            Assert.AreEqual(30, turned.y, 0.1f, "As far as the finger went");
            Assert.AreEqual(-10, turned.x, 0.1f);
        }

        [UnityTest]
        public IEnumerator TappedPartsNeverShareASpot()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            foreach (var id in new[] { "drive.booster", "tank.standard", "solar.wing", "collector.scoop", "hold.standard", "hold.large", "frame.beam" })
            {
                yield return StartOver();
                for (var i = 1; i <= 15; i++)
                {
                    Tap(id);
                }
                Assert.AreEqual(16, Count());
                Assert.AreEqual(0, CrowdedParts(), $"15 times {id}");
            }

            // A hold that was dragged to a place where tapped parts go.
            var design = ShipBlueprintTests.Mochi();
            design.Parts.Find(part => part.Id == "hold.standard").Position = new Vector3(1.3f, -1.1f, 0);
            OpenDesign(design);
            for (var count = Count(); count < 16; count++)
            {
                Tap("tank.standard");
                Assert.AreEqual(count + 1, Count(), Status());
            }
            Assert.AreEqual(0, CrowdedParts(), "With a spot taken by hand");
            yield return Settle();
            // So many of them may pull the weight out of line, but that is all.
            StringAssert.DoesNotContain("Not attached", Status(), "Every tank found a hold");
            StringAssert.DoesNotContain("Too deep", Status());
        }

        // The first things a player adds to Mochi stay in sight and leave it ready to fly.
        [UnityTest]
        public IEnumerator WhatIsTappedOntoMochiFirstIsSeenAndLeavesItReady()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            foreach (var (first, second) in new[]
                     {
                         ("tank.standard", "tank.standard"), ("hold.standard", "hold.standard"), ("hold.large", "hold.large"),
                         ("tank.standard", "hold.large"), ("solar.wing", "hold.large")
                     })
            {
                LoadMochi();
                Tap(first);
                Assert.IsTrue(IsSeen(Count() - 1), $"{first} is hidden");
                Tap(second);
                yield return Settle();
                Assert.AreEqual("All systems fitted", Status(), $"{first} and {second}");
            }
        }

        // Whether nothing else is in front of the middle of a part, or of the hinge if it is a wing.
        private bool IsSeen(int index)
        {
            var part = Part(index);
            var middle = part.Id == ShipClay.Wing ? (Vector3)ShipLaunchTests.Mast(part).Hinge.pos : part.Position;
            var ray = (Ray)typeof(Shipyard).GetMethod("RayAt", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_yard, new object[] { At(middle) });
            var depth = ShipClay.Hit(ray, part, 1000);
            var others = _yard.Draft.Blueprint.Parts.Where(other => other != part && other.Id != ShipClay.Hull);
            return depth < 1000 && others.All(other => ShipClay.Hit(ray, other, 1000) > depth) && new System.Func<float3, float>[]
            {
                ShipSolid.Hull.Distance, ShipSolid.Deck.Distance, ShipSolid.Fin.Distance
            }.All(clay => ShipClay.March(ray, clay, 1000) > depth);
        }

        [Test]
        public void ViewGrowsOnlyWhereTheShipMeetsTheEdge()
        {
            var free = Rect.MinMaxRect(-1, -0.5f, 2, 0.8f);
            Assert.AreEqual(3, Shipyard.ViewFor(Rect.MinMaxRect(-3, -1, 4, 1), free), 1e-5f, "Left");
            Assert.AreEqual(4, Shipyard.ViewFor(Rect.MinMaxRect(-3, -1, 8, 1), free), 1e-5f, "Right");
            Assert.AreEqual(6, Shipyard.ViewFor(Rect.MinMaxRect(-3, -3, 4, 1), free), 1e-5f, "Below");
            Assert.AreEqual(5, Shipyard.ViewFor(Rect.MinMaxRect(-3, -1, 4, 4), free), 1e-5f, "Above");
            Assert.AreEqual(0, Shipyard.ViewFor(default, free));
            foreach (var unknown in new[] { default, new Rect(float.NaN, float.NaN, float.NaN, float.NaN), Rect.MinMaxRect(0.1f, -1, 1, 1) })
            {
                Assert.AreEqual(0, Shipyard.ViewFor(Rect.MinMaxRect(-3, -3, 3, 3), unknown), $"{unknown} leaves the usual view");
            }
        }

        // Parallel rays just outside the outline miss the part, and some just inside hit it.
        [Test]
        public void PartsReachExactlyAsFarAsRaysHitThem([Values("drive.booster", "tank.standard", "collector.scoop",
            "hold.standard", "hold.large", "solar.wing", "frame.beam")] string id)
        {
            var random = new Unity.Mathematics.Random(7);
            for (var i = 0; i < 8; i++)
            {
                var part = ShipLaunchTests.Part(id, random.NextFloat3(-2, 2), i == 0 ? Quaternion.identity : random.NextQuaternionRotation());
                var view = (Quaternion)random.NextQuaternionRotation();
                var direction = view * Vector3.right;
                var span = ShipClay.Span(part, direction);
                Assert.IsFalse(AnyRayHits(part, view, span.x - 0.02f), $"Before {span.x} of {JsonUtility.ToJson(part)}");
                Assert.IsTrue(AnyRayHits(part, view, span.x + 0.03f), $"After {span.x} of {JsonUtility.ToJson(part)}");
                Assert.IsTrue(AnyRayHits(part, view, span.y - 0.03f), $"Before {span.y} of {JsonUtility.ToJson(part)}");
                Assert.IsFalse(AnyRayHits(part, view, span.y + 0.02f), $"After {span.y} of {JsonUtility.ToJson(part)}");
            }
        }

        // The hull's block, by the points inside it.
        [Test]
        public void TheHullReachesAsFarAsItsClay()
        {
            var hull = new ClayField();
            var inside = new System.Collections.Generic.List<Vector3>();
            for (var x = -2.6f; x <= 2.6f; x += 0.04f)
            {
                for (var y = -1.4f; y <= 1.4f; y += 0.04f)
                {
                    for (var z = -1.6f; z <= 1.6f; z += 0.04f)
                    {
                        if (hull.Distance(new float3(x, y, z)) <= 0)
                        {
                            inside.Add(new Vector3(x, y, z));
                        }
                    }
                }
            }
            var random = new Unity.Mathematics.Random(7);
            var part = ShipLaunchTests.Part(ShipClay.Hull, Vector3.zero);
            for (var i = 0; i < 12; i++)
            {
                var direction = i < 3 ? new Vector3 { [i] = 1 } : (Vector3)random.NextFloat3Direction();
                var span = ShipClay.Span(part, direction);
                Assert.AreEqual(inside.Min(point => Vector3.Dot(point, direction)), span.x, 0.08f, $"Along {direction}");
                Assert.AreEqual(inside.Max(point => Vector3.Dot(point, direction)), span.y, 0.08f, $"Along {direction}");
            }
        }

        private static bool AnyRayHits(ShipPart part, Quaternion view, float across)
        {
            var middle = Vector3.Dot(part.Position, view * Vector3.up);
            for (var along = -4.5f; along <= 4.5f; along += 0.03f)
            {
                var from = view * new Vector3(across, middle + along, -12);
                if (ShipClay.Hit(new Ray(from, view * Vector3.forward), part, 24) < 24)
                {
                    return true;
                }
            }
            return false;
        }

        private static ShipPart Far(string id, float x, float y, float z)
        {
            return ShipLaunchTests.Part(id, new Vector3(x, y, z), id == "drive.booster" ? Upright : Quaternion.identity);
        }

        // The yard's bench, checked against the panels themselves: it meets each side panel that shows, and no panel or row
        // of buttons covers it.
        private Rect FreeSpace()
        {
            var bench = Bench();
            var tray = _root.Q("tray");
            var design = _root.Q("design");
            if (Shown(tray))
            {
                Assert.AreEqual(tray.worldBound.xMax, bench.xMin, 0.5f, "The bench starts at the tray");
            }
            if (Shown(design))
            {
                Assert.AreEqual(design.worldBound.xMin, bench.xMax, 0.5f, "The bench ends at the design panel");
            }
            var inside = Rect.MinMaxRect(bench.xMin + 0.5f, bench.yMin + 0.5f, bench.xMax - 0.5f, bench.yMax - 0.5f);
            foreach (var name in new[] { "tray", "design", "build", "history", "modes", "launch" })
            {
                var panel = _root.Q(name);
                if (Shown(panel))
                {
                    Assert.IsFalse(panel.worldBound.Overlaps(inside), $"{name} at {panel.worldBound} covers the bench {bench}");
                }
            }
            return bench;
        }

        // Looks at the outermost points of each part: both tips of a booster, and the sides that the camera sees.
        private void AssertInSight(string moment)
        {
            var free = FreeSpace();
            for (var i = 1; i < Count(); i++)
            {
                var part = Part(i);
                if (part.Id == "solar.wing")
                {
                    continue;
                }
                var side = part.Id == "drive.booster" ? 0.6f : part.Id == "frame.beam" ? 0.15f : 0.25f;
                var length = part.Id switch
                {
                    "drive.booster" => 1.33f,
                    "frame.beam" => 1.15f,
                    _ => 0.3f
                };
                var points = new List<Vector3>();
                foreach (var sign in new[] { -1, 1 })
                {
                    points.Add(part.Position + sign * side * Eye.right);
                    points.Add(part.Position + sign * side * Eye.up);
                    points.Add(part.Position + sign * length * (part.Rotation * Vector3.right));
                }
                foreach (var point in points)
                {
                    var spot = At(point);
                    Assert.IsTrue(free.Contains(spot), $"{moment}: {part.Id} at {part.Position} reaches {spot}, outside {free}");
                }
            }
        }
    }
}
