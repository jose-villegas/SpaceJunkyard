using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // The surface keeps what it built between edits and redoes only the bricks of samples that an edit reaches.
    public class ClayBrickTests
    {
        // Moving, turning, adding, removing and rejoining parts on one surface always gives exactly what a fresh surface
        // gives for the same design. An equality test: it holds whether or not anything is kept between edits.
        [Test]
        public void AnyRunOfEditsEndsWithTheSameClayAsAFreshStart()
        {
            var random = new Unity.Mathematics.Random(7);
            var ship = BigShipTests.Full();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                for (var edit = 0; edit < 40; edit++)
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
                            if (parts.Count > 8)
                            {
                                parts.RemoveAt(index);
                            }
                            else
                            {
                                parts.Add(ShipLaunchTests.Part("tank.standard", random.NextFloat3(-2, 2)));
                            }
                            break;
                    }
                    ship.Blend = edit == 30 ? 0.2f : ship.Blend;
                    var field = ShipClay.Build(ship);
                    surface.Finish(mesh, field, true);
                    var kept = ClayGoldenTests.Hash(mesh);
                    var (_, fresh) = ClayGoldenTests.Hashes(field);
                    Assert.AreEqual(fresh, kept, $"Edit {edit}");
                }
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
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
