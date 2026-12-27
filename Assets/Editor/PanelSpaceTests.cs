using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public class PanelSpaceTests
    {
        [Test]
        public void EveryPoseOfThePanelsStaysInTheSpace()
        {
            var wing = ShipClay.Mount(ShipLaunchTests.Part("solar.wings", new Vector3(0, 0.3f, 0),
                Quaternion.Euler(0, 40, 0) * Quaternion.Euler(0, 0, 15)));
            // Clay at the hinge, so that the space is drawn.
            var hinge = new PanelDrum(wing, 0).Hinge;
            Look(ClayField.Lone(new ClayPiece { Center = hinge.pos, Rotation = quaternion.identity }), wing, 0, space =>
            {
                Assert.AreEqual(0, space.Found.Value.Side);
                var random = new Unity.Mathematics.Random(3);
                for (var i = 0; i < 2000; i++)
                {
                    var deployment = random.NextFloat();
                    var leaf = new SolarLeaf { Index = random.NextInt(SolarLeaf.Count), Pitch = SolarLeaf.DefaultPitch }
                        .Pose(deployment, random.NextFloat(-math.PI, math.PI));
                    var point = leaf.Position + math.rotate(leaf.Rotation, random.NextFloat3(-1, 1) * SolarLeaf.Size);
                    // The closest direction on the map can be half a cell away.
                    var reach = 0f;
                    for (var node = 0; node < space.Surface.Length; node++)
                    {
                        var place = space.Surface[node].Place;
                        reach = math.dot(math.normalize(place), math.normalizesafe(point)) > 0.995f ? math.max(reach, math.length(place)) : reach;
                    }
                    Assert.Greater(reach, math.length(point) - 0.1f, $"{point} at {deployment}");
                }
            });
        }

        // The same spots as in the launch check: clear, about to touch, in the way.
        [TestCase(-2.8f, -2.6f, false, false)]
        [TestCase(-2.05f, -3.2f, true, false)]
        [TestCase(-1.2f, -3.2f, true, true)]
        [TestCase(1.8f, -3.2f, true, false)]
        public void OnlyClayThatIsAboutToTouchTheSpaceIsFound(float x, float z, bool near, bool inside)
        {
            var ship = ShipBlueprintTests.Mochi();
            var tank = ShipLaunchTests.Part("tank.standard", new Vector3(x, -0.2f, z));
            var wings = ShipClay.Mount(ship.Parts.Find(part => part.Id == ShipClay.Wings));
            ship.Parts.Add(tank);
            var clay = ShipClay.Build(ship);
            Look(clay, wings, clay.Pieces.Length - 1, space =>
            {
                Assert.AreEqual(near ? 1 : -1, space.Found.Value.Side);
                Assert.AreEqual(inside, space.Found.Value.Inside);
            });
            Assert.AreEqual(inside, ShipLaunchTests.Inspect(ship).WingsBlocked, "The launch check agrees");
        }

        // Contacts so slight that the map of the space alone could get them wrong, and places just beside them.
        [TestCase(-0.5f, 0.8f, 2.4f, false, true)]
        [TestCase(-1.3f, -0.7f, 2.4f, false, false)]
        [TestCase(0.7f, -0.2f, 2.4f, false, true)]
        [TestCase(0.7f, -0.2f, 2.3f, true, false)]
        public void SlightContactsAreFoundAsAtLaunch(float x, float y, float z, bool hard, bool blocked)
        {
            var ship = ShipyardTests.WithTank(new Vector3(x, y, z), hard ? ClayJoin.Hard : ClayJoin.Soft);
            Assert.AreEqual(blocked, ShipLaunchTests.Inspect(ship).WingsBlocked);
            var clay = ShipClay.Build(ship);
            var wings = ShipClay.Mount(ship.Parts.Find(part => part.Id == ShipClay.Wings));
            foreach (var held in new[] { clay.Pieces.Length - 1, -1 })
            {
                Look(clay, wings, held, space => Assert.AreEqual(blocked, space.Found.Value.Inside, held < 0 ? "Refused" : "In hand"));
            }
        }

        [Test]
        public void TheFirstShipHasNothingToShow()
        {
            var ship = ShipBlueprintTests.Mochi();
            var wings = ShipClay.Mount(ship.Parts.Find(part => part.Id == ShipClay.Wings));
            var clay = ShipClay.Build(ship);
            for (var piece = -1; piece < clay.Pieces.Length; piece++)
            {
                Look(clay, wings, piece, space => Assert.AreEqual(-1, space.Found.Value.Side, $"Piece {piece} in hand"));
            }
        }

        // A refused launch always has its picture, also where nothing but the wings themselves is in the way.
        [Test]
        public void ARefusalShowsWhereTwoSetsOfWingsMeet()
        {
            var ship = ShipLaunchTests.SideBySide(2, 2, 5, false);
            Assert.IsTrue(ShipLaunchTests.Inspect(ship).WingsBlocked);
            using var looker = new Looker();
            var wings = ship.Parts.FindAll(part => part.Id == ShipClay.Wings);
            looker.Space.Wings.Add(ShipClay.Mount(wings[1]));
            var found = looker.Look(ShipClay.Build(ship), ShipClay.Mount(wings[0]), -1, -1, false);
            Assert.IsTrue(found.Inside && found.Fresh);
            Assert.AreEqual(0, found.Spot.w, "No clay to mark");
            var (one, other) = (new PanelDrum(looker.Space.Wings[found.Side / 2], found.Side), new PanelDrum(looker.Space.Wings[found.Other / 2], found.Other));
            Assert.AreNotEqual(found.Side / 2, found.Other / 2);
            Assert.Less(other.Distance(found.Contact), 0.001f);
            foreach (var point in looker.Space.Surface)
            {
                Assert.AreEqual(math.max(0, other.Distance(math.transform(one.Hinge, point.Place))), point.Beyond, 0.05f, "Brightest where they meet");
            }
        }

        // The panels hit something exactly where the launch check says so, wherever the wings and one more part are.
        [Test]
        public void ItAgreesWithTheLaunchCheckEverywhere()
        {
            var random = new Unity.Mathematics.Random(47);
            var blocked = 0;
            using var space = new Looker();
            for (var i = 0; i < 400; i++)
            {
                var ship = ShipBlueprintTests.Mochi();
                var wings = ship.Parts.Find(part => part.Id == ShipClay.Wings);
                if (i % 2 == 0)
                {
                    wings.Position = random.NextFloat3(new float3(-1, 0, -0.5f), new float3(1, 0.8f, 0.5f));
                    wings.Rotation = Quaternion.Euler(random.NextFloat3(-20, 20));
                }
                var tank = ShipLaunchTests.Part("tank.standard", random.NextFloat3(new float3(-3, -1.5f, -4.5f), new float3(3, 2, 4.5f)));
                tank.Join = random.NextInt(3) == 0 ? ClayJoin.Hard : ClayJoin.Soft;
                ship.Parts.Add(tank);
                var expected = ShipLaunchTests.Inspect(ship).WingsBlocked;
                blocked += expected ? 1 : 0;
                var name = $"{tank.Join} tank at {tank.Position}, wings at {wings.Position} {wings.Rotation}";
                var clay = ShipClay.Build(ship);
                var mount = ShipClay.Mount(wings);
                Assert.AreEqual(expected, space.Look(clay, mount, -1, -1).Inside, $"{name}, refused");
                Assert.AreEqual(expected, space.Look(clay, mount, 0, -1).Inside, $"{name}, wings in hand");
                var held = space.Look(clay, mount, -1, clay.Pieces.Length - 1).Inside;
                ship.Parts.Remove(tank);
                // Whatever is in the way without the tank is not about the tank.
                Assert.IsTrue(held == expected || (expected && ShipLaunchTests.Inspect(ship).WingsBlocked), $"{name}, tank in hand");
            }
            Assert.That(blocked, Is.InRange(50, 350), "Both kinds");
        }

        // Only sides near the part count, and what is left after a while waits for the next look.
        [Test]
        public void ManyWingsAreLookedAtALittleAtATime()
        {
            var ship = ShipBlueprintTests.Mochi();
            // Above the middle, near most hinges but in no one's way.
            ship.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(0, 2.6f, 0)));
            var clay = ShipClay.Build(ship);
            using var looker = new Looker();
            looker.Space.Clay = clay;
            looker.Space.HeldPiece = clay.Pieces.Length - 1;
            for (var i = 0; i < 14; i++)
            {
                looker.Space.Wings.Add(new ClayPiece
                {
                    Center = new float3(i % 5 - 2, 0.3f, i / 5 * 0.1f), Rotation = quaternion.Euler(0, 0.1f * i, 0.05f * i)
                });
            }
            var runs = 0;
            do
            {
                looker.Space.Run();
                runs++;
                Assert.Less(looker.Space.Found.Value.Work, 250000);
                looker.Space.Next = looker.Space.Found.Value.Next;
            }
            while (looker.Space.Next > 0 && runs < 28);
            Assert.AreEqual(-1, looker.Space.Next, "It comes to an end");
            Assert.Greater(runs, 1, "It takes more than one run");
            // Far from every hinge there is nothing to do.
            var piece = looker.Space.Clay.Pieces[looker.Space.HeldPiece];
            piece.Center = new float3(0, 0, -12);
            looker.Space.Clay.Pieces[looker.Space.HeldPiece] = piece;
            looker.Space.Next = 0;
            looker.Space.Run();
            Assert.AreEqual(0, looker.Space.Found.Value.Work);
            Assert.AreEqual(-1, looker.Space.Found.Value.Side);
        }

        private static void Look(ClayField clay, ClayPiece wing, int piece, System.Action<PanelSpace> judge)
        {
            using var looker = new Looker();
            looker.Look(clay, wing, -1, piece);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            looker.Look(clay, wing, -1, piece);
            TestContext.WriteLine($"{clock.Elapsed.TotalMilliseconds:F2} ms, {looker.Space.Found.Value.Work} samples");
            judge(looker.Space);
        }

        private sealed class Looker : System.IDisposable
        {
            internal PanelSpace Space = new(Allocator.Persistent);

            internal PanelSpace.Finding Look(in ClayField clay, in ClayPiece wing, int heldWing, int heldPiece, bool alone = true)
            {
                (Space.Clay, Space.HeldWing, Space.HeldPiece, Space.Next) = (clay, heldWing, heldPiece, 0);
                if (alone)
                {
                    Space.Wings.Clear();
                }
                Space.Wings.Add(wing);
                do
                {
                    Space.Run();
                    Space.Next = Space.Found.Value.Next;
                }
                while (Space.Next > 0);
                return Space.Found.Value;
            }

            public void Dispose()
            {
                Space.Dispose(default);
            }
        }
    }

    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator PanelSpaceShowsOnlyWhereAPartGetsInTheWay()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            Tap("tank.standard");
            yield return Settle();
            var spare = Count() - 1;
            var height = Part(spare).Position.y;
            Touch(0, At(Part(spare).Position), TouchPhase.Began);
            Touch(0, At(new Vector3(-2.8f, height, -2.6f)), TouchPhase.Moved);
            var until = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < until)
            {
                Assert.IsFalse(Shows("Space") || Shows("Blocked clay"), "Nothing to see in free space");
                yield return null;
            }
            Touch(0, At(new Vector3(-2.05f, height, -3.2f)), TouchPhase.Moved);
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Space"));
            Assert.IsFalse(Shows("Blocked clay"), "It does not touch yet");
            Assert.IsFalse(Named(), "No name on a part in hand");
            Touch(0, At(new Vector3(-1.2f, height, -3.2f)), TouchPhase.Moved);
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Blocked clay"));
            Assert.IsFalse(Named(), "The name does not cover the mark");
            Touch(0, At(new Vector3(-1.2f, height, -3.2f)), TouchPhase.Ended);
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Space") && !Shows("Blocked clay"));
            Assert.IsTrue(Named(), "The name is back");

            yield return Settle();
            Press("launch");
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Space") && Shows("Blocked clay"));
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Space"));
            Assert.IsTrue(Shows("Blocked clay"), "The mark stays until something changes");
            Assert.IsFalse(Named(), "The name stays away as long as the mark");
            Press("undo");
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Blocked clay"));
        }

        [UnityTest]
        public IEnumerator PanelSpaceShowsWhereWingsInHandRunIntoAPart()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            yield return Settle();
            var wings = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == ShipClay.Wings);
            var start = Part(wings).Position;
            // The folded panels in front.
            var grip = start + new Vector3(0, 0.41f, -3.38f);
            Touch(0, At(grip), TouchPhase.Began);
            Touch(0, At(grip + new Vector3(-1.36f, 0, 0)), TouchPhase.Moved);
            Assert.Less(Vector3.Distance(Part(wings).Position, start + new Vector3(-1.36f, 0, 0)), 0.01f, "The wings are in hand");
            var until = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < until)
            {
                Assert.IsFalse(Shows("Space") || Shows("Blocked clay"), "Nothing to see in free space");
                yield return null;
            }
            // Towards the booster on that side.
            Touch(0, At(grip + new Vector3(0, 0, -0.4f)), TouchPhase.Moved);
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Space"));
            Assert.IsFalse(Shows("Blocked clay"), "It does not touch yet");
            Touch(0, At(grip + new Vector3(0, 0, -0.65f)), TouchPhase.Moved);
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Blocked clay"));
            Assert.IsFalse(Named(), "The name does not cover the mark");
            Assert.IsTrue(ShipLaunchTests.Inspect(_yard.Draft.Blueprint).WingsBlocked, "The launch check agrees");
            Touch(0, At(grip + new Vector3(0, 0, -0.65f)), TouchPhase.Ended);
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Space") && !Shows("Blocked clay"));
            Assert.IsTrue(Named(), "The name is back");
        }

        private bool Named()
        {
            // Before the first name nothing is set, which also reads as flex.
            return _root.Q("tag").style.display == DisplayStyle.Flex;
        }

        // Finds only what is switched on.
        private static bool Shows(string name)
        {
            return GameObject.Find("Panel space/" + name) != null;
        }
    }
}
