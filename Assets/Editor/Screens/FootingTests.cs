using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // How parts stand on the clay: their pivot or an end on the surface, and out of it the way they were made. A wing has its
    // mast straight out and its folded pleats on top.
    public class FootingTests
    {
        private static readonly string[] Long =
        {
            ShipClay.Booster, ShipClay.Tank, "collector.scoop", "hold.standard", "hold.large", "frame.beam"
        };

        [TestCaseSource(nameof(Long))]
        public void ALongPartStandsOnItsFlankOrAnEnd(string id)
        {
            var footing = new Footing();
            PartLibrary.TryFindStand(id, out var stand);
            // Side, below, corner and slope, then the tail, where only an end can reach.
            foreach (var spot in new float3[] { new(0.3f, -0.14f, 3), new(0.3f, -0.14f, -3), new(0.3f, -3, 0), new(0.3f, -2, 2.2f), new(4, -0.14f, 0) })
            {
                var stance = Stance.New(stand);
                var pose = footing.At(spot, ref stance, stand);
                Assert.IsTrue(footing.TryTouch(pose, stand, out var foot), $"{spot}");
                Assert.AreEqual(spot.x < 1 ? stand.Pivot : stand.End(0), foot, $"{spot}");
                Assert.AreEqual(0, ShipSolid.Hull.Distance(Ship(pose, foot)), 0.01f, $"{spot}");
                Assert.Greater(math.dot(math.rotate(pose.rotation, stand.Front), math.left()), 0.999f, $"{spot}: along the ship");
                var home = pose;
                Assert.IsTrue(footing.TrySeat(Piece(id), stance, stand, ref pose), $"{spot}");
                Assert.AreEqual(home, pose, $"{spot}: nothing to correct");
            }
        }

        // From the side to behind the tail.
        [TestCaseSource(nameof(Long))]
        public void ALongPartSlidesRoundTheCornerWithoutAJump(string id)
        {
            var footing = new Footing();
            PartLibrary.TryFindStand(id, out var stand);
            foreach (var y in new[] { -0.14f, 0.3f, -0.6f })
            {
                var stance = Stance.New(stand);
                Pose? last = null;
                for (var i = 0; i <= 100; i++)
                {
                    var angle = math.radians(90 - 0.9f * i);
                    var pose = footing.At(new float3(1.1f + 3 * math.cos(angle), y, 3 * math.sin(angle)), ref stance, stand);
                    if (last is { } before)
                    {
                        Assert.Less(Vector3.Distance(before.position, pose.position), 0.08f, $"{y}, step {i}");
                        Assert.Less(Quaternion.Angle(before.rotation, pose.rotation), 3, $"{y}, step {i}");
                    }
                    last = pose;
                    Assert.IsTrue(footing.TrySeat(Piece(id), stance, stand, ref pose), $"{y}, step {i}");
                }
            }
        }

        // The left side of a ship is built like the right one.
        [TestCaseSource(nameof(Long))]
        public void AMirroredPlaceGivesTheMirrorImage(string id)
        {
            PartLibrary.TryFindStand(id, out var stand);
            foreach (var spot in new float3[] { new(0.3f, -0.3f, 2), new(0.6f, -2, 1.4f), new(3, 0.1f, 1.5f) })
            {
                var one = new Footing().At(spot, Quaternion.identity, stand);
                var other = new Footing().At(spot * new float3(1, 1, -1), Quaternion.identity, stand);
                Assert.Less(Vector3.Distance(Vector3.Scale(one.position, new Vector3(1, 1, -1)), other.position), 0.002f, $"{spot}");
                var turn = one.rotation;
                Assert.Less(Quaternion.Angle(new Quaternion(-turn.x, -turn.y, turn.z, turn.w), other.rotation), 0.2f, $"{spot}");
            }
        }

        // Taken up and put back it is where it was, however it was turned.
        [TestCase(ShipClay.Booster, 0.55f, -0.13f, 1.84f, 90, 0)]
        [TestCase(ShipClay.Tank, -0.2f, -0.75f, 0, 0, 0)]
        [TestCase("collector.scoop", -2.2f, -0.45f, 0, 0, 0)]
        [TestCase("frame.beam", 0.3f, -0.14f, 2.38f, 0, 90)]
        [TestCase("frame.beam", 0.3f, -0.14f, 1.39f, 20, 25)]
        public void APartThatIsHeldKeepsItsPlaceDepthAndTurn(string id, float x, float y, float z, float roll, float yaw)
        {
            var footing = new Footing();
            PartLibrary.TryFindStand(id, out var stand);
            var pose = new Pose(new Vector3(x, y, z), Quaternion.Euler(roll, yaw, 0));
            var stance = footing.Hold(pose, stand);
            footing.TryTouch(pose, stand, out var foot);
            var back = footing.At(Ship(pose, foot), ref stance, stand);
            Assert.Less(Vector3.Distance(pose.position, back.position), 0.005f);
            Assert.Less(Quaternion.Angle(pose.rotation, back.rotation), 0.2f);
        }

        // An engine only rolls. Anything else that the player turned off the ship's length turns with the clay.
        [Test]
        public void ABeamThatStandsOutKeepsStandingOut()
        {
            foreach (var (id, turns) in new[] { ("frame.beam", true), (ShipClay.Booster, false) })
            {
                PartLibrary.TryFindStand(id, out var stand);
                var pose = new Pose(new Vector3(0.3f, -0.14f, 2.38f), Quaternion.Euler(0, 90, 0));
                var stance = new Footing().Hold(pose, stand);
                var below = new Footing().At(new float3(0.3f, -3, 0), ref stance, stand);
                var along = math.rotate(below.rotation, math.right());
                Assert.Greater(math.abs(turns ? along.y : along.z), 0.99f, id);
            }
        }

        [Test]
        public void AnEngineNeverStandsOnItsFlame()
        {
            PartLibrary.TryFindStand(ShipClay.Booster, out var stand);
            var stance = Stance.New(stand);
            var pose = new Footing().At(new float3(-4, -0.14f, 0), ref stance, stand);
            Assert.IsFalse(new Footing().TrySeat(Piece(ShipClay.Booster), stance, stand, ref pose));
        }

        [Test]
        public void APartThatIsTooDeepComesOut()
        {
            PartLibrary.TryFindStand(ShipClay.Tank, out var stand);
            var stance = Stance.New(stand);
            var pose = new Footing().At(new float3(0.3f, -0.14f, 3), ref stance, stand);
            var home = pose.position;
            pose.position -= new Vector3(0, 0, 0.6f);
            Assert.IsTrue(new Footing().TrySeat(Piece(ShipClay.Tank), stance, stand, ref pose));
            Assert.Greater(home.z - pose.position.z, 0.05f, "No farther than it has to");
            Assert.Less(home.z - pose.position.z, 0.6f);
        }

        // Out leaves the ship on every one of them, so none has a turn of its own.
        [Test]
        public void MochisBoostersAndTankStandAsTheyWouldByThemselves()
        {
            var count = 0;
            foreach (var part in ShipBlueprintTests.Mochi().Parts)
            {
                if (part.Id is not (ShipClay.Booster or ShipClay.Tank))
                {
                    continue;
                }
                PartLibrary.TryFindStand(part.Id, out var stand);
                var stance = new Footing().Hold(new Pose(part.Position, part.Rotation), stand);
                Assert.Less(Quaternion.Angle(Quaternion.identity, stance.Hand), 1, $"{part.Position}");
                count++;
            }
            Assert.AreEqual(3, count);
        }

        private static Vector3 Ship(Pose part, float3 point)
        {
            return part.position + part.rotation * point;
        }

        private static ClayPiece Piece(string id)
        {
            return PartJoinTests.Piece(ShipLaunchTests.Part(id, Vector3.zero));
        }

        [TestCase(-1.3f, -0.14f, 1.5f, 0, 0, 1)]
        [TestCase(-1.3f, -0.2f, -1.1f, 0, 0, -1)]
        [TestCase(0.5f, -1.2f, 0, 0, -1, 0)]
        [TestCase(-0.3f, -0.95f, 0.95f, 0, -0.82f, 0.57f)]
        public void AWingStandsStraightOutFromTheHull(float x, float y, float z, float outX, float outY, float outZ)
        {
            foreach (var turn in new[] { Quaternion.identity, Quaternion.Euler(70, 130, 20) })
            {
                var part = Stand(new Footing(), new Vector3(x, y, z), turn);
                var hinge = ShipLaunchTests.Mast(part).Hinge;
                Assert.AreEqual(0, ShipSolid.Hull.Distance(part.Position), 0.005f, "On the surface");
                Assert.Greater(math.dot(math.rotate(hinge.rot, new float3(0, 0, 1)), math.normalize(new float3(outX, outY, outZ))), 0.999f, "Straight out");
                Assert.IsTrue(outY == -1 || math.rotate(hinge.rot, new float3(0, 1, 0)).y > 0, "The pleats are on top");
            }
        }

        // Under the hull neither way round is better.
        [Test]
        public void UnderTheHullAWingStaysTheWayItWas()
        {
            foreach (var side in new[] { 0, 180 })
            {
                var was = Quaternion.Euler(0, side, 0) * Quaternion.Euler(180, 0, 0);
                Assert.Less(Quaternion.Angle(was, Stand(new Footing(), new Vector3(0.5f, -1.2f, 0), was).Rotation), 1, $"Turned by {side}");
            }
        }

        [Test]
        public void AWingStandsOnOtherPartsToo()
        {
            var beam = ShipLaunchTests.Part("frame.beam", new Vector3(3, -0.15f, 0));
            var part = Stand(new Footing { Clay = ShipClay.Alone(beam).Value }, new Vector3(3.2f, 0.2f, 0), Quaternion.identity);
            Assert.AreEqual(0, ShipClay.Alone(beam).Value.Distance(part.Position), 0.01f);
            Assert.Less(Vector3.Angle(Vector3.up, part.Rotation * Vector3.up), 5);
        }

        private static World.Ships.ShipPart Stand(in Footing footing, Vector3 place, Quaternion turn)
        {
            Assert.IsTrue(PartLibrary.TryFindStand(ShipClay.Wing, out var stand));
            var pose = footing.At(place, turn, stand);
            return ShipLaunchTests.Part(ShipClay.Wing, pose.position, pose.rotation);
        }
    }

    public partial class ShipyardTests
    {
        // A wing on the far side stays there, and touching one is no edit.
        [UnityTest]
        public IEnumerator AWingOnTheFarSideStaysThere()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            var wing = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == ShipClay.Wing);
            var home = new Pose(Part(wing).Position, Part(wing).Rotation);
            // By its folded panels, as the ship hides its foot.
            var grip = home.position + new Vector3(0, 0.41f, 2.11f);
            var revision = _yard.Draft.Revision;
            HoldAndMove(grip, grip);
            Assert.AreEqual(revision, _yard.Draft.Revision, "Only touched");
            // No farther, as the hull bends from there on.
            var step = new Vector3(-0.1f, 0, 0);
            Touch(0, At(grip + step), TouchPhase.Moved);
            Touch(0, At(grip + step), TouchPhase.Ended);
            AssertStepped(home.position + step, Part(wing).Position, "Along the hull");
            Assert.Less(Quaternion.Angle(home.rotation, Part(wing).Rotation), 1, "Still straight out");
        }

        // What is tapped next never lands on a mast.
        [UnityTest]
        public IEnumerator TappedPartsKeepClearOfTheWings()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            foreach (var id in new[] { "tank.standard", "solar.wing", "hold.standard" })
            {
                LoadMochi();
                for (var i = 0; i < 6; i++)
                {
                    Tap(id);
                    Assert.IsFalse(ShipLaunchTests.Inspect(_yard.Draft.Blueprint).WingsBlocked, $"{id} {i}");
                }
            }
        }

        // Pulled out of the tray and along the ship, a wing turns with the clay under the finger.
        [UnityTest]
        public IEnumerator AWingFromTheTrayStandsOnTheClayUnderTheFinger()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var side = ShipLaunchTests.Wings(new Vector3(-1.3f, -0.14f, 0))[1];
            Drag(_root.Q("solar.wing").worldBound.center, At(side.Position));
            AssertStepped(side.Position, Part(1).Position, "Beside the hull");
            Assert.Less(Quaternion.Angle(side.Rotation, Part(1).Rotation), 3);

            // Onto the slope of the hull above it.
            var place = new Vector3(0.3f, 0.417f, -1.124f);
            yield return Settle();
            Drag(At(Part(1).Position), At(place));
            Assert.Less(Vector3.Distance(place, Part(1).Position), 0.15f);
            Assert.AreEqual(0, ShipSolid.Hull.Distance(Part(1).Position), 0.01f, "Never in or off the hull");
            Assert.Less(Vector3.Angle(new Vector3(0, 0.57f, -0.82f), Part(1).Rotation * Vector3.up), 8);
        }
    }
}
