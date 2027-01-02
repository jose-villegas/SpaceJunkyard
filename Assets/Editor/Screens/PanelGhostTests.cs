using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        private static readonly Vector3 Blocking = new(-2.36f, -0.65f, -3.2f);

        // One drag from the free place up to the refusal. PanelSpaceTests has more places like this one.
        [UnityTest]
        public IEnumerator PanelGhostAgreesWithTheLaunchCheck()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(WithTank(new Vector3(3.4f, Blocking.y, -2.2f), ClayJoin.Soft));
            yield return Settle();
            // The finger has to land on the tank.
            yield return RoomMade();
            var tank = Count() - 1;
            Assert.IsFalse(ShipLaunchTests.Inspect(_yard.Draft.Blueprint).WingsBlocked);
            Touch(0, At(Part(tank).Position), TouchPhase.Began);
            var spot = CarryUntil(() => ShipLaunchTests.Inspect(_yard.Draft.Blueprint).WingsBlocked);
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Blocked clay"));
            Touch(0, spot, TouchPhase.Ended);
            yield return Settle();
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Blocked clay"));
            Press("launch");
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Space") && Shows("Blocked clay"));
        }

        // In hand the clay is drawn in units, and at rest as one mesh. A refit has a layer of its own.
        [UnityTest]
        public IEnumerator PanelGhostMarksTheClayThatIsDrawn()
        {
            yield return new EnterPlayMode();
            var design = WithTank(new Vector3(3.4f, Blocking.y, -2.2f), ClayJoin.Soft);
            foreach (var refit in new[] { false, true })
            {
                if (refit)
                {
                    var ship = World.CreateEntity();
                    ShipDesign.Store(World, ship, design, 800);
                    World.AddComponentData(ship, new ShipFuel(1));
                    World.AddComponentData(ship, new ShipCargo());
                    World.AddComponentData(ship, ShipName.From("Mochi"));
                    World.AddComponentData(World.CreateEntity(), new RefitBay { Ship = ship });
                }
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return EnterYard();
                if (!refit)
                {
                    LoadMochi();
                    OpenDesign(design);
                }
                yield return Settle();
                // The view may still draw back, and the finger has to land on the tank.
                yield return Wait(1);
                var tank = Count() - 1;
                Touch(0, At(Part(tank).Position), TouchPhase.Began);
                var spot = CarryUntil(() => ShipLaunchTests.Inspect(_yard.Draft.Blueprint).WingsBlocked);
                yield return Wait(0.6f);
                CheckMarks($"In hand, refit {refit}", true);
                Touch(0, spot, TouchPhase.Ended);
                yield return Settle();
                yield return Wait(1);
                Press("launch");
                yield return Wait(0.6f);
                CheckMarks($"At rest, refit {refit}", false);
            }
        }

        // Goes by what the camera draws: all clay in the space of the panels has a mark on it, and nothing else has.
        private void CheckMarks(string when, bool units)
        {
            T Read<T>(object of, string name) => (T)of.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(of);
            var ghost = Read<PanelGhost>(_yard, "_ghost");
            var markClay = Read<Material>(ghost, "_markClay");
            var reach = Read<Texture2D>(ghost, "_map").GetPixelData<Unity.Mathematics.half>(0);
            var toMount = markClay.GetMatrix("_ToMount");
            var spot = markClay.GetVector("_Spot");
            var drawn = Read<MeshFilter>(_yard, "_shell").GetComponentsInChildren<MeshRenderer>().Where(clay =>
                clay.enabled && !clay.forceRenderingOff && (_camera.cullingMask & 1 << clay.gameObject.layer) != 0).ToArray();
            Mesh MeshOf(MeshRenderer clay) => clay.GetComponent<MeshFilter>().sharedMesh;
            var clay = drawn.Where(one => one.sharedMaterial != markClay && MeshOf(one).name == (units ? "Clay unit" : "Yard clay")).ToArray();
            var marked = drawn.Where(one => one.sharedMaterial == markClay).Select(MeshOf).ToArray();
            var inside = clay.Where(one => MeshOf(one).vertices.Any(point => IsInside(one.transform.TransformPoint(point)))).Select(MeshOf).ToArray();
            TestContext.WriteLine($"{when}: {clay.Length} meshes of clay, {inside.Length} in the space, {marked.Length} marked");
            Assert.IsNotEmpty(inside, when);
            CollectionAssert.IsSubsetOf(inside, marked, when);
            CollectionAssert.IsSubsetOf(marked, clay.Select(MeshOf), when);
            CollectionAssert.AllItemsAreUnique(marked, when);
            Assert.IsTrue(!units || marked.Length < clay.Length, $"{when}: clay far from the space is not drawn again");

            // As the shader does it.
            bool IsInside(Vector3 point)
            {
                var place = toMount.MultiplyPoint3x4(point);
                var way = place / (Mathf.Abs(place.x) + Mathf.Abs(place.y) + Mathf.Abs(place.z));
                var at = new Vector2(way.x, way.z);
                if (way.y < 0)
                {
                    at = new Vector2((1 - Mathf.Abs(way.z)) * Mathf.Sign(way.x), (1 - Mathf.Abs(way.x)) * Mathf.Sign(way.z));
                }
                // The least reach at the four nodes around it, to be sure.
                var (x, y) = ((int)((at.x + 1) * 24), (int)((at.y + 1) * 24));
                var least = Enumerable.Range(0, 4).Min(i => (float)reach[Mathf.Min(y + i / 2, 48) * 49 + Mathf.Min(x + i % 2, 48)]);
                return least > place.magnitude || spot.w > Vector3.Distance(place, spot);
            }
        }

        [UnityTest]
        public IEnumerator PanelGhostGoesWithTheDesignThatWasRefused()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            foreach (var (seconds, open) in new[] { (0f, false), (0.02f, false), (0.5f, false), (0f, true), (0.02f, true), (0.5f, true) })
            {
                // Undo leads back to wings in the same place.
                LoadMochi();
                yield return OpenBlockingDesign();
                yield return Settle();
                Press("launch");
                if (seconds > 0)
                {
                    yield return Wait(seconds);
                }
                if (open)
                {
                    LoadMochi();
                }
                else
                {
                    Press("undo");
                }
                yield return Wait(0.4f);
                for (var until = Time.realtimeSinceStartup + 0.5f; Time.realtimeSinceStartup < until;)
                {
                    Assert.IsFalse(Shows("Space") || Shows("Blocked clay"), $"{(open ? "Open" : "Undo")} after {seconds} s");
                    yield return null;
                }
            }
        }

        // With every worker held up, anything that waits for them would do their work itself.
        [UnityTest]
        public IEnumerator PanelGhostNeverWaitsForTheWorkers()
        {
            yield return new EnterPlayMode();
            var ship = new GameObject("Ship", typeof(MeshFilter)).GetComponent<MeshFilter>();
            var ghost = new PanelGhost(AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Clay/Panel ghost.mat"), ship);
            var design = WithTank(Blocking, ClayJoin.Soft);
            var wings = ShipClay.Masts(design);
            JobHandle Running() => (JobHandle)typeof(PanelGhost).GetField("_running", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ghost);
            HoldUp.Go = false;
            HoldUp.Held = 0;
            var held = new HoldUp().Schedule(JobsUtility.JobWorkerCount, 1);
            JobHandle.ScheduleBatchedJobs();
            JobHandle look = default;
            try
            {
                var deadline = Time.realtimeSinceStartup + 5;
                while (HoldUp.Held < JobsUtility.JobWorkerCount && Time.realtimeSinceStartup < deadline)
                {
                    Thread.Sleep(1);
                }
                Assert.AreEqual(JobsUtility.JobWorkerCount, HoldUp.Held, "Every worker is held up");
                ghost.Refuse(ShipClay.Build(design), wings);
                look = Running();
                Assert.IsFalse(look.IsCompleted);
                ghost.Refuse(ShipClay.Build(design), wings);
                Assert.IsFalse(look.IsCompleted, "Launch pressed twice");
                look = Running();
                ghost.Dispose();
                ghost = null;
                Assert.IsFalse(look.IsCompleted, "Leaving the yard");
            }
            finally
            {
                HoldUp.Go = true;
                held.Complete();
                look.Complete();
                ghost?.Dispose();
                UnityEngine.Object.Destroy(ship.gameObject);
            }
        }

        // With many wings one look takes several jobs, one for each frame here. The newest place of the part goes first.
        [UnityTest]
        public IEnumerator PanelGhostDropsALookThatIsOutOfDate()
        {
            yield return new EnterPlayMode();
            using var hand = new Hand(14);
            hand.Move(new Vector3(0, 0.4f, 0));
            hand.Frame();
            Assert.IsTrue(hand.Unfinished, "One job is not enough");
            hand.Move(new Vector3(0, 0.4f, -3.38f));
            Assert.LessOrEqual(hand.FramesToRed(null), 3, "Queued between two jobs");

            hand.Forget();
            hand.Move(new Vector3(0, 0.4f, 0));
            hand.Move(new Vector3(0, 0.4f, -3.38f));
            Assert.LessOrEqual(hand.FramesToRed(null), 3, "Queued behind a running job");
        }

        [UnityTest]
        public IEnumerator PanelGhostKeepsUpWithAPartThatNeverRests()
        {
            yield return new EnterPlayMode();
            using var hand = new Hand(14);
            for (var i = 0; i < 6; i++)
            {
                hand.Step(new Vector3(0, 0.4f, 0.01f * i));
            }
            var step = 0;
            Assert.LessOrEqual(hand.FramesToRed(() => new Vector3(0, 0.4f + 0.01f * (step++ % 5), -3.38f)), 5);
            for (var i = 0; i < 60; i++)
            {
                hand.Step(new Vector3(0, 0.4f + 0.01f * (i % 5), -3.38f));
                Assert.IsTrue(hand.Ghost.MarkVisible, "It stays");
            }
        }

        // The part was picked up and carried off before the refused design was looked at.
        [UnityTest]
        public IEnumerator PanelGhostNeverShowsARefusalThatIsOutOfDate()
        {
            yield return new EnterPlayMode();
            foreach (var sets in new[] { 1, 5, 14 })
            {
                using var hand = new Hand(sets);
                hand.Refuse(new Vector3(0, 0.4f, -3.38f));
                for (var frame = 0; frame < 60; frame++)
                {
                    hand.Step(new Vector3(0, 0.4f + 0.01f * (frame % 5), 0));
                    Assert.IsFalse(hand.Ghost.MarkVisible || hand.Ghost.GhostVisible, $"{sets} sets of wings, frame {frame}");
                }
            }
        }

        // The whole yard, in a frame that has both an answer about the refused design and a change to it.
        [UnityTest]
        public IEnumerator PanelGhostDropsARefusalThatIsDoneAsTheDesignChanges()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            foreach (var change in new[] { "undo", "open", "move" })
            {
                LoadMochi();
                yield return OpenBlockingDesign();
                yield return Settle();
                // The view may still draw back, and the finger has to land on the tank.
                yield return Wait(1);
                var ghost = (PanelGhost)typeof(Shipyard).GetField("_ghost", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_yard);
                Assert.IsFalse(Shows("Space") || Shows("Blocked clay"), change);
                Press("launch");
                var look = (JobHandle)typeof(PanelGhost).GetField("_running", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ghost);
                Assert.IsTrue((bool)typeof(PanelGhost).GetField("_busy", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ghost), "Refused at once");
                var tank = Count() - 1;
                switch (change)
                {
                    case "undo":
                        Press("undo");
                        break;
                    case "open":
                        LoadMochi();
                        break;
                    default:
                        var away = new Vector3(3.4f, Blocking.y, -2.2f);
                        Touch(0, At(Part(tank).Position), TouchPhase.Began);
                        Touch(0, At(away), TouchPhase.Moved);
                        Assert.Greater(Vector3.Distance(Part(tank).Position, Blocking), 3, "The tank is in hand, far from the wings");
                        break;
                }
                look.Complete();
                for (var frame = 0; frame < 30; frame++)
                {
                    yield return null;
                    Assert.IsFalse(Shows("Space") || Shows("Blocked clay"), $"{change}, frame {frame}");
                }
                if (change == "move")
                {
                    Touch(0, At(Part(tank).Position), TouchPhase.Ended);
                }
            }
        }

        // The part has always moved on by the time a job is done. Now and then an answer that is one job old has to do.
        [UnityTest]
        public IEnumerator PanelGhostShowsEvenIfEveryJobTakesLongerThanAFrame()
        {
            yield return new EnterPlayMode();
            using var hand = new Hand(1);
            for (var job = 1; job <= 60; job++)
            {
                hand.MoveOn(new Vector3(0, 0.4f, -3.38f), job);
                Assert.AreEqual(job > 3, hand.Ghost.MarkVisible, $"After {job} jobs");
            }
        }

        // Not even when so many answers in a row were dropped that one about a drag would show.
        [UnityTest]
        public IEnumerator PanelGhostNeverShowsAnOldRefusalHoweverSlowTheJobs()
        {
            yield return new EnterPlayMode();
            var away = new Vector3(0, 0.4f, -12);
            for (var dropped = 0; dropped < 6; dropped++)
            {
                using var hand = new Hand(1);
                for (var job = 0; job < dropped; job++)
                {
                    hand.MoveOn(away, job);
                }
                hand.Refuse(new Vector3(0, 0.4f, -3.38f));
                if (dropped > 0)
                {
                    // The refusal waits for the last job of the drag.
                    hand.Frame();
                    hand.Ghost.Look();
                }
                for (var job = 0; job < 10; job++)
                {
                    hand.MoveOn(away, job);
                    Assert.IsFalse(hand.Ghost.MarkVisible || hand.Ghost.GhostVisible, $"{dropped} dropped before, {job} jobs after");
                }
            }
        }

        // With this many wings no job answers everything about a part that never rests, so nothing ever says that it is clear.
        [UnityTest]
        public IEnumerator RefusedMarkGoesWhenThePartIsCarriedIntoTheClear()
        {
            yield return new EnterPlayMode();
            foreach (var seconds in new[] { 5, 0.5f })
            {
                using var hand = new Hand(14);
                hand.RefuseAndRest(new Vector3(0, 0.4f, -3.38f), seconds);
                for (var frame = 0; frame < 360; frame++)
                {
                    hand.Step(new Vector3(0, 0.4f + 0.01f * (frame % 5), 0));
                    Assert.IsTrue(frame == 0 || hand.Unfinished, "Every answer is about some of the sides");
                    Assert.IsFalse(frame > 60 && (hand.Ghost.MarkVisible || hand.Ghost.GhostVisible), $"{seconds} s of rest, frame {frame}");
                }
            }
        }

        [UnityTest]
        public IEnumerator RefusedMarkHasNoGapWhileThePartStillBlocks()
        {
            yield return new EnterPlayMode();
            foreach (var slow in new[] { false, true })
            {
                using var hand = new Hand(14);
                var place = new Vector3(0, 0.4f, -3.38f);
                hand.RefuseAndRest(place, 5);
                for (var frame = 0; frame < 120; frame++)
                {
                    if (slow)
                    {
                        hand.MoveOn(place, frame);
                    }
                    else
                    {
                        hand.Step(place + new Vector3(0, 0.01f * (frame % 5), 0));
                    }
                    Assert.AreEqual(1, hand.Marked, $"Frame {frame}, slow jobs {slow}");
                }
            }
        }

        // A finger that stops for a frame now and then says nothing new about what showed before.
        [UnityTest]
        public IEnumerator PanelGhostGoesInTheClearThoughThePartRestsNowAndThen()
        {
            yield return new EnterPlayMode();
            using var hand = new Hand(14);
            hand.Move(new Vector3(0, 0.4f, -3.38f));
            Assert.LessOrEqual(hand.FramesToRed(null), 3);
            for (var frame = 0; frame < 180; frame++)
            {
                hand.Step(new Vector3(0, 0.4f + 0.01f * (frame % 5), 0));
                hand.Rest();
                Assert.IsTrue(hand.Unfinished, "Every answer is about some of the sides");
                Assert.IsFalse(frame > 30 && (hand.Ghost.MarkVisible || hand.Ghost.GhostVisible), $"Frame {2 * frame}");
            }
        }

        // Let go, faded, refused, and carried off before the answer.
        [UnityTest]
        public IEnumerator FadedMarkStaysAwayWhenARefusedPartIsCarriedOff()
        {
            yield return new EnterPlayMode();
            foreach (var sets in new[] { 1, 5, 14 })
            {
                using var hand = new Hand(sets);
                var place = new Vector3(0, 0.4f, -3.38f);
                hand.Move(place);
                Assert.Less(hand.FramesToRed(null), 4);
                hand.LetGo();
                hand.Refuse(place);
                hand.CarryOffUnseen($"{sets} sets of wings");
            }
        }

        // The mark of an earlier design has faded, and another one is refused.
        [UnityTest]
        public IEnumerator RefusalBringsNoMarkOfAnEarlierDesignBack()
        {
            yield return new EnterPlayMode();
            using var hand = new Hand(5);
            hand.RefuseAndRest(new Vector3(0, 0.4f, -3.38f), 1);
            hand.Forget();
            hand.LetGo();
            hand.Refuse(new Vector3(0, 0.45f, -3.38f));
            hand.CarryOffUnseen("Another refusal");
        }

        // The closest side is hit whenever the answer is dropped, and clear whenever it counts. Another one is hit all the time.
        [UnityTest]
        public IEnumerator PanelGhostFindsAContactBehindOneThatComesAndGoes()
        {
            yield return new EnterPlayMode();
            var places = Enumerable.Repeat(new Vector3(-1, 0, 5), 12).Prepend(new Vector3(-2.4f, 0, 2.75f)).Append(new Vector3(-4.5f, 0, -0.5f));
            using var hand = new Hand(places);
            var heights = new[] { 5.2f, 5.21f, 5.2f, 5 };
            var step = 0;
            // As many answers as there are sides, and three that may be dropped.
            Assert.LessOrEqual(hand.FramesToRed(() => new Vector3(-3.6f, 0, heights[step++ % 4])), 31);
        }

        [UnityTest]
        public IEnumerator PanelGhostIsRedFromTheFirstFrameOfARefusal()
        {
            yield return new EnterPlayMode();
            using var hand = new Hand(1);
            hand.Refuse(new Vector3(0, 0.4f, -3.38f));
            Assert.Less(hand.FramesToRed(null), 4);
            Assert.IsTrue(hand.Ghost.GhostVisible);
            Assert.AreEqual(1, hand.Warmth);
        }

        // Two sets of wings with a tank in front of one of them, and the first set is deleted.
        [UnityTest]
        public IEnumerator PanelGhostStaysWithItsWings()
        {
            yield return new EnterPlayMode();
            foreach (var second in new[] { false, true })
            {
                using var hand = new Hand(new[] { new Vector3(-1, 0, 0), new Vector3(1, 0, 0) });
                hand.RefuseAndRest(new Vector3(second ? 1 : -1, 0, 3.38f), 1);
                var place = hand.SpacePlace;
                hand.DeleteFirstWings();
                for (var frame = 0; frame < 5; frame++)
                {
                    hand.Frame();
                    Assert.AreEqual(second, hand.Ghost.MarkVisible, $"Frame {frame}");
                    Assert.AreEqual(second, hand.Ghost.GhostVisible, $"Frame {frame}");
                    Assert.AreEqual(place, hand.SpacePlace, $"Frame {frame}");
                }
                hand.LetGo();
            }
        }

        // Launched right after a drag with too many wings to be sure of the clear place before.
        [UnityTest]
        public IEnumerator PendingRefusalShowsNoContactOfAnEarlierPlace()
        {
            yield return new EnterPlayMode();
            using var hand = new Hand(14);
            hand.Move(new Vector3(0, 0.4f, -3.38f));
            Assert.Less(hand.FramesToRed(null), 4);
            for (var frame = 0; frame < 60; frame++)
            {
                hand.Step(new Vector3(0, 0.4f + 0.01f * (frame % 5), 0));
            }
            Assert.IsFalse(hand.Ghost.MarkVisible || hand.Ghost.GhostVisible);
            var place = new Vector3(0, 0.45f, -3.38f);
            hand.Step(place);
            hand.Refuse(place);
            for (var frame = 0; frame < 5; frame++)
            {
                hand.Await();
                Assert.IsFalse(hand.Ghost.MarkVisible || hand.Ghost.GhostVisible, $"Frame {frame} without an answer");
            }
            Assert.Less(hand.FramesToRed(null), 10, "The answer shows");
        }

        // A tank held next to sets of wings that lie in each other, on a bare hull. Every frame has time for one job.
        private sealed class Hand : IDisposable
        {
            private readonly GameObject _ship = new("Ship", typeof(MeshFilter));
            private FixedList4096Bytes<SolarMast> _wings;
            private readonly ClayJoin _join = ClayJoin.Soft;
            private float _now = 1;

            internal PanelGhost Ghost { get; }
            internal bool Unfinished { get; private set; }
            internal float Marked => Read<float>("_marked");
            internal float Warmth => Read<float>("_warmth");
            internal Vector3 SpacePlace => Read<GameObject>("_ghost").transform.position;

            private Hand()
            {
                Ghost = new PanelGhost(AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Clay/Panel ghost.mat"), _ship.GetComponent<MeshFilter>());
            }

            // A hard tank and sets of wings side by side.
            internal Hand(IEnumerable<Vector3> places) : this()
            {
                _join = ClayJoin.Hard;
                foreach (var place in places)
                {
                    Add(ShipLaunchTests.Wings(place));
                }
            }

            internal Hand(int sets) : this()
            {
                for (var i = 0; i < sets; i++)
                {
                    Add(ShipLaunchTests.Wings(Vector3.zero, Quaternion.Euler(0, 0, 1 + 6f * i / 13)));
                }
            }

            private void Add(ShipPart[] wings)
            {
                foreach (var wing in wings)
                {
                    _wings.Add(ShipLaunchTests.Mast(wing));
                }
            }

            internal void Forget()
            {
                Ghost.Forget(_wings);
            }

            internal void DeleteFirstWings()
            {
                _wings.RemoveRange(0, 2);
                Forget();
            }

            // A frame in which the part moves and a job is done, in the same order as in the yard.
            internal void Step(Vector3 place)
            {
                Ghost.Release();
                Frame();
                Move(place);
            }

            // The part moves, but the job that runs is not done.
            internal void Move(Vector3 place)
            {
                Ghost.Release();
                Ghost.Follow(Clay(place), _wings, -1, 0, new Pose(place, Quaternion.identity));
            }

            // Every job takes a few frames. The first move starts one unless one runs, and the second always waits behind it.
            internal void MoveOn(Vector3 place, int step)
            {
                Move(place + new Vector3(0, 0.01f * (step % 5), 0));
                Move(place + new Vector3(0, 0.01f * (step % 5) + 0.005f, 0));
                Step(place + new Vector3(0, 0.01f * (step % 5) + 0.002f, 0));
            }

            internal void Refuse(Vector3 place)
            {
                Ghost.Refuse(Clay(place), _wings);
            }

            internal void RefuseAndRest(Vector3 place, float seconds)
            {
                Refuse(place);
                for (var frame = 0; frame < 60 * seconds; frame++)
                {
                    Frame();
                    Ghost.Look();
                }
                Assert.AreEqual(1, Marked, "The mark stays while nothing changes");
                Assert.AreEqual(seconds < 4, Ghost.GhostVisible, "The space goes after a while");
            }

            // Still in hand, in the same place.
            internal void Rest()
            {
                Ghost.Stay(_now + 1 / 60f);
                Frame();
                Ghost.Look();
            }

            // Until everything has faded.
            internal void LetGo()
            {
                for (var frame = 0; frame < 60; frame++)
                {
                    Frame();
                    Ghost.Look();
                }
                Assert.IsFalse(Ghost.MarkVisible || Ghost.GhostVisible, "Faded");
            }

            internal void CarryOffUnseen(string name)
            {
                for (var frame = 0; frame < 60; frame++)
                {
                    Step(new Vector3(0, 0.4f + 0.01f * (frame % 5), 0));
                    Assert.IsFalse(Ghost.MarkVisible || Ghost.GhostVisible, $"{name}, frame {frame}");
                }
            }

            // A frame in which the job that runs is not done.
            internal void Await()
            {
                var busy = typeof(PanelGhost).GetField("_busy", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsTrue((bool)busy.GetValue(Ghost));
                busy.SetValue(Ghost, false);
                _now += 1 / 60f;
                Ghost.Update(_wings, _now, 1 / 60f);
                busy.SetValue(Ghost, true);
            }

            internal void Frame()
            {
                Read<JobHandle>("_running").Complete();
                Unfinished = Read<PanelSpace>("_job").Found.Value.Next > 0;
                _now += 1 / 60f;
                Ghost.Update(_wings, _now, 1 / 60f);
            }

            internal int FramesToRed(Func<Vector3> way)
            {
                for (var frame = 1; frame < 300; frame++)
                {
                    if (way != null)
                    {
                        Step(way());
                    }
                    else
                    {
                        Frame();
                    }
                    if (Ghost.MarkVisible)
                    {
                        TestContext.WriteLine($"{_wings.Length} wings: red after {frame} frames");
                        return frame;
                    }
                    // As the yard does at the end of every frame.
                    Ghost.Look();
                }
                return 300;
            }

            public void Dispose()
            {
                Ghost.Dispose();
                UnityEngine.Object.Destroy(_ship);
            }

            private ClayField Clay(Vector3 place)
            {
                var design = WithTank(place, _join);
                design.Parts.RemoveAll(part => part.Id != ShipClay.Hull && part.Position != place);
                return ShipClay.Build(design);
            }

            private T Read<T>(string name)
            {
                return (T)typeof(PanelGhost).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Ghost);
            }
        }

        private struct HoldUp : IJobParallelFor
        {
            internal static volatile bool Go;
            internal static int Held;

            public void Execute(int index)
            {
                Interlocked.Increment(ref Held);
                while (!Go)
                {
                    Thread.Sleep(1);
                }
            }
        }

        private IEnumerator OpenBlockingDesign()
        {
            var design = WithTank(Blocking, ClayJoin.Soft);
            Assert.IsTrue(ShipBlueprintFile.TrySave(_yard.DraftPath, design, ShipBlueprintTests.Catalog(), out var error), error);
            var shut = BeginPick();
            yield return Within(4, () => _root.Q<Button>("design-saved") is { enabledInHierarchy: true });
            FinishPick("design-saved", shut);
            _specs = _yard.Draft.Specs;
        }

        internal static ShipBlueprint WithTank(Vector3 place, ClayJoin join)
        {
            var design = ShipBlueprintTests.Mochi();
            var tank = ShipLaunchTests.Part("tank.standard", place);
            tank.Join = join;
            design.Parts.Add(tank);
            return design;
        }
    }
}
