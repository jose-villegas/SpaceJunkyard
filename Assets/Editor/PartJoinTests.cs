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
            Assert.AreEqual(loose, ShipLaunchTests.Inspect(ship).Loose);
            ship.Parts.Reverse(1, 2);
            var swapped = loose & 0b001 | (loose & 0b010) << 1 | (loose & 0b100) >> 1;
            Assert.AreEqual(swapped, ShipLaunchTests.Inspect(ship).Loose, "Listed the other way round");
        }

        [Test]
        public void ASoftPartWhoseOnlyNeighbourIsHardIsLooseUntilTheyTouch()
        {
            var ship = Chain(out var first, out var second);
            first.Join = ClayJoin.Hard;
            first.Position.z -= Gap + 0.02f;
            second.Position.z -= Gap + 0.02f;
            Assert.AreEqual(0b100u, ShipLaunchTests.Inspect(ship).Loose);
            second.Position -= Outward * (Gap + 0.02f);
            Assert.AreEqual(0u, ShipLaunchTests.Inspect(ship).Loose);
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
                Assert.IsTrue(ShipBlueprintFile.TrySave(path, ship, catalog, out var error), error);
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
            Assert.AreEqual(true, draft.IsSoft(-1));
            Assert.AreEqual(800, draft.Specs.Price);
            draft.Undo();
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint));

            var wings = draft.Blueprint.Parts.FindIndex(part => part.Id == "solar.wings");
            var revision = draft.Revision;
            Assert.IsNull(draft.IsSoft(0));
            Assert.IsNull(draft.IsSoft(wings));
            draft.ToggleJoin(0);
            draft.ToggleJoin(wings);
            Assert.AreEqual(revision, draft.Revision);
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint));
        }

        [Test]
        public void NewPartsFollowTheDefaultThatResetKeeps()
        {
            var draft = ShipDraftTests.Draft();
            draft.ToggleJoin(-1);
            Assert.IsTrue(draft.TryAdd("tank.standard", Vector3.zero));
            Assert.IsTrue(draft.TryAdd("solar.wings", Vector3.zero));
            Assert.AreEqual(ClayJoin.Hard, draft.Blueprint.Parts[1].Join);
            Assert.AreEqual(ClayJoin.Soft, draft.Blueprint.Parts[2].Join, "Wings have no join");
            draft.ToggleJoin(-1);
            Assert.AreEqual(ClayJoin.Hard, draft.Blueprint.Parts[1].Join, "Parts on the ship keep theirs");
            draft.Undo();
            draft.Reset();
            Assert.AreEqual(1, draft.Blueprint.Parts.Count);
            Assert.AreEqual(false, draft.IsSoft(-1));
            draft.Undo();
            Assert.AreEqual(3, draft.Blueprint.Parts.Count);
            Assert.AreEqual(false, draft.IsSoft(-1));
            draft.Undo();
            draft.Undo();
            draft.Undo();
            Assert.AreEqual(true, draft.IsSoft(-1));
            Assert.IsFalse(draft.CanUndo);
        }

        [Test]
        public void AJoinChangesTheShipButTheDefaultDoesNot()
        {
            var draft = new ShipDraft(ShipBlueprintTests.Catalog(), ShipBlueprintTests.Mochi());
            draft.ToggleJoin(-1);
            Assert.IsFalse(draft.Changed);
            draft.ToggleJoin(1);
            Assert.IsTrue(draft.Changed);
            draft.ToggleJoin(1);
            Assert.IsFalse(draft.Changed, "Back to how it arrived");
        }

        [Test]
        public void AJoinTakesNoRoomFromOtherPieces()
        {
            Assert.AreEqual(32, UnsafeUtility.SizeOf<ClayPiece>());
            Assert.GreaterOrEqual(new FixedList512Bytes<ClayPiece>().Capacity, 15);
        }

        private static ClayPiece Piece(ShipPart part)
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
