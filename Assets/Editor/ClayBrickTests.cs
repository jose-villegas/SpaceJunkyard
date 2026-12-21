using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // The surface keeps what it built between edits and redoes only the bricks of samples that an edit reaches.
    public class ClayBrickTests
    {
        private static readonly string[] Modules =
            { "drive.booster", "tank.standard", "collector.scoop", "hold.standard", "hold.large" };

        // Moving, turning, adding, removing and rejoining parts on one surface always gives exactly what a fresh surface
        // gives for the same design, both the whole surface and the lighter one. An equality test: it holds whether or
        // not anything is kept between edits.
        [Test]
        public void AnyRunOfEditsEndsWithTheSameClayAsAFreshStart()
        {
            var random = new Unity.Mathematics.Random(7);
            var ship = BigShipTests.Full();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            var added = 0;
            var removed = 0;
            try
            {
                for (var edit = 0; edit < 45; edit++)
                {
                    var parts = ship.Parts;
                    var index = 1 + random.NextInt(parts.Count - 1);
                    switch (edit % 5)
                    {
                        case 0:
                        case 1:
                            parts[index].Position += (Vector3)random.NextFloat3(-0.3f, 0.3f);
                            parts[index].Position = math.clamp((float3)parts[index].Position, -ShipBlueprint.Reach, ShipBlueprint.Reach);
                            break;
                        case 2:
                            parts[index].Rotation = random.NextQuaternionRotation();
                            break;
                        case 3:
                            parts[index].Join = parts[index].Join == ClayJoin.Soft ? ClayJoin.Hard : ClayJoin.Soft;
                            break;
                        default:
                            // Removes and adds in turn, so the list both shrinks and grows again.
                            if (edit / 5 % 2 == 0 && parts.Count > 8 || parts.Count >= ShipBlueprint.MaxParts)
                            {
                                parts.RemoveAt(index);
                                removed++;
                            }
                            else
                            {
                                var part = ShipLaunchTests.Part(Modules[random.NextInt(Modules.Length)], random.NextFloat3(-2, 2),
                                    random.NextQuaternionRotation());
                                part.Join = random.NextBool() ? ClayJoin.Hard : ClayJoin.Soft;
                                parts.Insert(index, part);
                                added++;
                            }
                            break;
                    }
                    ship.Blend = edit == 30 ? 0.2f : ship.Blend;
                    AssertFresh(surface, mesh, ShipClay.Build(ship), $"Edit {edit}");
                }
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
            Assert.Greater(added, 2);
            Assert.Greater(removed, 2);
        }

        // Taking a part away frees the bricks around it and moves every later piece one place down, which changes who
        // paints the clay everywhere. Putting a part back takes freed bricks again instead of new ones.
        [Test]
        public void RemovingAndRestoringPartsReusesBricksAndRepaints()
        {
            var ship = BigShipTests.Full();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                AssertFresh(surface, mesh, ShipClay.Build(ship), "Start");
                var slots = 0;
                for (var round = 0; round < 3; round++)
                {
                    var active = surface.ActiveBricks;
                    // An early part, so every piece after it changes place, and a far one, so whole bricks go.
                    var early = ship.Parts[2];
                    var far = ship.Parts[^1];
                    ship.Parts.RemoveAt(ship.Parts.Count - 1);
                    ship.Parts.RemoveAt(2);
                    AssertFresh(surface, mesh, ShipClay.Build(ship), $"Removed, round {round}");
                    Assert.Less(surface.ActiveBricks, active, "The far part's bricks are freed");
                    ship.Parts.Insert(2, early);
                    ship.Parts.Add(far);
                    AssertFresh(surface, mesh, ShipClay.Build(ship), $"Restored, round {round}");
                    // The first round may still take a few new bricks; after that the freed ones are always enough.
                    if (round > 0)
                    {
                        Assert.AreEqual(slots, Slots(surface), $"Bricks reused, round {round}");
                    }
                    slots = Slots(surface);
                }
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }

        // The kept surface shows the same whole and lighter clay as a surface that starts from nothing.
        private static void AssertFresh(ClaySurface surface, Mesh mesh, in ClayField field, string step)
        {
            surface.Finish(mesh, field, true);
            var light = ClayGoldenTests.Hash(mesh);
            var whole = WholeOf(surface);
            var fresh = ClayGoldenTests.Hashes(field);
            Assert.AreEqual(fresh.Whole, whole, $"{step}: whole surface");
            Assert.AreEqual(fresh.Light, light, $"{step}: lighter mesh");
        }

        // Every slot the bricks ever took, in use or free.
        private static int Slots(ClaySurface surface)
        {
            return ShipBlueprintTests.Kept<NativeList<int3>>(surface, "_places").Length;
        }

        // The whole surface shown while a part is held also matches a fresh one after every step of a drag.
        [Test]
        public void EveryStepOfADragShowsTheSameWholeSurfaceAsAFreshStart()
        {
            var ship = BigShipTests.Full();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                for (var step = 0; step <= 12; step++)
                {
                    ship.Parts[3].Position = new Vector3(-1.35f + 0.1f * step, -0.2f, 1.6f - 0.05f * step);
                    var field = ShipClay.Build(ship);
                    var dirty = surface.Update(mesh, field, true, float.PositiveInfinity);
                    surface.Finish(mesh, field, dirty);
                    var held = WholeOf(surface);
                    var (fresh, _) = ClayGoldenTests.Hashes(field);
                    Assert.AreEqual(fresh, held, $"Step {step}");
                }
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }

        // One small drag step of a part near the middle of a full ship leaves most of the clay as it was.
        [TestCase(3)]
        [TestCase(8)]
        [TestCase(14)]
        public void ANudgeRemeshesOnlyTheBricksAroundThePart(int index)
        {
            var ship = BigShipTests.Full();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                surface.Finish(mesh, ShipClay.Build(ship), true);
                Assert.AreEqual(surface.ActiveBricks, surface.MeshedBricks, "A first build meshes every brick");
                ship.Parts[index].Position += new Vector3(0.25f, 0, 0);
                surface.Finish(mesh, ShipClay.Build(ship), true);
                TestContext.WriteLine($"{surface.MeshedBricks} of {surface.ActiveBricks} bricks meshed again");
                Assert.Greater(surface.MeshedBricks, 0);
                Assert.Less(surface.MeshedBricks, 0.4f * surface.ActiveBricks, "Only the bricks the part reaches");
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }

        // The whole surface of the latest edit, from a copy of the surface's own lists, without making it lighter.
        private static string WholeOf(ClaySurface surface)
        {
            var mesh = new Mesh();
            try
            {
                surface.ShowWhole(mesh);
                return ClayGoldenTests.Hash(mesh);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
