using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.Yard.Checks;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests.Yard.Checks
{
    // How open panels follow the Sun by rolling about their arm. The arm is z, and the blue faces look along y at first.
    public class SolarRollTests
    {
        private const float Step = 0.25f;
        // Seconds for one turn round the Earth in the parking orbit.
        private const float Turn = 990;

        // An arm to the side lies in the Sun's path, so twice in a turn the light changes sides.
        [TestCase(0)]
        [TestCase(180)]
        public void WingsAtTheSideRollOverInTenSecondsEachTimeTheSunCrossesThem(float heading)
        {
            var mount = quaternion.RotateY(math.radians(heading));
            var up = Seen(mount, math.up());
            var (roll, rolls, rolling) = (0f, 0, 0f);
            for (var time = 0f; time < 3 * Turn; time += Step)
            {
                var light = Seen(mount, Sun(time));
                var next = Open().Follow(roll, light, up, Step);
                var turned = Between(roll, next);
                Assert.LessOrEqual(turned, SolarAim.RollSpeed * Step + 1e-4f);
                if (time > Turn / 2)
                {
                    rolls += turned > 0 && rolling == 0 ? 1 : 0;
                    rolling = turned > 0 ? rolling + Step : 0;
                    Assert.Less(rolling, 10.5f, "Half a turn takes ten seconds");
                    Assert.Greater(math.dot(Face(next), up.xy), -0.01f, "Over the top");
                    Assert.IsTrue(turned > 0 || math.length(light.xy) < 0.14f || math.dot(Face(next), math.normalize(light.xy)) > 0.999f,
                        "The blue faces look to the Sun");
                }
                roll = next;
            }
            Assert.AreEqual(5, rolls);
        }

        [TestCase(-90)]
        [TestCase(-60)]
        [TestCase(-30)]
        public void OtherWingsFollowTheSunAllTheTime(float lean)
        {
            var mount = quaternion.RotateX(math.radians(lean));
            var folded = new SolarAim();
            var up = Seen(mount, math.up());
            var roll = folded.Follow(0, Seen(mount, Sun(0)), up, Step);
            for (var time = Step; time < 2 * Turn; time += Step)
            {
                var light = Seen(mount, Sun(time));
                var next = Open().Follow(roll, light, up, Step);
                Assert.Less(Between(roll, next), math.radians(0.8f) * Step, "Slowly");
                Assert.Greater(math.dot(Face(next), math.normalize(light.xy)), 0.9999f);
                roll = next;
            }
        }

        [Test]
        public void PanelsChooseTheirSideFoldedAndKeepItUntilTheyAreOpen()
        {
            var light = new float3(1, 0, 0);
            var folded = new SolarAim { Before = 0, Deployment = 0.1f };
            Assert.AreEqual(-math.PI / 2, folded.Follow(0.3f, light, math.up(), Step), 1e-5f);
            foreach (var (before, now) in new[] { (0.5f, 0.6f), (0.9f, 1), (1, 0.9f), (0.6f, 0.5f) })
            {
                Assert.AreEqual(0.3f, new SolarAim { Before = before, Deployment = now }.Follow(0.3f, light, math.up(), Step));
            }
            Assert.AreEqual(-math.PI / 2, new SolarAim { Before = 0, Deployment = 1 }.Follow(0.3f, light, math.up(), Step), 1e-5f, "Within one step");
        }

        // The Sun can change sides at any roll, also with the blue faces at the top, where both ways lead down.
        [Test]
        public void PanelsAlwaysReachTheSunWithoutTurningBack([Values(0, 45, 80)] float raised)
        {
            var up = math.rotate(quaternion.RotateX(math.radians(raised)), math.up());
            for (var start = -180; start < 180; start += 3)
            {
                for (var away = 150; away <= 210; away++)
                {
                    var target = math.radians(start + away);
                    var light = new float3(Face(target), 0);
                    var (roll, way) = (math.radians(start), 0f);
                    for (var time = 0f; time < 11; time += Step)
                    {
                        var next = Open().Follow(roll, light, up, Step);
                        var turned = math.sin(next - roll);
                        Assert.GreaterOrEqual(turned * way, -1e-6f, $"From {start} by {away} it turns back");
                        (roll, way) = (next, math.abs(turned) > 1e-3f ? turned : way);
                    }
                    Assert.Less(Between(roll, target), 0.001f, $"From {start} by {away}");
                }
            }
        }

        // A refit hangs new wings on a ship whose old ones may be open.
        [TestCase(1)]
        [TestCase(0.6f)]
        public void NewWingsOnAShipWithOpenOnesTakeTheirSideAtOnce(float open)
        {
            var aim = new SolarAim { Before = open, Deployment = open };
            Assert.AreEqual(-math.PI / 2, aim.Follow(float.NaN, new float3(1, 0, 0), math.up(), 0), 1e-5f);
            Assert.AreEqual(0, aim.Follow(float.NaN, new float3(0, 0, 1), math.up(), 0), "Along the arm no side is better");
        }

        [Test]
        public void EveryPoseStaysInTheDrum()
        {
            var drum = new PanelDrum(new SolarMast { Hinge = new RigidTransform(quaternion.EulerXYZ(0.4f, 1.1f, -0.7f), new float3(0.3f, -0.2f, 0.1f)) });
            var random = new Random(3);
            for (var i = 0; i < 100000; i++)
            {
                var leaf = new SolarLeaf { Index = random.NextInt(SolarLeaf.Count), Pitch = SolarLeaf.DefaultPitch }
                    .Pose(random.NextFloat(), random.NextFloat(-math.PI, math.PI));
                var corner = math.select(-SolarLeaf.Size, SolarLeaf.Size, random.NextBool3());
                var point = math.transform(drum.Hinge, leaf.Position + math.rotate(leaf.Rotation, corner));
                Assert.Less(drum.Distance(point), 0.0001f);
            }
        }

        // Half a turn away and closing, every leaf rolls back evenly without a jump.
        [Test]
        public void ClosingPanelsNeverJump()
        {
            foreach (var roll in new[] { math.PI, -math.PI, math.PI - 0.01f, 1.5f })
            {
                for (var leaf = 0; leaf < SolarLeaf.Count; leaf++)
                {
                    var last = new SolarLeaf { Index = leaf, Pitch = SolarLeaf.DefaultPitch }.Pose(1, roll);
                    for (var open = 0.995f; open >= 0; open -= 0.005f)
                    {
                        var pose = new SolarLeaf { Index = leaf, Pitch = SolarLeaf.DefaultPitch }.Pose(open, roll);
                        Assert.Less(math.distance(last.Position, pose.Position), 0.08f);
                        Assert.Greater(math.abs(math.dot(last.Rotation, pose.Rotation)), 0.999f);
                        last = pose;
                    }
                }
            }
        }

        private static SolarAim Open()
        {
            return new SolarAim { Before = 1, Deployment = 1 };
        }

        private static float3 Sun(float time)
        {
            math.sincos(2 * math.PI * time / Turn, out var x, out var z);
            return new float3(x, 0, z);
        }

        private static float3 Seen(quaternion mount, float3 direction)
        {
            return math.rotate(math.conjugate(mount), direction);
        }

        // Where the blue faces look, across the arm.
        private static float2 Face(float roll)
        {
            return new float2(-math.sin(roll), math.cos(roll));
        }

        private static float Between(float a, float b)
        {
            return math.acos(math.clamp(math.dot(Face(a), Face(b)), -1, 1));
        }
    }
}
