using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Tests
{
    // The clay once the edits stop: within its budget wherever the parts are, and still the surface of the field.
    public class ClayMeshTests
    {
        // Upright boosters along the far edges of the workspace, as far apart as a design can be.
        internal static ShipBlueprint Corners()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = "Corners";
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            foreach (var x in new[] { 2.8f, -2.8f, 1.2f, -1.2f })
            {
                foreach (var (y, z) in new[] { (2f, 2.75f), (2f, -2.75f), (-2f, 2.75f), (-2f, -2.75f) })
                {
                    if (ship.Parts.Count < ShipBlueprintTests.OldMaxParts)
                    {
                        ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(x, y, z), Quaternion.Euler(0, 0, 90)));
                    }
                }
            }
            return ship;
        }

        // Vertices in flight at the default view. A vertex takes 12 bytes and, on a closed surface, six 16-bit indices:
        // 24 bytes in all, 24 fewer for each separate lump of clay and 24 more for each hole through one.
        [TestCase("starter", 4000)]
        [TestCase("full", 10000)]
        [TestCase("corners", 16000)]
        public void ShipsStayWithinTheirBudget(string name, int most)
        {
            WithLight(ShipClay.Build(Design(name)), mesh =>
            {
                Assert.LessOrEqual(mesh.vertexCount, most);
                Assert.AreEqual(IndexFormat.UInt16, mesh.indexFormat);
                Assert.AreEqual(12, mesh.GetVertexBufferStride(0));
                var bytes = 12L * mesh.vertexCount + 2L * mesh.GetIndexCount(0);
                var lumps = Pieces(mesh);
                var holes = lumps - Euler(mesh) / 2;
                Assert.AreEqual(24L * mesh.vertexCount - 24L * lumps + 24L * holes, bytes);
                Assert.LessOrEqual(bytes, 24L * mesh.vertexCount, "Over 24 bytes a vertex");
                TestContext.WriteLine($"{name}: {mesh.vertexCount} vertices, {bytes} bytes, {(double)bytes / mesh.vertexCount:0.000} per vertex, " +
                    $"{lumps} lumps, {holes} holes");
            });
        }

        // Ships of the most parts stay within the budget their pieces give, at two bytes an index. Where many lumps just
        // touch, Surface Nets pinches edges between four triangles, so the count of vertices and indices above does not
        // hold for them; the test below holds them to the whole surface instead. Not the scattered one: with 127 pieces
        // turned any way, a third hard, its whole surface has more than the one flaw in a hundred triangles allowed there.
        [TestCase("scattered 128")]
        [TestCase("frame")]
        [TestCase("crowded wings")]
        [TestCase("clusters")]
        public void FullShipsStayWithinTheirBudget(string name)
        {
            var field = ShipClay.Build(Design(name));
            Assert.AreEqual(ClayField.MaxPieces, field.Pieces.Length + Wings(Design(name)), "Every part but the hull");
            WithLight(field, mesh =>
            {
                var bytes = 12L * mesh.vertexCount + 2L * mesh.GetIndexCount(0);
                TestContext.WriteLine($"{name}: {mesh.vertexCount} vertices of {ClaySurface.Budget(field)}, {bytes} bytes, " +
                    $"{(double)bytes / mesh.vertexCount:0.000} per vertex");
                Assert.LessOrEqual(mesh.vertexCount, ClaySurface.Budget(field));
                Assert.AreEqual(IndexFormat.UInt16, mesh.indexFormat);
                Assert.AreEqual(12, mesh.GetVertexBufferStride(0));
            });
        }

        private static int Wings(ShipBlueprint ship)
        {
            return ship.Parts.FindAll(part => part.Id == ShipClay.Wings).Count;
        }

        [TestCase("starter")]
        [TestCase("full")]
        [TestCase("corners")]
        [TestCase("mixed")]
        [TestCase("frame")]
        [TestCase("crowded wings")]
        [TestCase("clusters")]
        public void TheLightMeshIsStillTheSurfaceOfTheField(string name)
        {
            AssertFollows(ShipClay.Build(Design(name)));
        }

        [Test]
        public void TheSameDesignAlwaysGivesTheSameMesh()
        {
            var full = ShipClay.Build(BigShipTests.Full());
            string expected = null;
            WithLight(full, mesh => expected = BigShipTests.Fingerprint(mesh));
            var surface = new ClaySurface();
            var again = new Mesh();
            try
            {
                surface.Finish(again, ShipClay.Build(Corners()), true);
                surface.Finish(again, full, true);
                Assert.AreEqual(expected, BigShipTests.Fingerprint(again), "After another design");
                surface.Finish(again, full, true);
                Assert.AreEqual(expected, BigShipTests.Fingerprint(again), "Built again");
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(again);
            }
        }

        // While a part is dragged, each edit draws the whole surface, in units, as soon as it can. The lighter mesh
        // follows once the edits stop, and then nothing more is built.
        [Test]
        public void AnEditShowsTheWholeSurfaceAndThenTheLighterOne()
        {
            var ship = BigShipTests.Full();
            var field = ShipClay.Build(ship);
            string light = null;
            WithLight(field, mesh => light = BigShipTests.Fingerprint(mesh));
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                var dirty = surface.Update(mesh, field, true);
                Await(surface, mesh, field, ref dirty, () => ShownVertices(surface, mesh) > 0);
                Assert.IsTrue(surface.ShowingUnits, "The whole surface comes first");
                Assert.Greater(ShownVertices(surface, mesh), 40000, "The whole surface comes first");
                Await(surface, mesh, field, ref dirty, () => !surface.ShowingUnits);
                Assert.AreEqual(light, BigShipTests.Fingerprint(mesh));
                for (var i = 0; i < 20; i++)
                {
                    Assert.IsFalse(surface.Update(mesh, field, false));
                    JobHandle.ScheduleBatchedJobs();
                }
                Assert.AreEqual(light, BigShipTests.Fingerprint(mesh), "Nothing is built once the mesh is light");

                // An edit that arrives while the mesh is being made lighter does not wait for it, and that lighter mesh
                // is never shown: it belongs to the edit before.
                ship.Parts[1].Position.y += 0.1f;
                var moved = ShipClay.Build(ship);
                dirty = surface.Update(mesh, field, true);
                Await(surface, mesh, field, ref dirty, () => ShownVertices(surface, mesh) > 40000);
                var clock = Stopwatch.StartNew();
                while (surface.Update(mesh, field, false, 0) || !Reducing(surface))
                {
                    Assert.Less(clock.Elapsed.TotalSeconds, 60, "The lighter mesh never started");
                }
                dirty = surface.Update(mesh, moved, true);
                Assert.IsFalse(dirty, "The edit waited for the lighter mesh of the one before");
                var shown = new List<string>();
                Await(surface, mesh, moved, ref dirty, () =>
                {
                    var print = Shown(surface, mesh);
                    if (shown.Count == 0 || shown[^1] != print)
                    {
                        shown.Add(print);
                    }
                    return surface.Light;
                });
                string fresh = null;
                WithLight(moved, made => fresh = BigShipTests.Fingerprint(made));
                Assert.AreEqual(fresh, shown[^1]);
                Assert.IsFalse(shown.Contains(light), "The lighter mesh of the old edit was shown");
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // The cost follows the detail of the shape, not its size: a ball twice as wide has four times the surface but
        // needs only about twice the vertices.
        [Test]
        public void TwiceTheSizeCostsAboutTwiceAsMuch()
        {
            var small = Reduce(0.6f, 4, out var smallInput);
            var large = Reduce(1.2f, 5, out var largeInput);
            Assert.AreEqual(4, (float)largeInput / smallInput, 0.01f);
            Assert.Less(large, 2.5f * small, $"{small} vertices for the small ball, {large} for the large one");
            Assert.Greater(large, 1.5f * small, "A larger ball still needs more vertices to stay round");
        }

        // A border between one piece's blended paint and another's own paint holds wherever the two pieces are in the
        // list: here the 11th and the 75th, which once shared a label.
        [Test]
        public void PaintBordersHoldBetweenAnyTwoPieces()
        {
            var plain = Reduce(1.2f, 5, out _);
            var near = Reduce(1.2f, 5, out _, paint: Halves(1, 2));
            var far = Reduce(1.2f, 5, out _, paint: Halves(10, 74));
            TestContext.WriteLine($"{plain} vertices without a border, {near} with pieces 1 and 2, {far} with 10 and 74");
            Assert.Greater(near, plain, "The border keeps its vertices");
            Assert.AreEqual(near, far);
        }

        private static Func<float3, (int, float)> Halves(int blended, int own)
        {
            return direction => direction.y > 0 ? (blended, 0.5f) : (own, 1f);
        }

        // A mesh still over its budget once the error is met takes the cheapest costlier merges, only until it fits, and
        // stays closed. A budget the error already meets changes nothing.
        [Test]
        public void AMeshOverItsBudgetTakesCostlierMergesUntilItFits()
        {
            var free = Reduce(1.2f, 5, out _);
            Assert.AreEqual(free, Reduce(1.2f, 5, out _, free), "A budget already met");
            var mesh = new Mesh();
            try
            {
                var fitted = Reduce(1.2f, 5, out _, free / 3, mesh);
                TestContext.WriteLine($"{free} vertices within the error, {fitted} within a budget of {free / 3}");
                Assert.LessOrEqual(fitted, free / 3);
                Assert.Greater(fitted, free / 4, "Only as far as the budget needs");
                AssertSolid(mesh);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // A part held still may move again any moment, so the lighter mesh waits until it is let go.
        [Test]
        public void AHeldPartIsMadeLighterOnlyOnceLetGo()
        {
            const float held = float.PositiveInfinity;
            var ship = ShipBlueprintTests.Mochi();
            var field = ShipClay.Build(ship);
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                var dirty = surface.Update(mesh, field, true, held);
                Await(surface, mesh, field, ref dirty, () => surface.Drawn, held);
                var whole = Shown(surface, mesh);
                var clock = Stopwatch.StartNew();
                while (clock.Elapsed.TotalSeconds < 3 * ClaySurface.Rest + 0.5f)
                {
                    Assert.IsFalse(surface.Update(mesh, field, false, held));
                    Assert.IsFalse(Reducing(surface), "Made lighter while held");
                    System.Threading.Thread.Yield();
                }
                Assert.AreEqual(whole, Shown(surface, mesh));

                ship.Parts[1].Position.y += 0.1f;
                field = ShipClay.Build(ship);
                dirty = surface.Update(mesh, field, true, held);
                Await(surface, mesh, field, ref dirty, () => !Building(surface), held);
                Assert.AreNotEqual(whole, Shown(surface, mesh), "The moved part is shown");
                Assert.IsFalse(Reducing(surface), "Made lighter while held");

                // Let go.
                Await(surface, mesh, field, ref dirty, () => surface.Light);
                string fresh = null;
                WithLight(field, made => fresh = BigShipTests.Fingerprint(made));
                Assert.AreEqual(fresh, BigShipTests.Fingerprint(mesh));
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // A lighter mesh that the workers finished between two frames is old news once an edit comes in with the next,
        // and may be any moment while a part is held. It is not shown then: the edit's own whole surface is, or, once
        // let go, a lighter mesh made again.
        [TestCase(false)]
        [TestCase(true)]
        public void ALighterMeshFinishedJustBeforeAnEditIsNeverShown(bool held)
        {
            var ship = ShipBlueprintTests.Mochi();
            var field = ShipClay.Build(ship);
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                string old = null;
                WithLight(field, made => old = BigShipTests.Fingerprint(made));
                var dirty = surface.Update(mesh, field, true, 0);
                Await(surface, mesh, field, ref dirty, () => Reducing(surface), 0);
                var whole = Shown(surface, mesh);
                // Done on the workers, not yet looked at.
                var reduce = (JobHandle)typeof(ClaySurface).GetField("_reduce", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(surface);
                reduce.Complete();
                var next = field;
                if (held)
                {
                    Assert.IsFalse(surface.Update(mesh, field, false, float.PositiveInfinity));
                    Assert.AreEqual(whole, Shown(surface, mesh), "Made lighter while held");
                }
                else
                {
                    ship.Parts[1].Position.y += 0.1f;
                    next = ShipClay.Build(ship);
                    dirty = surface.Update(mesh, next, true, 0);
                    Assert.AreNotEqual(old, Shown(surface, mesh), "The lighter mesh of the edit before was shown");
                }
                var shown = new List<string>();
                Await(surface, mesh, next, ref dirty, () =>
                {
                    shown.Add(Shown(surface, mesh));
                    return surface.Light;
                }, 0);
                string fresh = null;
                WithLight(next, made => fresh = BigShipTests.Fingerprint(made));
                Assert.AreEqual(fresh, shown[^1]);
                if (!held)
                {
                    Assert.IsFalse(shown.Contains(old), "The lighter mesh of the edit before was shown");
                }
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // An edit while the lighter mesh of the one before is still being made. The edit is ready to leave all the same, and
        // gets a lighter mesh of its own once it has left, with the old one still unfinished.
        [Test]
        public void AnEditLeavesWhileTheLighterMeshOfTheOneBeforeIsStillMade()
        {
            var ship = ShipBlueprintTests.Mochi();
            var field = ShipClay.Build(ship);
            var surface = new ClaySurface();
            var mesh = new Mesh();
            HeldReduction held = null;
            try
            {
                var dirty = surface.Update(mesh, field, true, 0);
                Await(surface, mesh, field, ref dirty, () => Reducing(surface), 0);
                held = new HeldReduction(surface);
                ship.Parts[1].Position.y += 0.1f;
                field = ShipClay.Build(ship);
                dirty = true;
                Await(surface, mesh, field, ref dirty, () => !dirty && surface.Built || !held.Held, 0);
                Assert.IsTrue(held.Held, "Waited for the lighter mesh of the edit before");
                surface.ShowBuilt(mesh);
                WithWhole(field, fresh => Assert.AreEqual(BigShipTests.Fingerprint(fresh), BigShipTests.Fingerprint(mesh)));

                surface.HandOff(mesh);
                surface.Dispose();
                surface = null;
                Assert.IsTrue(held.Held, "Leaving waited for the lighter mesh of the edit before");
                var clock = Stopwatch.StartNew();
                while (ClaySurface.Undelivered > 0 && clock.Elapsed.TotalSeconds < 15)
                {
                    System.Threading.Thread.Yield();
                    ClaySurface.Deliver(false);
                }
                Assert.IsTrue(held.Held, "The lighter mesh waited for the one before");
                WithLight(field, fresh => Assert.AreEqual(BigShipTests.Fingerprint(fresh), BigShipTests.Fingerprint(mesh)));
            }
            finally
            {
                held?.Dispose();
                surface?.Dispose();
                ClaySurface.Deliver(true);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // Clay nobody wants any more, as when a refit is cancelled. Its lighter mesh ends on the workers and leaves
        // nothing behind.
        [Test]
        public void ClayIsThrownAwayWithoutWaitingForItsLighterMesh()
        {
            var field = ShipClay.Build(ShipBlueprintTests.Mochi());
            Unity.Collections.LowLevel.Unsafe.UnsafeUtility.ForgiveLeaks();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                var dirty = surface.Update(mesh, field, true, 0);
                Await(surface, mesh, field, ref dirty, () => Reducing(surface), 0);
                using (var held = new HeldReduction(surface))
                {
                    surface.Dispose();
                    Assert.IsTrue(held.Held, "Waited for the lighter mesh");
                }
                // The workers free the lists right after it.
                System.Threading.Thread.Sleep(500);
                Assert.AreEqual(0, Unity.Collections.LowLevel.Unsafe.UnsafeUtility.CheckForLeaks());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // Two hard tanks whose Surface Nets vertices fall a ten-thousandth of a unit apart across x = 1.25. Rounded to
        // half precision on their own, they met and left triangles with no area between them.
        [Test]
        public void HardTanksSideBySideStaySolidOncePacked()
        {
            var field = TwoTanks();
            Assert.AreEqual(2, field.Pieces.Length);
            Flaws flaws = null;
            WithWhole(field, mesh => flaws = AssertSolid(mesh, null));
            WithLight(field, mesh => AssertSolid(mesh, flaws));
        }

        // Culling uses these bounds, so nothing drawn may stick out of them, however the positions were rounded.
        [TestCase("starter")]
        [TestCase("full")]
        [TestCase("corners")]
        [TestCase("far booster")]
        [TestCase("far upright booster")]
        public void EveryDrawnVertexIsInsideTheBounds(string name)
        {
            var field = name.StartsWith("far") ? FarBooster(name.Contains("upright")) : ShipClay.Build(Design(name));
            WithWhole(field, AssertInsideBounds);
            WithLight(field, AssertInsideBounds);
        }

        // Index 0xFFFF restarts strips on some GPUs.
        [TestCase(65535, IndexFormat.UInt16)]
        [TestCase(65536, IndexFormat.UInt32)]
        [TestCase(65537, IndexFormat.UInt32)]
        public void SixteenBitIndicesStopAt65535Vertices(int count, IndexFormat format)
        {
            var mesh = new Mesh();
            try
            {
                Write(mesh, count);
                Assert.AreEqual(format, mesh.indexFormat);
                CollectionAssert.AreEqual(new[] { 0, count - 2, count - 1 }, mesh.GetIndices(0));
                Write(mesh, 3);
                Assert.AreEqual(IndexFormat.UInt16, mesh.indexFormat, "Back to 16 bits for a small mesh");
                CollectionAssert.AreEqual(new[] { 0, 1, 2 }, mesh.GetIndices(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void AWideWholeSurfaceTurnsShortOnceLight()
        {
            var field = ShipClay.Build(Corners());
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                var dirty = surface.Update(mesh, field, true, float.PositiveInfinity);
                Await(surface, mesh, field, ref dirty, () => surface.Drawn, float.PositiveInfinity);
                surface.ShowWhole(mesh);
                Assert.Greater(mesh.vertexCount, ushort.MaxValue);
                Assert.AreEqual(IndexFormat.UInt32, mesh.indexFormat);
                Await(surface, mesh, field, ref dirty, () => surface.Light, 0);
                Assert.AreEqual(IndexFormat.UInt16, mesh.indexFormat);
                AssertSolid(mesh);
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // The tolerance limits the quadric error, not how far any point moves, so this measures that both ways: from the
        // whole surface to the lighter one and back, at collars, hard joins and a narrow melt. Measured at most 0.021, about
        // 3 pixels at the closest yard view (140 per unit), and under 1.5 pixels for 99 points in 100. The limits below
        // leave a little room over that.
        [TestCase("starter")]
        [TestCase("full")]
        [TestCase("mixed")]
        [TestCase("corners")]
        [TestCase("narrow melt")]
        public void TheLighterMeshStaysCloseToTheWholeOne(string name)
        {
            var field = name == "narrow melt" ? NarrowMelt() : ShipClay.Build(Design(name));
            Proximity whole = null;
            Proximity light = null;
            WithWhole(field, mesh => whole = new Proximity(mesh, field));
            WithLight(field, mesh => light = new Proximity(mesh, field));
            var away = light.Distances(whole.Samples());
            var back = whole.Distances(light.Samples());
            TestContext.WriteLine($"{name}: whole to light max {away[^1]:0.0000} p99 {Percentile(away, 0.99f):0.0000}, " +
                $"light to whole max {back[^1]:0.0000} p99 {Percentile(back, 0.99f):0.0000}");
            Assert.Less(away[^1], Apart, "A part of the whole surface is missing from the lighter one");
            Assert.Less(back[^1], Apart, "The lighter mesh bulges out of the whole one");
            Assert.Less(Percentile(away, 0.99f), Mostly, "Much of the whole surface moved");
            Assert.Less(Percentile(back, 0.99f), Mostly, "Much of the lighter mesh moved");
        }

        // Two wedges along one edge pinch it between four triangles. A third wedge there is a flaw the whole surface did
        // not have, though in the same place.
        [Test]
        public void APinchMayNotGrowInTheLighterMesh()
        {
            var (two, three, again) = (Wedges(2), Wedges(3), Wedges(2));
            try
            {
                var flaws = new Flaws();
                Problems(two, null, flaws);
                Assert.AreEqual(2, flaws.Pinches[(Vector3.zero, Vector3.forward)]);
                var grown = Problems(three, flaws, new Flaws());
                Assert.IsTrue(grown.Exists(problem => problem.Contains("pinched between 6 triangles where the whole surface had 4")),
                    string.Join("\n", grown));
                var same = Problems(again, flaws, new Flaws());
                Assert.IsFalse(same.Exists(problem => problem.Contains("pinched")), string.Join("\n", same));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(two);
                UnityEngine.Object.DestroyImmediate(three);
                UnityEngine.Object.DestroyImmediate(again);
            }
        }

        // Where a booster meets a tank, the paint each side shows stays where the whole surface had it.
        [TestCase("soft")]
        [TestCase("hard")]
        public void PaintBordersStayWhereTheyWere(string join)
        {
            var field = BoosterAndTank(join == "hard" ? ClayJoin.Hard : ClayJoin.Soft);
            Proximity whole = null;
            Proximity light = null;
            WithWhole(field, mesh => whole = new Proximity(mesh, field));
            WithLight(field, mesh => light = new Proximity(mesh, field));
            var samples = whole.Centres();
            var moved = 0;
            var border = 0;
            foreach (var (point, paint) in samples)
            {
                light.Nearest(point, out var found);
                // Between plain hull and the piece's own paint, where the two blend.
                border += Mathf.Abs(paint) is > 0.01f and < 0.99f ? 1 : 0;
                // More than half the way from one paint to the other, the way the shader blends them.
                moved += math.abs(paint - found) > 0.5f ? 1 : 0;
            }
            TestContext.WriteLine($"{join}: {moved} of {border} samples by the borders changed paint, of {samples.Count}");
            Assert.Greater(border, 100, "The design has borders to look at");
            // Measured 21 of 420 soft and 13 of 322 hard: all along the one-cell line of hull paint where the booster's
            // paint gives way to the tank's, which the lighter mesh's larger triangles narrow in places.
            Assert.LessOrEqual(moved, border / 15, "Paint borders moved");
        }

        // The weight a vertex hands the shader: signed by the piece's paint, a booster's up and a tank's down.
        internal static float Signed(float weight, int piece, in ClayField field)
        {
            return piece < field.Pieces.Length && ShapeReference.Of(field.Pieces[piece]) != ClayShape.Booster ? -weight : weight;
        }

        // What the shader shows for a signed weight it has interpolated: hull paint at 0, the piece's own at 1 either way.
        internal static float Shown(float signed)
        {
            return math.sign(signed) * math.smoothstep(ClayReduction.Plain, ClayReduction.Detail, math.abs(signed));
        }

        // How far the lighter mesh may lie from the whole one: anywhere, and for all but one sample in a hundred.
        private const float Apart = 0.025f;
        private const float Mostly = 0.012f;

        internal static ShipBlueprint Design(string name)
        {
            return name switch
            {
                "starter" => ShipBlueprintTests.Mochi(),
                "full" => BigShipTests.Full(),
                "corners" => Corners(),
                "mixed" => Mixed(),
                "scattered 128" => BigShipTests.Scattered(3, parts: ShipBlueprint.MaxParts),
                "frame" => BigShipTests.Frame(),
                "crowded wings" => BigShipTests.CrowdedWings(),
                "clusters" => BigShipTests.Clusters(),
                _ => throw new ArgumentOutOfRangeException(nameof(name))
            };
        }

        // A full ship where every third part is hard.
        private static ShipBlueprint Mixed()
        {
            var ship = BigShipTests.Full();
            for (var i = 1; i < ship.Parts.Count; i += 3)
            {
                ship.Parts[i].Join = ClayJoin.Hard;
            }
            return ship;
        }

        // Closed, every vertex on the surface with the field's normal and paint, the triangles between them close to it,
        // the same bounds and as many separate pieces as the whole surface.
        internal static void AssertFollows(ClayField field)
        {
            var whole = default(Bounds);
            var pieces = 0;
            var farthest = 0f;
            var corners = new HashSet<ClayVertex>();
            Flaws flaws = null;
            WithWhole(field, mesh =>
            {
                flaws = AssertSolid(mesh, null);
                whole = mesh.bounds;
                farthest = Farthest(field, mesh);
                pieces = Pieces(mesh);
                using var data = Mesh.AcquireReadOnlyMeshData(mesh);
                corners.UnionWith(data[0].GetVertexData<ClayVertex>());
            });
            WithLight(field, mesh =>
            {
                AssertSolid(mesh, flaws);
                Assert.AreEqual(pieces, Pieces(mesh), "Parts that touch or stand apart stay that way");
                Assert.Less(Vector3.Distance(whole.min, mesh.bounds.min), 0.005f, "The bounds of the whole surface");
                Assert.Less(Vector3.Distance(whole.max, mesh.bounds.max), 0.005f, "The bounds of the whole surface");
                AssertVertices(field, mesh, corners);
                // The lighter mesh may stray by its tolerance where the whole one lay on the clay.
                Assert.Less(Farthest(field, mesh), farthest + 0.02f, "The triangles stray from the clay");
            });
        }

        // Every vertex left is one of the whole surface, with the place, normal and paint the field gave it.
        private static void AssertVertices(ClayField field, Mesh mesh, HashSet<ClayVertex> whole)
        {
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            using var data = Mesh.AcquireReadOnlyMeshData(mesh);
            var packed = data[0].GetVertexData<ClayVertex>();
            var creases = 0;
            for (var v = 0; v < vertices.Length; v++)
            {
                var point = (float3)vertices[v];
                // A text for every vertex would take longer than the checks, so only a fault has one.
                if (!whole.Contains(packed[v]))
                {
                    Assert.Fail($"Vertex {v} at {point} is not one of the whole surface");
                }
                // Surface Nets cuts sharp creases by up to about a cell.
                var off = math.abs(field.Distance(point));
                if (!(off < 0.05f))
                {
                    Assert.Fail($"Vertex {v} at {point} is {off} off the surface");
                }
                var facing = Facing(field, point, math.normalize(normals[v]));
                if (!(facing > 0.9f))
                {
                    Assert.Fail($"Normal of vertex {v} at {point}: {facing}");
                }
                creases += facing > 0.995f ? 0 : 1;
                if (!Painted(field, point, packed[v]))
                {
                    Assert.Fail($"Vertex {v} at {point} has paint {packed[v].Weight} of " +
                        $"piece {packed[v].Piece}, which the field shows nowhere near it");
                }
            }
            Assert.LessOrEqual(creases, vertices.Length / 100, "Normals that differ from the field away from creases");
        }

        // On a crease, half precision may move the vertex to where the field already turns the other way, so the best
        // agreement close by counts.
        private static float Facing(ClayField field, float3 point, float3 normal)
        {
            var random = new Unity.Mathematics.Random(7);
            var best = -1f;
            for (var i = 0; i < 65 && best <= 0.995f; i++)
            {
                best = math.max(best, math.dot(normal, field.Normal(i == 0 ? point : point + random.NextFloat3Direction() * 0.003f)));
            }
            return best;
        }

        // Where two pieces are equally close, or where a hard part's paint ends, half precision may tip the vertex to
        // the other side.
        private static bool Painted(ClayField field, float3 point, ClayVertex vertex)
        {
            var random = new Unity.Mathematics.Random(7);
            for (var i = 0; i < 65; i++)
            {
                var paint = field.PaintCoordinates(i == 0 ? point : point + random.NextFloat3Direction() * 0.003f, out var owner);
                if (math.max(owner, 0) == vertex.Piece && math.abs(paint.w - vertex.Weight) < 0.03f)
                {
                    return true;
                }
            }
            return false;
        }

        // How far the middle of a triangle or one of its edges strays from the clay, at most.
        private static float Farthest(ClayField field, Mesh mesh)
        {
            using var vertices = new NativeArray<Vector3>(mesh.vertices, Allocator.TempJob);
            using var indices = new NativeArray<int>(mesh.triangles, Allocator.TempJob);
            using var strays = new NativeArray<float>(indices.Length / 3, Allocator.TempJob);
            new StrayJob { Field = field, Vertices = vertices, Indices = indices, Strays = strays }.Schedule(strays.Length, 256).Complete();
            var farthest = 0f;
            foreach (var stray in strays)
            {
                farthest = math.max(farthest, stray);
            }
            return farthest;
        }

        [BurstCompile]
        private struct StrayJob : IJobParallelFor
        {
            [ReadOnly] public ClayField Field;
            [ReadOnly] public NativeArray<Vector3> Vertices;
            [ReadOnly] public NativeArray<int> Indices;
            [WriteOnly] public NativeArray<float> Strays;

            public void Execute(int triangle)
            {
                float3 a = Vertices[Indices[3 * triangle]];
                float3 b = Vertices[Indices[3 * triangle + 1]];
                float3 c = Vertices[Indices[3 * triangle + 2]];
                Strays[triangle] = math.max(math.max(Stray((a + b + c) / 3), Stray((a + b) / 2)),
                    math.max(Stray((b + c) / 2), Stray((a + c) / 2)));
            }

            private float Stray(float3 point)
            {
                return math.abs(Field.Distance(point));
            }
        }

        // Where Surface Nets itself leaves the surface less than perfect: triangles folded against the clay's normals
        // where a hard part cuts in at a sharp angle, and edges pinched between four triangles, or more, where lumps of
        // clay just touch. By place, so a lighter mesh, which keeps the whole one's vertices, can be compared.
        internal sealed class Flaws
        {
            internal readonly HashSet<(Vector3, Vector3, Vector3)> Folds = new();
            // Triangles each way along the edge.
            internal readonly Dictionary<(Vector3, Vector3), int> Pinches = new();
        }

        // As drawn: every triangle has area, every edge has as many triangles one way as the other, and those are
        // exactly one each way and face the way the clay's normals at their corners do, except at the whole surface's
        // own few flaws. A lighter mesh may keep those, but adds none and adds to none.
        internal static Flaws AssertSolid(Mesh mesh, Flaws whole)
        {
            var found = new Flaws();
            var problems = Problems(mesh, whole, found);
            Assert.IsEmpty(problems, string.Join("\n", problems));
            return found;
        }

        internal static void AssertSolid(Mesh mesh)
        {
            AssertSolid(mesh, null);
        }

        private static List<string> Problems(Mesh mesh, Flaws whole, Flaws found)
        {
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var indices = mesh.triangles;
            var problems = new List<string>();
            if (indices.Length == 0)
            {
                problems.Add("No triangles");
            }
            var edges = new Dictionary<(int, int), (int, int)>();
            for (var t = 0; t < indices.Length; t += 3)
            {
                var (a, b, c) = (indices[t], indices[t + 1], indices[t + 2]);
                var cross = math.cross((double3)(float3)vertices[b] - (float3)vertices[a],
                    (double3)(float3)vertices[c] - (float3)vertices[a]);
                if (math.length(cross) <= 1e-12)
                {
                    problems.Add($"Triangle {t / 3} has no area: {vertices[a]} {vertices[b]} {vertices[c]}");
                }
                var facing = (double3)(float3)(normals[a] + normals[b] + normals[c]);
                if (math.dot(cross, facing) <= 0)
                {
                    var fold = Fold(vertices[a], vertices[b], vertices[c]);
                    found.Folds.Add(fold);
                    if (whole != null && !whole.Folds.Contains(fold))
                    {
                        problems.Add($"Triangle {t / 3} at {vertices[a]} faces into the clay where the whole surface did not");
                    }
                }
                foreach (var (from, to) in new[] { (a, b), (b, c), (c, a) })
                {
                    var key = (math.min(from, to), math.max(from, to));
                    edges.TryGetValue(key, out var count);
                    edges[key] = (count.Item1 + (from < to ? 1 : 0), count.Item2 + (from < to ? 0 : 1));
                }
            }
            foreach (var (edge, count) in edges)
            {
                if (count.Item1 != count.Item2)
                {
                    problems.Add($"Edge {edge} has more triangles one way than the other: {count}");
                    continue;
                }
                if (count.Item1 == 1)
                {
                    continue;
                }
                var (from, to) = (vertices[edge.Item1], vertices[edge.Item2]);
                var pinch = Before(from, to) ? (from, to) : (to, from);
                found.Pinches[pinch] = count.Item1;
                if (whole != null && (!whole.Pinches.TryGetValue(pinch, out var had) || had != count.Item1))
                {
                    problems.Add($"Edge {edge} at {from} is pinched between {2 * count.Item1} triangles where the whole " +
                        $"surface had {2 * had}");
                }
            }
            if (found.Folds.Count + found.Pinches.Count > indices.Length / 3 / 100)
            {
                problems.Add($"{found.Folds.Count} folds and {found.Pinches.Count} pinches in {indices.Length / 3} triangles");
            }
            return problems;
        }
        private static bool Before(Vector3 x, Vector3 y)
        {
            return x.x < y.x || x.x == y.x && (x.y < y.y || x.y == y.y && x.z < y.z);
        }

        // The same triangle, wound the same way, whichever corner comes first.
        private static (Vector3, Vector3, Vector3) Fold(Vector3 a, Vector3 b, Vector3 c)
        {
            return Before(a, b) && Before(a, c) ? (a, b, c) : Before(b, c) ? (b, c, a) : (c, a, b);
        }

        private static void AssertInsideBounds(Mesh mesh)
        {
            foreach (var bounds in new[] { mesh.bounds, mesh.GetSubMesh(0).bounds })
            {
                // Bounds keep a centre and extents, which may round the corners by a float step.
                var (low, high) = (bounds.min - Vector3.one * 1e-5f, bounds.max + Vector3.one * 1e-5f);
                foreach (var vertex in mesh.vertices)
                {
                    Assert.IsTrue(math.all((float3)vertex >= (float3)low & (float3)vertex <= (float3)high),
                        $"{vertex} is outside {bounds.min} to {bounds.max}");
                }
            }
        }

        // Vertices minus edges plus triangles.
        private static int Euler(Mesh mesh)
        {
            var indices = mesh.triangles;
            var edges = new HashSet<(int, int)>();
            for (var i = 0; i < indices.Length; i++)
            {
                var (a, b) = (indices[i], indices[i % 3 == 2 ? i - 2 : i + 1]);
                edges.Add((math.min(a, b), math.max(a, b)));
            }
            return mesh.vertexCount - edges.Count + indices.Length / 3;
        }

        private static float Percentile(List<float> sorted, float share)
        {
            return sorted[(int)math.min(sorted.Count - 1, share * sorted.Count)];
        }

        internal static bool Reducing(ClaySurface surface)
        {
            return Hidden(surface, "_reducing");
        }

        internal static bool Building(ClaySurface surface)
        {
            return Hidden(surface, "_building");
        }

        private static bool Hidden(ClaySurface surface, string name)
        {
            var field = typeof(ClaySurface).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field, name);
            return (bool)field.GetValue(surface);
        }

        // One triangle on the last of these vertices, packed as the surface packs.
        private static void Write(Mesh mesh, int count)
        {
            using var vertices = new NativeList<float3>(count, Allocator.TempJob);
            using var normals = new NativeList<float3>(count, Allocator.TempJob);
            using var owners = new NativeList<int>(count, Allocator.TempJob);
            using var weights = new NativeList<float>(count, Allocator.TempJob);
            using var indices = new NativeList<int>(3, Allocator.TempJob);
            for (var i = 0; i < count; i++)
            {
                vertices.Add(new float3(i % 256, i / 256, 0) * 0.01f);
                normals.Add(new float3(0, 0, -1));
                owners.Add(0);
                weights.Add(1);
            }
            indices.Add(0);
            indices.Add(count - 2);
            indices.Add(count - 1);
            ClaySurface.Write(mesh, vertices, normals, owners, weights, indices);
        }

        // Closed wedges around the edge from the origin to (0, 0, 1), each a tetrahedron facing outwards.
        private static Mesh Wedges(int count)
        {
            var vertices = new List<Vector3> { Vector3.zero, Vector3.forward };
            var normals = new List<Vector3> { Vector3.back, Vector3.forward };
            var triangles = new List<int>();
            for (var i = 0; i < count; i++)
            {
                var first = vertices.Count;
                foreach (var angle in new[] { i * 120f, i * 120f + 60 })
                {
                    var side = Quaternion.Euler(0, 0, angle) * Vector3.right;
                    vertices.Add(side + Vector3.forward * 0.5f);
                    normals.Add(side);
                }
                var corners = new[] { 0, 1, first, first + 1 };
                var middle = (vertices[0] + vertices[1] + vertices[first] + vertices[first + 1]) / 4;
                foreach (var (a, b, c) in new[] { (0, 1, 2), (0, 1, 3), (0, 2, 3), (1, 2, 3) })
                {
                    var (p, q, r) = (corners[a], corners[b], corners[c]);
                    var outwards = Vector3.Dot(Vector3.Cross(vertices[q] - vertices[p], vertices[r] - vertices[p]), vertices[p] - middle) > 0;
                    triangles.AddRange(outwards ? new[] { p, q, r } : new[] { p, r, q });
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        private static ShipBlueprint Bare()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            return ship;
        }

        internal static ClayField TwoTanks()
        {
            var ship = Bare();
            foreach (var x in new[] { 0.7124f, 1.7876f })
            {
                var tank = ShipLaunchTests.Part("tank.standard", new Vector3(x, 0.9324f, 0.9324f));
                tank.Join = ClayJoin.Hard;
                ship.Parts.Add(tank);
            }
            var field = ShipClay.Build(ship);
            // Exactly here, whatever offset a part gives its piece.
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                var piece = field.Pieces[i];
                piece.Center = new float3(i == 0 ? 0.7124f : 1.7876f, 0.9324f, 0.9324f);
                piece.Rotation = quaternion.identity;
                field.Pieces[i] = piece;
            }
            return field;
        }

        // Out where half precision is coarsest.
        internal static ClayField FarBooster(bool upright)
        {
            var ship = Bare();
            ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(2.79086f, 2, 2.75f),
                upright ? Quaternion.Euler(0, 0, 90) : Quaternion.identity));
            return ShipClay.Build(ship);
        }

        // Two boosters a hair apart, so the soft clay between them is a thin neck.
        internal static ClayField NarrowMelt()
        {
            var ship = Bare();
            ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(0.75f, -0.13f, 0.63f)));
            ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(0.75f, -0.13f, -0.63f)));
            return ShipClay.Build(ship);
        }

        internal static ClayField BoosterAndTank(ClayJoin join)
        {
            var ship = Bare();
            ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(0.55f, -0.13f, 1.84f)));
            var tank = ShipLaunchTests.Part("tank.standard", new Vector3(-0.6f, -0.13f, 1.84f));
            tank.Join = join;
            ship.Parts.Add(tank);
            return ShipClay.Build(ship);
        }

        // The closest point of a mesh to any point, from triangles sorted into cells.
        private sealed class Proximity
        {
            private const float Cell = 0.1f;
            private readonly Vector3[] _vertices;
            private readonly int[] _indices;
            private readonly float[] _paint;
            private readonly Dictionary<int3, List<int>> _cells = new();

            internal Proximity(Mesh mesh, ClayField field)
            {
                _vertices = mesh.vertices;
                _indices = mesh.triangles;
                using var data = Mesh.AcquireReadOnlyMeshData(mesh);
                var packed = data[0].GetVertexData<ClayVertex>();
                _paint = new float[packed.Length];
                for (var v = 0; v < packed.Length; v++)
                {
                    _paint[v] = Signed(packed[v].Weight, packed[v].Piece, field);
                }
                for (var t = 0; t < _indices.Length; t += 3)
                {
                    var (a, b, c) = Corners(t);
                    var low = (int3)math.floor(math.min(a, math.min(b, c)) / Cell);
                    var high = (int3)math.floor(math.max(a, math.max(b, c)) / Cell);
                    var size = high - low + 1;
                    for (var i = 0; i < size.x * size.y * size.z; i++)
                    {
                        var cell = low + new int3(i % size.x, i / size.x % size.y, i / (size.x * size.y));
                        if (!_cells.TryGetValue(cell, out var list))
                        {
                            _cells[cell] = list = new List<int>();
                        }
                        list.Add(t);
                    }
                }
            }

            // Vertices, the middles of triangles and of their edges.
            internal List<float3> Samples()
            {
                var samples = new List<float3>();
                foreach (var vertex in _vertices)
                {
                    samples.Add(vertex);
                }
                for (var t = 0; t < _indices.Length; t += 3)
                {
                    var (a, b, c) = Corners(t);
                    samples.Add((a + b + c) / 3);
                    samples.Add((a + b) / 2);
                    samples.Add((b + c) / 2);
                    samples.Add((c + a) / 2);
                }
                return samples;
            }

            // The middle of each triangle, with the paint shown there: interpolated, then smoothed, as the shader does.
            internal List<(float3, float)> Centres()
            {
                var centres = new List<(float3, float)>();
                for (var t = 0; t < _indices.Length; t += 3)
                {
                    var (a, b, c) = Corners(t);
                    var paint = Shown((_paint[_indices[t]] + _paint[_indices[t + 1]] + _paint[_indices[t + 2]]) / 3);
                    centres.Add(((a + b + c) / 3, paint));
                }
                return centres;
            }

            // Sorted distances. Anything farther than a cell counts as a cell.
            internal List<float> Distances(List<float3> points)
            {
                var distances = new float[points.Count];
                System.Threading.Tasks.Parallel.For(0, distances.Length, i => distances[i] = Nearest(points[i], out _));
                Array.Sort(distances);
                return new List<float>(distances);
            }

            internal float Nearest(float3 point, out float paint)
            {
                var best = Cell;
                paint = float.NaN;
                var home = (int3)math.floor(point / Cell);
                for (var i = 0; i < 27; i++)
                {
                    if (!_cells.TryGetValue(home + new int3(i % 3, i / 3 % 3, i / 9) - 1, out var list))
                    {
                        continue;
                    }
                    foreach (var t in list)
                    {
                        var (a, b, c) = Corners(t);
                        var weights = Closest(point, a, b, c);
                        var distance = math.distance(point, weights.x * a + weights.y * b + weights.z * c);
                        if (distance < best)
                        {
                            best = distance;
                            paint = Shown(math.dot(weights, new float3(_paint[_indices[t]], _paint[_indices[t + 1]], _paint[_indices[t + 2]])));
                        }
                    }
                }
                return best;
            }

            private (float3, float3, float3) Corners(int t)
            {
                return (_vertices[_indices[t]], _vertices[_indices[t + 1]], _vertices[_indices[t + 2]]);
            }

            // Barycentric weights of the closest point of a triangle, after Ericson's Real-Time Collision Detection.
            private static float3 Closest(float3 p, float3 a, float3 b, float3 c)
            {
                var (ab, ac, ap) = (b - a, c - a, p - a);
                var (d1, d2) = (math.dot(ab, ap), math.dot(ac, ap));
                if (d1 <= 0 && d2 <= 0)
                {
                    return new float3(1, 0, 0);
                }
                var bp = p - b;
                var (d3, d4) = (math.dot(ab, bp), math.dot(ac, bp));
                if (d3 >= 0 && d4 <= d3)
                {
                    return new float3(0, 1, 0);
                }
                var vc = d1 * d4 - d3 * d2;
                if (vc <= 0 && d1 >= 0 && d3 <= 0)
                {
                    var v = d1 / (d1 - d3);
                    return new float3(1 - v, v, 0);
                }
                var cp = p - c;
                var (d5, d6) = (math.dot(ab, cp), math.dot(ac, cp));
                if (d6 >= 0 && d5 <= d6)
                {
                    return new float3(0, 0, 1);
                }
                var vb = d5 * d2 - d1 * d6;
                if (vb <= 0 && d2 >= 0 && d6 <= 0)
                {
                    var w = d2 / (d2 - d6);
                    return new float3(1 - w, 0, w);
                }
                var va = d3 * d6 - d5 * d4;
                if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
                {
                    var w = (d4 - d3) / (d4 - d3 + (d5 - d6));
                    return new float3(0, 1 - w, w);
                }
                var denominator = 1 / (va + vb + vc);
                var (vv, ww) = (vb * denominator, vc * denominator);
                return new float3(1 - vv - ww, vv, ww);
            }
        }

        private static int Pieces(Mesh mesh)
        {
            var roots = new int[mesh.vertexCount];
            for (var i = 0; i < roots.Length; i++)
            {
                roots[i] = i;
            }
            var indices = mesh.triangles;
            for (var i = 0; i < indices.Length; i += 3)
            {
                var root = Root(roots, indices[i]);
                roots[Root(roots, indices[i + 1])] = root;
                roots[Root(roots, indices[i + 2])] = root;
            }
            var count = 0;
            for (var i = 0; i < roots.Length; i++)
            {
                count += roots[i] == i ? 1 : 0;
            }
            return count;
        }

        private static int Root(int[] roots, int index)
        {
            while (roots[index] != index)
            {
                roots[index] = roots[roots[index]];
                index = roots[index];
            }
            return index;
        }

        internal static void WithLight(in ClayField field, Action<Mesh> check)
        {
            var mesh = new Mesh();
            var surface = new ClaySurface();
            try
            {
                surface.Finish(mesh, field, true);
                check(mesh);
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // The whole surface, as shown while a part is dragged.
        internal static void WithWhole(in ClayField field, Action<Mesh> check)
        {
            var mesh = new Mesh();
            var surface = new ClaySurface();
            try
            {
                var dirty = surface.Update(mesh, field, true, float.PositiveInfinity);
                Await(surface, mesh, field, ref dirty, () => surface.Drawn, float.PositiveInfinity);
                surface.ShowWhole(mesh);
                check(mesh);
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // What is drawn: the units while parts are edited, the mesh otherwise.
        internal static string Shown(ClaySurface surface, Mesh mesh)
        {
            if (!surface.ShowingUnits)
            {
                return mesh.vertexCount == 0 ? "" : BigShipTests.Fingerprint(mesh);
            }
            var prints = new List<string> { "units" };
            for (var i = 0; i < surface.Units; i++)
            {
                var unit = surface.UnitMesh(i);
                prints.Add(unit.vertexCount == 0 ? "" : BigShipTests.Fingerprint(unit));
            }
            return string.Join(" ", prints);
        }

        internal static int ShownVertices(ClaySurface surface, Mesh mesh)
        {
            if (!surface.ShowingUnits)
            {
                return mesh.vertexCount;
            }
            var vertices = 0;
            for (var i = 0; i < surface.Units; i++)
            {
                vertices += surface.UnitMesh(i).vertexCount;
            }
            return vertices;
        }

        private static void Await(ClaySurface surface, Mesh mesh, in ClayField field, ref bool dirty, Func<bool> done,
            float rest = ClaySurface.Rest)
        {
            var clock = Stopwatch.StartNew();
            while (!done())
            {
                Assert.Less(clock.Elapsed.TotalSeconds, 60, "The clay surface was not built");
                JobHandle.ScheduleBatchedJobs();
                System.Threading.Thread.Yield();
                dirty = surface.Update(mesh, field, dirty, rest);
            }
        }

        // A ball of triangles about as long as the cells of the surface, made lighter, within a budget if one is given.
        // Returns the vertices left, and uploads them if given a mesh.
        private static int Reduce(float radius, int divisions, out int input, int budget = 0, Mesh result = null,
            Func<float3, (int, float)> paint = null)
        {
            var (vertices, indices) = Ball(divisions);
            using var points = new NativeList<float3>(Allocator.TempJob);
            using var normals = new NativeList<float3>(Allocator.TempJob);
            using var owners = new NativeList<int>(Allocator.TempJob);
            using var weights = new NativeList<float>(Allocator.TempJob);
            using var triangles = new NativeList<int>(Allocator.TempJob);
            foreach (var direction in vertices)
            {
                points.Add(direction * radius);
                normals.Add(direction);
                var (owner, weight) = paint?.Invoke(direction) ?? (0, 1);
                owners.Add(owner);
                weights.Add(weight);
            }
            foreach (var index in indices)
            {
                triangles.Add(index);
            }
            input = points.Length;
            new ClayReductionJob
            {
                Error = ClaySurface.Tolerance, Facing = ClaySurface.Facing, Budget = budget, Vertices = points, Normals = normals,
                Owners = owners, Weights = weights, Indices = triangles
            }.Run();
            if (result != null)
            {
                ClaySurface.Write(result, points, normals, owners, weights, triangles);
            }
            return points.Length;
        }

        // An icosahedron with each triangle split in four, again and again, pushed out onto the unit sphere.
        private static (List<float3>, List<int>) Ball(int divisions)
        {
            var t = (1 + math.sqrt(5f)) / 2;
            var vertices = new List<float3>();
            foreach (var corner in new[]
                     {
                         new float3(-1, t, 0), new float3(1, t, 0), new float3(-1, -t, 0), new float3(1, -t, 0),
                         new float3(0, -1, t), new float3(0, 1, t), new float3(0, -1, -t), new float3(0, 1, -t),
                         new float3(t, 0, -1), new float3(t, 0, 1), new float3(-t, 0, -1), new float3(-t, 0, 1)
                     })
            {
                vertices.Add(math.normalize(corner));
            }
            var indices = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };
            for (var d = 0; d < divisions; d++)
            {
                indices = Split(vertices, indices);
            }
            return (vertices, indices);
        }

        private static List<int> Split(List<float3> vertices, List<int> indices)
        {
            var middles = new Dictionary<(int, int), int>();
            var split = new List<int>();
            for (var i = 0; i < indices.Count; i += 3)
            {
                var a = indices[i];
                var b = indices[i + 1];
                var c = indices[i + 2];
                var ab = Middle(vertices, middles, a, b);
                var bc = Middle(vertices, middles, b, c);
                var ca = Middle(vertices, middles, c, a);
                split.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            return split;
        }

        private static int Middle(List<float3> vertices, Dictionary<(int, int), int> middles, int a, int b)
        {
            var key = (math.min(a, b), math.max(a, b));
            if (!middles.TryGetValue(key, out var middle))
            {
                middle = vertices.Count;
                vertices.Add(math.normalize(vertices[a] + vertices[b]));
                middles[key] = middle;
            }
            return middle;
        }
    }
}
