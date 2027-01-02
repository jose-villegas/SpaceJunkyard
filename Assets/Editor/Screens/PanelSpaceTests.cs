using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public class PanelSpaceTests
    {
        [Test]
        public void EveryPoseOfThePanelsStaysInTheSpace()
        {
            var masts = new FixedList4096Bytes<SolarMast>();
            masts.Add(ShipLaunchTests.Mast(ShipLaunchTests.Part(ShipClay.Wing, new Vector3(0, 0.3f, 0),
                Quaternion.Euler(0, 40, 0) * Quaternion.Euler(0, 0, 15))));
            // Clay at the hinge, so that the space is drawn.
            Look(ClayField.Lone(new ClayPiece { Center = masts[0].Hinge.pos, Rotation = quaternion.identity }), masts, 0, space =>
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
        [TestCase(-3.96f, -2.6f, false, false)]
        [TestCase(-3.21f, -3.2f, true, false)]
        [TestCase(-2.36f, -3.2f, true, true)]
        [TestCase(0.64f, -3.2f, true, false)]
        public void OnlyClayThatIsAboutToTouchTheSpaceIsFound(float x, float z, bool near, bool inside)
        {
            var ship = ShipBlueprintTests.Mochi();
            var tank = ShipLaunchTests.Part("tank.standard", new Vector3(x, -0.645f, z));
            ship.Parts.Add(tank);
            var clay = ShipClay.Build(ship);
            Look(clay, ShipClay.Masts(ship), clay.Pieces.Length - 1, space =>
            {
                Assert.AreEqual(near ? 1 : -1, space.Found.Value.Side);
                Assert.AreEqual(inside, space.Found.Value.Inside);
            });
            Assert.AreEqual(inside, ShipLaunchTests.Inspect(ship).WingsBlocked, "The launch check agrees");
        }

        // Contacts so slight that the map of the space alone could get them wrong, and places just beside them.
        [TestCase(-2.58f, 0.35f, 2.4f, false, true)]
        [TestCase(-2.64f, 0.35f, 2.4f, false, false)]
        [TestCase(-2.35f, -0.2f, 2.3f, false, true)]
        [TestCase(-2.35f, -0.2f, 2.3f, true, false)]
        public void SlightContactsAreFoundAsAtLaunch(float x, float y, float z, bool hard, bool blocked)
        {
            var ship = ShipyardTests.WithTank(new Vector3(x, y, z), hard ? ClayJoin.Hard : ClayJoin.Soft);
            Assert.AreEqual(blocked, ShipLaunchTests.Inspect(ship).WingsBlocked);
            var clay = ShipClay.Build(ship);
            var wings = ShipClay.Masts(ship);
            foreach (var held in new[] { clay.Pieces.Length - 1, -1 })
            {
                Look(clay, wings, held, space => Assert.AreEqual(blocked, space.Found.Value.Inside, held < 0 ? "Refused" : "In hand"));
            }
        }

        [Test]
        public void TheFirstShipHasNothingToShow()
        {
            var ship = ShipBlueprintTests.Mochi();
            var wings = ShipClay.Masts(ship);
            var clay = ShipClay.Build(ship);
            for (var piece = -1; piece < clay.Pieces.Length; piece++)
            {
                Look(clay, wings, piece, space => Assert.AreEqual(-1, space.Found.Value.Side, $"Piece {piece} in hand"));
            }
        }

        // Also where nothing but the wings themselves is in the way there is a picture, of a refused launch as of either wing in hand.
        [TestCase(-1, 0, 2)]
        [TestCase(0, 0, 2)]
        [TestCase(2, 2, 0)]
        public void ItShowsWhereWingsMeet(int held, int side, int with)
        {
            var ship = ShipLaunchTests.SideBySide(2, 2, 5, false);
            Assert.IsTrue(ShipLaunchTests.Inspect(ship).WingsBlocked);
            using var looker = new Looker();
            var found = looker.Look(ShipClay.Build(ship), ShipClay.Masts(ship), held, -1);
            Assert.IsTrue(found.Inside && found.Fresh);
            Assert.AreEqual(0, found.Spot.w, "No clay to mark");
            var (one, other) = (new PanelDrum(looker.Space.Wings[found.Side]), new PanelDrum(looker.Space.Wings[found.Other]));
            Assert.AreEqual((side, with), (found.Side, found.Other), "The two on the right");
            Assert.Less(other.Distance(found.Contact), 0.001f);
            foreach (var point in looker.Space.Surface)
            {
                Assert.AreEqual(math.max(0, other.Distance(math.transform(one.Hinge, point.Place))), point.Beyond, 0.05f, "Brightest where they meet");
            }
        }

        // At right angles, with its own panels clear of the standing ones. Launch finds this from the standing wing only.
        [Test]
        public void AMastInTheStandingPanelsShowsWhicheverWingIsInHand([Values(0, 1)] int standing)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Wing, new Vector3(0, 20, 0), Quaternion.Euler(90, 0, 0)));
            ship.Parts.Insert(2 - standing, ShipLaunchTests.Part(ShipClay.Wing, new Vector3(0, 20.6f, 3)));
            var (clay, wings) = (ShipClay.Build(ship), ShipClay.Masts(ship));
            var clearance = new WingClearance { Field = clay, Wings = wings };
            Assert.IsFalse(clearance.Hits(1 - standing) || clearance.Meets(0, 1));
            Assert.IsTrue(clearance.Hits(standing));
            using var looker = new Looker();
            foreach (var held in new[] { 1 - standing, standing })
            {
                var found = looker.Look(clay, wings, held, -1);
                Assert.AreEqual((standing, true, -1), (found.Side, found.Inside, found.Other), $"{held} in hand");
                Assert.IsTrue(found.Fresh);
            }
        }

        // Two wings anywhere, far above the ship. Either one in hand shows what launch would refuse, and nothing else.
        [Test]
        public void EitherWingInHandAgreesWithTheLaunchCheck()
        {
            var random = new Unity.Mathematics.Random(9);
            var blocked = 0;
            using var looker = new Looker();
            for (var i = 0; i < 300; i++)
            {
                var ship = ShipBlueprintTests.Mochi();
                ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
                for (var wing = 0; wing < 2; wing++)
                {
                    ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Wing, (Vector3)random.NextFloat3(-2.5f, 2.5f) + 20 * Vector3.up, random.NextQuaternionRotation()));
                }
                var (clay, wings) = (ShipClay.Build(ship), ShipClay.Masts(ship));
                var expected = new WingClearance { Field = clay, Wings = wings }.Blocked();
                blocked += expected ? 1 : 0;
                for (var held = 0; held < 2; held++)
                {
                    Assert.AreEqual(expected, looker.Look(clay, wings, held, -1).Inside, $"{i}, {held} in hand: {JsonUtility.ToJson(ship)}");
                }
            }
            Assert.That(blocked, Is.InRange(30, 270), "Both kinds");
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
                if (i % 2 == 0)
                {
                    ship.Parts.RemoveAll(part => part.Id == ShipClay.Wing);
                    ship.Parts.AddRange(ShipLaunchTests.Wings(random.NextFloat3(new float3(-2, -0.2f, -0.5f), new float3(0, 0.8f, 0.5f)),
                        Quaternion.Euler(random.NextFloat3(-20, 20))));
                }
                var tank = ShipLaunchTests.Part("tank.standard", random.NextFloat3(new float3(-3, -1.5f, -4.5f), new float3(3, 2, 4.5f)));
                tank.Join = random.NextInt(3) == 0 ? ClayJoin.Hard : ClayJoin.Soft;
                ship.Parts.Add(tank);
                var expected = ShipLaunchTests.Inspect(ship).WingsBlocked;
                blocked += expected ? 1 : 0;
                var name = JsonUtility.ToJson(ship);
                var clay = ShipClay.Build(ship);
                var wings = ShipClay.Masts(ship);
                Assert.AreEqual(expected, space.Look(clay, wings, -1, -1).Inside, $"{name}, refused");
                Assert.AreEqual(expected, space.Look(clay, wings, 0, -1).Inside | space.Look(clay, wings, 1, -1).Inside, $"{name}, one wing in hand");
                var held = space.Look(clay, wings, -1, clay.Pieces.Length - 1).Inside;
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
                foreach (var wing in ShipLaunchTests.Wings(new Vector3(i % 5 - 2, 0.3f, i / 5 * 0.1f), quaternion.Euler(0, 0.1f * i, 0.05f * i), 1.27f))
                {
                    looker.Space.Wings.Add(ShipLaunchTests.Mast(wing));
                }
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

        private static void Look(ClayField clay, FixedList4096Bytes<SolarMast> wings, int piece, System.Action<PanelSpace> judge)
        {
            using var looker = new Looker();
            looker.Look(clay, wings, -1, piece);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            looker.Look(clay, wings, -1, piece);
            TestContext.WriteLine($"{clock.Elapsed.TotalMilliseconds:F2} ms, {looker.Space.Found.Value.Work} samples");
            judge(looker.Space);
        }

        private sealed class Looker : System.IDisposable
        {
            internal PanelSpace Space = new(Allocator.Persistent);

            internal PanelSpace.Finding Look(in ClayField clay, in FixedList4096Bytes<SolarMast> wings, int heldWing, int heldPiece)
            {
                (Space.Clay, Space.Wings, Space.HeldWing, Space.HeldPiece, Space.Next) = (clay, wings, heldWing, heldPiece, 0);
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
            const float height = -0.645f;
            OpenDesign(WithTank(new Vector3(3.4f, height, -2.2f), ClayJoin.Soft));
            yield return Settle();
            // The finger has to land on the tank.
            yield return RoomMade();
            var spare = Count() - 1;
            Touch(0, At(Part(spare).Position), TouchPhase.Began);
            Touch(0, At(Part(spare).Position) + Vector2.right * 20, TouchPhase.Moved);
            var until = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < until)
            {
                Assert.IsFalse(Shows("Space") || Shows("Blocked clay"), "Nothing to see in free space");
                yield return null;
            }
            Assert.IsTrue(Named(), "Also in hand");
            var spot = CarryUntil(() => ShipLaunchTests.Inspect(_yard.Draft.Blueprint).WingsBlocked);
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Blocked clay"));
            yield return NameLeavesTheMark();
            Touch(0, spot, TouchPhase.Ended);
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Space") && !Shows("Blocked clay"));
            Assert.IsTrue(Named(), "The name stays");

            yield return Settle();
            Press("launch");
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Space") && Shows("Blocked clay"));
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Space"));
            Assert.IsTrue(Shows("Blocked clay"), "The mark stays until something changes");
            yield return NameLeavesTheMark();
            Press("undo");
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Blocked clay"));
        }

        [UnityTest]
        public IEnumerator PanelSpaceShowsWhereAWingInHandRunsIntoAPart()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            yield return Settle();
            // The one in front, by its folded panels.
            var wing = _yard.Draft.Blueprint.Parts.FindLastIndex(part => part.Id == ShipClay.Wing);
            var start = new Pose(Part(wing).Position, Part(wing).Rotation);
            var grip = start.position + new Vector3(0, 0.41f, -2.11f);
            Touch(0, At(grip), TouchPhase.Began);
            // No farther, as the hull bends from there on.
            var step = new Vector3(-0.1f, 0, 0);
            Touch(0, At(grip + step), TouchPhase.Moved);
            AssertStepped(start.position + step, Part(wing).Position, "The wing slides along the hull");
            Assert.Less(Quaternion.Angle(start.rotation, Part(wing).Rotation), 1, "Still straight out");
            var until = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < until)
            {
                Assert.IsFalse(Shows("Space") || Shows("Blocked clay"), "Nothing to see in free space");
                yield return null;
            }
            // Its mast towards the booster on that side.
            Touch(0, At(grip + new Vector3(0.5f, 0, 0)), TouchPhase.Moved);
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Blocked clay"));
            yield return NameLeavesTheMark();
            Assert.IsTrue(ShipLaunchTests.Inspect(_yard.Draft.Blueprint).WingsBlocked, "The launch check agrees");
            Touch(0, At(grip + new Vector3(0.5f, 0, 0)), TouchPhase.Ended);
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Space") && !Shows("Blocked clay"));
            Assert.IsTrue(Named(), "The name stays");
        }

        // It stays, beside the middle of the mark.
        private IEnumerator NameLeavesTheMark()
        {
            Assert.IsTrue(Named());
            yield return TagAtRest();
            var mark = Drawn(ShipRoot.TransformPoint(Hidden<PanelGhost>("_ghost").MarkPlace));
            Assert.IsFalse(_root.Q("tag").parent.worldBound.Contains(mark), $"{_root.Q("tag").parent.worldBound} covers {mark}");
        }

        private bool Named()
        {
            // Or in a moment. How it gets there is for ShipyardTagTests.
            return Hidden<LabelGrowth>("_growth").Coming;
        }

        // Finds only what is switched on.
        private static bool Shows(string name)
        {
            return GameObject.Find("Panel space/" + name) != null;
        }
    }
}
