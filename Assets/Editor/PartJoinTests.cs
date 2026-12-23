using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class PartJoinTests
    {
        // Too wide for parts that only touch, narrow enough for soft clay to fill.
        internal const float Gap = 0.15f;

        internal static readonly Vector3 Outward = new Vector3(-0.977f, 0, 0.78f).normalized;

        // Halfway across the gaps on either side of the first tank.
        internal static Vector3 Inner(ShipPart first)
        {
            return first.Position + Vector3.back * (0.55f + Gap / 2);
        }

        internal static Vector3 Outer(ShipPart first)
        {
            return first.Position + Vector3.left * 0.22f + Outward * (0.55f + Gap / 2);
        }

        // A hull with two tanks in a row beside it, each across a small gap from the last.
        internal static ShipBlueprint Chain(out ShipPart first, out ShipPart second)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            first = ShipLaunchTests.Part("tank.standard", new Vector3(0.7f, -0.14f, 1.27f + Gap + 0.55f));
            // Straight on would leave the workspace. Each tank has a spine of 0.22 either way along x.
            second = ShipLaunchTests.Part("tank.standard", first.Position + Vector3.left * 0.44f + Outward * (1.1f + Gap));
            ship.Parts.Add(first);
            ship.Parts.Add(second);
            return ship;
        }

        // The drawn result of every save from before parts had their own joins.
        [TestCase("", 0.48f)]
        [TestCase("\"Blend\":0.48,", 0.48f)]
        [TestCase("\"Blend\":0.2,", 0.2f)]
        [TestCase("\"Blend\":0,", 0)]
        public void OldDesignsKeepTheirExactShape(string saved, float blend)
        {
            var json = File.ReadAllText("Assets/Ships/Mochi.json").Replace("\"Name\"", saved + "\"Name\"");
            var ship = Parse(json);
            var field = ShipClay.Build(ship);
            Assert.AreEqual(5, field.Pieces.Length);
            var random = new Unity.Mathematics.Random(21);
            for (var i = 0; i < 4000; i++)
            {
                var point = random.NextFloat3(-3.5f, 3.5f);
                Assert.AreEqual(Fold(field, blend, _ => true, point), field.Distance(point), 1e-6f, $"{point}");
            }
            var hard = blend == 0;
            Assert.AreEqual(hard ? ClayJoin.Hard : ClayJoin.Soft, ship.Join, "New parts follow the old ship");
            foreach (var part in ship.Parts)
            {
                var join = hard && part.Id is not ("hull.command" or "solar.wings") ? ClayJoin.Hard : ClayJoin.Soft;
                Assert.AreEqual(join, part.Join, part.Id);
            }
        }

        [Test]
        public void AHardPartIsCrispWhereverItIsListed()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id == "solar.wings");
            var booster = ship.Parts[1];
            var hold = ship.Parts.Find(part => part.Id == "hold.standard");
            booster.Join = hold.Join = ClayJoin.Hard;
            var soft = ship.Parts.FindAll(part => part != booster && part != hold);
            var expected = ShipClay.Build(ship);
            ShipBlueprintTests.Measure(expected);
            var surface = Vertices(expected);
            var random = new Unity.Mathematics.Random(4);
            for (var a = 0; a <= soft.Count; a++)
            {
                for (var b = 0; b <= soft.Count + 1; b++)
                {
                    ship.Parts = new List<ShipPart>(soft);
                    ship.Parts.Insert(a, booster);
                    ship.Parts.Insert(b, hold);
                    var field = ShipClay.Build(ship);
                    for (var i = 0; i < 200; i++)
                    {
                        var point = random.NextFloat3(-3.2f, 3.2f);
                        var crisp = math.min(Piece(booster).Distance(point), Piece(hold).Distance(point));
                        var melted = Fold(field, ShipBlueprint.SoftBlend, piece => !piece.Hard, point);
                        Assert.AreEqual(math.min(melted, crisp), field.Distance(point), 1e-6f);
                        Assert.AreEqual(expected.Distance(point), field.Distance(point));
                    }
                    CollectionAssert.AreEqual(surface, Vertices(field), $"{a}, {b}");
                }
            }
        }

        [Test]
        public void AHardPartAtTheEdgeOfTheWorkspaceIsDrawnWhole()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts[1].Join = ClayJoin.Hard;
            ship.Parts[1].Position = ShipBlueprint.Reach;
            ship.Parts[1].Rotation = Quaternion.Euler(0, 0, 90);
            var bounds = ShipBlueprintTests.Measure(ShipClay.Build(ship));
            Assert.AreEqual(ship.Parts[1].Position.y + 1.34f, bounds.max.y, 0.03f);
            Assert.AreEqual(ship.Parts[1].Position.z + 0.655f, bounds.max.z, 0.03f);
        }

        [TestCase(ClayJoin.Soft, ClayJoin.Soft, 0u)]
        [TestCase(ClayJoin.Soft, ClayJoin.Hard, 0b100u)]
        [TestCase(ClayJoin.Hard, ClayJoin.Soft, 0b110u)]
        [TestCase(ClayJoin.Hard, ClayJoin.Hard, 0b110u)]
        public void OnlyTwoSoftSidesBridgeAGap(object inner, object outer, uint loose)
        {
            var ship = Chain(out var first, out var second);
            first.Join = (ClayJoin)inner;
            second.Join = (ClayJoin)outer;
            var field = ShipClay.Build(ship);
            Assert.AreEqual((loose & 0b10) != 0, field.Distance(Inner(first)) > 0, "Inner seam");
            Assert.AreEqual((loose & 0b100) != 0, field.Distance(Outer(first)) > 0, "Outer seam");
            Assert.AreEqual(loose, ShipLaunchTests.Inspect(ship).Loose.Mask);
            ship.Parts.Reverse(1, 2);
            var swapped = loose & 0b001 | (loose & 0b010) << 1 | (loose & 0b100) >> 1;
            Assert.AreEqual(swapped, ShipLaunchTests.Inspect(ship).Loose.Mask, "Listed the other way round");
        }

        [Test]
        public void ASoftPartWhoseOnlyNeighbourIsHardIsLooseUntilTheyTouch()
        {
            var ship = Chain(out var first, out var second);
            first.Join = ClayJoin.Hard;
            first.Position.z -= Gap + 0.02f;
            second.Position.z -= Gap + 0.02f;
            Assert.AreEqual(0b100u, ShipLaunchTests.Inspect(ship).Loose.Mask);
            second.Position -= Outward * (Gap + 0.02f);
            Assert.AreEqual(0u, ShipLaunchTests.Inspect(ship).Loose.Mask);
        }

        // Where the tank melts into the hull, the clay swells out to z 1.39. Alone, both end at 1.27.
        internal static ShipBlueprint Swollen(params ShipPart[] others)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            ship.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.14f, 0.72f)));
            ship.Parts.AddRange(others);
            return ship;
        }

        [TestCase(1.86f, 0u)]
        [TestCase(2, 0b100u)]
        public void AHardPartHoldsOnToMeltedClay(float z, uint loose)
        {
            var tank = ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.14f, z));
            tank.Join = ClayJoin.Hard;
            var ship = Swollen(tank);
            Assert.AreEqual(loose, ShipLaunchTests.Inspect(ship).Loose.Mask);
            ship.Parts.Reverse(1, 2);
            Assert.AreEqual(loose >> 1, ShipLaunchTests.Inspect(ship).Loose.Mask, "Listed the other way round");
        }

        [Test]
        public void ArmsOfTheWingsHoldOnToMeltedClay()
        {
            var ship = Swollen(ShipLaunchTests.Part("solar.wings", new Vector3(0, -0.14f, 0.41f)));
            Assert.AreEqual(0u, ShipLaunchTests.Inspect(ship).Loose.Mask);
            ship.Parts[2].Position.z = 0.55f;
            Assert.AreEqual(0b100u, ShipLaunchTests.Inspect(ship).Loose.Mask, "Out of reach");
            ship.Parts[2].Position.z = 0.41f;
            ship.Parts[1].Join = ClayJoin.Hard;
            Assert.AreEqual(0b100u, ShipLaunchTests.Inspect(ship).Loose.Mask, "Hard clay does not swell");
        }

        [Test]
        public void HardPartsAreAttachedExactlyWhereTheVisibleClayMeetsThem()
        {
            var random = new Unity.Mathematics.Random(31);
            var ids = new[] { "tank.standard", "drive.booster", "collector.scoop", "hold.standard", "hold.large" };
            var held = 0;
            var loose = 0;
            for (var i = 0; i < 150; i++)
            {
                // Low enough to stay clear of the deck and the fin.
                var part = ShipLaunchTests.Part(ids[i % ids.Length],
                    random.NextFloat3(new float3(-1.2f, -0.6f, 1.6f), new float3(1.2f, -0.1f, 2.7f)),
                    random.NextQuaternionRotation());
                part.Join = ClayJoin.Hard;
                var ship = Swollen(part);
                var clay = ShipClay.Build(Swollen());
                var closest = Closest(clay, Piece(part));
                var attached = ShipLaunchTests.Inspect(ship).Loose.Mask == 0;
                held += attached ? 1 : 0;
                loose += attached ? 0 : 1;
                Assert.IsFalse(attached && closest > 0.045f, $"{i}: {part.Id} floats {closest} away at {part.Position:F3}");
                Assert.IsFalse(!attached && closest < -0.02f, $"{i}: {part.Id} is {-closest} deep at {part.Position:F3}");
            }
            Assert.Greater(held, 20);
            Assert.Greater(loose, 20);
        }

        [TestCase("")]
        [TestCase("\"Blend\":0.2,")]
        [TestCase("\"Blend\":0,")]
        public void OldDesignsKeepTheirExactPaint(string saved)
        {
            var json = File.ReadAllText("Assets/Ships/Mochi.json").Replace("\"Name\"", saved + "\"Name\"");
            var field = ShipClay.Build(Parse(json));
            var random = new Unity.Mathematics.Random(8);
            for (var i = 0; i < 3000; i++)
            {
                var point = random.NextFloat3(-3.2f, 3.2f);
                var closest = field.Pieces[0];
                foreach (var piece in field.Pieces)
                {
                    closest = piece.Distance(point) < closest.Distance(point) ? piece : closest;
                }
                var hull = ClayPiece.RoundedBlock(point - ClayField.HullCenter, ClayField.HullBlock.xyz, ClayField.HullBlock.w);
                var weight = math.saturate(0.5f + 3 * (hull - closest.Distance(point)));
                var expected = new float4(closest.Local(point), closest.Shape == ClayShape.Booster ? weight : -weight);
                Assert.Less(math.cmax(math.abs(expected - field.PaintCoordinates(point))), 1e-5f, $"{point}");
            }
        }

        [Test]
        public void EachSurfaceOfAMixedShipWearsItsOwnPaint()
        {
            var ship = SeamBesideBooster(out var booster);
            var field = ShipClay.Build(ship);
            var seam = new float3(0, -0.14f, 1.39f);
            Assert.AreEqual(0, field.Distance(seam), 0.001f);
            Assert.Less(Piece(booster).Distance(seam), 0.07f);
            ship.Parts.Remove(booster);
            Assert.Less(math.cmax(math.abs(ShipClay.Build(ship).PaintCoordinates(seam) - field.PaintCoordinates(seam))), 1e-5f);

            var side = new float3(0.2f, -0.14f, 2.06f + 0.61f);
            Assert.AreEqual(0, field.Distance(side), 0.001f);
            var paint = field.PaintCoordinates(side);
            Assert.Less(math.distance(Piece(booster).Local(side), paint.xyz), 1e-5f);
            Assert.AreEqual(1, paint.w, "Full coverage, and the sign of a booster");
        }

        // A soft seam that a hard booster almost touches.
        internal static ShipBlueprint SeamBesideBooster(out ShipPart booster)
        {
            booster = ShipLaunchTests.Part("drive.booster", new Vector3(0, -0.14f, 2.06f));
            booster.Join = ClayJoin.Hard;
            return Swollen(booster);
        }

        [Test]
        public void JoinsOnPartsWithoutOneAreReadAsSoft()
        {
            var ship = ShipBlueprintTests.Mochi();
            // New parts go to the end of the list, so a replaced part must start there as well.
            var wings = ship.Parts.Find(part => part.Id == "solar.wings");
            ship.Parts.Remove(wings);
            ship.Parts.Add(wings);
            var clean = JsonUtility.ToJson(ship);
            ship.Parts[0].Join = wings.Join = ClayJoin.Hard;
            var loaded = Parse(JsonUtility.ToJson(ship));
            Assert.AreEqual(clean, JsonUtility.ToJson(loaded));

            // The same ship, launched and then opened for a refit.
            using var world = new Unity.Entities.World("Wings");
            var flying = world.EntityManager.CreateEntity();
            ShipDesign.Store(world.EntityManager, flying, loaded, 800);
            var draft = new ShipDraft(ShipBlueprintTests.Catalog(), ShipDesign.Read(world.EntityManager, flying, "Mochi"));
            draft.Remove(6);
            Assert.IsTrue(draft.Changed);
            Assert.IsTrue(draft.TryAdd("solar.wings", wings.Position));
            Assert.IsFalse(draft.Changed, "Identical wings are no change");
        }

        [Test]
        public void MixedDesignSurvivesSaveAndReopen()
        {
            var folder = Path.Combine(Path.GetTempPath(), "sj-joins-" + Guid.NewGuid().ToString("N"));
            try
            {
                var ship = ShipBlueprintTests.Mochi();
                ship.Parts[2].Join = ClayJoin.Hard;
                ship.Join = ClayJoin.Hard;
                var path = Path.Combine(folder, "draft.json");
                var catalog = ShipBlueprintTests.Catalog();
                Assert.IsTrue(ShipBlueprintFile.TrySave(path, ship, catalog, out _, out var error), error);
                Assert.IsTrue(ShipBlueprintFile.TryLoad(path, catalog, out var loaded, out error), error);
                Assert.AreEqual(JsonUtility.ToJson(ship), JsonUtility.ToJson(loaded));
                Assert.AreEqual(ClayJoin.Hard, loaded.Parts[2].Join);
                Assert.AreEqual(ClayJoin.Soft, loaded.Parts[1].Join);
                // Builds that know one blend for the whole ship refuse this file instead of flattening it.
                Assert.AreEqual(2, loaded.Version);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Test]
        public void SavesWithMissingOrDamagedJoins()
        {
            var good = JsonUtility.ToJson(ShipBlueprintTests.Harden(ShipBlueprintTests.Mochi()));
            StringAssert.Contains("\"Version\":2", good);
            Assert.AreEqual(ClayJoin.Hard, Parse(good).Parts[1].Join);
            // The old rule covers the whole ship, so joins that someone typed into an old file do not count.
            Assert.AreEqual(ClayJoin.Soft, Parse(good.Replace("\"Version\":2", "\"Version\":1")).Parts[1].Join);
            Assert.AreEqual(ClayJoin.Soft, Parse(good.Replace("\"Join\"", "\"Other\"")).Parts[1].Join, "Missing means soft");
            foreach (var damage in new[] { "2", "-1", "256" })
            {
                AssertRefused(good.Replace("\"Join\":1", "\"Join\":" + damage));
                AssertRefused(good.Replace("\"Join\":0,\"Parts\"", $"\"Join\":{damage},\"Parts\""));
            }
            var ship = ShipBlueprintTests.Mochi();
            ship.Blend = 0;
            // Soft parts that cannot melt would show the wrong state on the button.
            AssertRefused(JsonUtility.ToJson(ship));
        }

        [Test]
        public void EachToggleIsOneStepAndLeavesTheOtherPartsAlone()
        {
            var draft = ShipDraftTests.Draft(true);
            var before = JsonUtility.ToJson(draft.Blueprint);
            Assert.AreEqual(true, draft.IsSoft(1));
            draft.ToggleJoin(1);
            Assert.AreEqual(false, draft.IsSoft(1));
            Assert.AreEqual(true, draft.IsSoft(2));
            Assert.AreEqual(ClayJoin.Hard, draft.Blueprint.Join, "Remembered for the next part");
            Assert.AreEqual(800, draft.Specs.Price);
            draft.Undo();
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint));

            var wings = draft.Blueprint.Parts.FindIndex(part => part.Id == "solar.wings");
            var revision = draft.Revision;
            Assert.IsNull(draft.IsSoft(0));
            Assert.IsNull(draft.IsSoft(wings));
            draft.ToggleJoin(0);
            draft.ToggleJoin(wings);
            Assert.IsNull(draft.IsSoft(-1));
            draft.ToggleJoin(-1);
            Assert.AreEqual(revision, draft.Revision);
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint));
        }

        [Test]
        public void NewPartsStartWithTheLastChoiceThatResetKeeps()
        {
            var draft = ShipDraftTests.Draft();
            Assert.IsTrue(draft.TryAdd("tank.standard", Vector3.zero));
            Assert.AreEqual(ClayJoin.Soft, draft.Blueprint.Parts[1].Join, "Soft in a new design");
            draft.ToggleJoin(1);
            Assert.IsTrue(draft.TryAdd("tank.standard", Vector3.up));
            Assert.AreEqual(ClayJoin.Hard, draft.Blueprint.Parts[2].Join);
            Assert.IsTrue(draft.TryAdd("solar.wings", Vector3.zero));
            Assert.AreEqual(ClayJoin.Soft, draft.Blueprint.Parts[3].Join, "Wings have no join");
            Assert.IsTrue(draft.TryAdd("tank.standard", Vector3.down));
            Assert.AreEqual(ClayJoin.Hard, draft.Blueprint.Parts[4].Join, "And they do not change the choice");
            draft.Reset();
            Assert.AreEqual(1, draft.Blueprint.Parts.Count);
            Assert.AreEqual(ClayJoin.Hard, draft.Blueprint.Join);
            for (var i = 0; i < 4; i++)
            {
                draft.Undo();
            }
            Assert.AreEqual(2, draft.Blueprint.Parts.Count);
            Assert.AreEqual(false, draft.IsSoft(1));
            draft.Undo();
            Assert.AreEqual(true, draft.IsSoft(1));
            Assert.AreEqual(ClayJoin.Soft, draft.Blueprint.Join, "One step brings back both");
            draft.Undo();
            Assert.IsFalse(draft.CanUndo);
        }

        [Test]
        public void TheRememberedChoiceAloneIsNoChangeToTheShip()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Join = ClayJoin.Hard;
            var draft = new ShipDraft(ShipBlueprintTests.Catalog(), ship);
            draft.ToggleJoin(1);
            Assert.IsTrue(draft.Changed);
            draft.ToggleJoin(1);
            Assert.AreEqual(ClayJoin.Soft, draft.Blueprint.Join);
            Assert.IsFalse(draft.Changed, "Every part is back to how it arrived");
        }

        [Test]
        public void AJoinTakesNoRoomFromOtherPieces()
        {
            Assert.AreEqual(32, UnsafeUtility.SizeOf<ClayPiece>());
            Assert.GreaterOrEqual(new FixedList4096Bytes<ClayPiece>().Capacity, ClayField.MaxPieces);
        }

        // Least distance from the piece to a point that is in the clay, seen on a fine grid. Negative if they overlap.
        private static float Closest(in ClayField clay, in ClayPiece piece)
        {
            const float step = 0.04f;
            var extents = piece.Extents() + step;
            // The clay of these ships ends well before this.
            var end = math.min(extents.z, 1.5f - piece.Center.z);
            var closest = float.MaxValue;
            for (var x = -extents.x; x <= extents.x; x += step)
            {
                for (var y = -extents.y; y <= extents.y; y += step)
                {
                    for (var z = -extents.z; z <= end; z += step)
                    {
                        var point = piece.Center + new float3(x, y, z);
                        var gap = piece.Distance(point);
                        closest = gap < closest ? math.min(closest, math.max(clay.Distance(point), gap)) : closest;
                    }
                }
            }
            return closest;
        }

        internal static ClayPiece Piece(ShipPart part)
        {
            var ship = new ShipBlueprint();
            ship.Parts.Add(part);
            return ShipClay.Build(ship).Pieces[0];
        }

        // The smooth union that version 1 ships were modelled with, written out again on purpose.
        private static float Fold(in ClayField field, float blend, Func<ClayPiece, bool> include, float3 point)
        {
            var distance = ClayPiece.RoundedBlock(point - ClayField.HullCenter, ClayField.HullBlock.xyz, ClayField.HullBlock.w);
            foreach (var piece in field.Pieces)
            {
                if (include(piece))
                {
                    var next = piece.Distance(point);
                    var overlap = math.max(0, blend - math.abs(next - distance));
                    distance = math.min(distance, next) - (blend > 0 ? overlap * overlap / (4 * blend) : 0);
                }
            }
            return distance;
        }

        private static Vector3[] Vertices(in ClayField field)
        {
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var surface = new ClaySurface();
            try
            {
                surface.Finish(mesh, field, true);
                return mesh.vertices;
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        private static ShipBlueprint Parse(string json)
        {
            Assert.IsTrue(ShipBlueprintFile.TryParse(json, ShipBlueprintTests.Catalog(), out var ship, out var error), error);
            return ship;
        }

        private static void AssertRefused(string json)
        {
            Assert.IsFalse(ShipBlueprintFile.TryParse(json, ShipBlueprintTests.Catalog(), out _, out var error), json);
            Assert.IsNotEmpty(error);
        }
    }
}
