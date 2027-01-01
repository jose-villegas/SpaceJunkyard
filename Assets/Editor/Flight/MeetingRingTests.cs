using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests.Flight
{
    public class MeetingRingTests
    {
        private const float Frame = 1f / 60;
        // Of the screen, for a step in space.
        private const float Points = 20;
        private GameObject _eye;
        private MeetingRing _ring;

        [SetUp]
        public void Begin()
        {
            _eye = new GameObject("Eye");
            _ring = new MeetingRing("Ring", new VisualElement(), _eye.transform, null);
        }

        [TearDown]
        public void End()
        {
            UiMotion.Reduced = false;
            // Destroy works in Play Mode only, and finds nothing left to do here.
            foreach (var part in _eye.GetComponentsInChildren<MeshFilter>())
            {
                Object.DestroyImmediate(part.sharedMesh);
            }
            Object.DestroyImmediate(_eye);
            for (var mesh = 0; mesh < 3; mesh++)
            {
                LogAssert.Expect(LogType.Error, new Regex("^Destroy may not be called from edit mode"));
            }
            _ring.Dispose();
        }

        [Test]
        public void ItOpensEvenlyAllTheWay()
        {
            Run(Waiting(), 1);
            Assert.IsTrue(_ring.Visible && _ring.Opened == 0);
            var usual = 1 / (MeetingRing.OpenSeconds / Frame);
            for (var (i, last) = (1, 0f); _ring.Opened < 1; i++)
            {
                Run(Opening(100), Frame);
                var step = _ring.Opened - last;
                last = _ring.Opened;
                var share = i * usual;
                Assert.That(step / usual, Is.InRange(share is > 0.1f and < 0.9f ? 0.5f : 0, 1.7f), $"At {share:P0}");
                Assert.LessOrEqual(i * Frame, MeetingRing.OpenSeconds + 2 * Frame);
            }
        }

        // Left for it in real time, and how long it takes then.
        [TestCase(10, 3)]
        [TestCase(1.2f, 1.2f)]
        [TestCase(0.1f, 0.25f)]
        public void WithLittleTimeLeftItIsOpenAtIgnition(float left, float takes)
        {
            Run(Waiting(), 1);
            var time = 0f;
            for (; _ring.Opened < 1 && time < 5; time += Frame)
            {
                Run(Opening(Mathf.Max(0, left - time)), Frame);
            }
            Assert.AreEqual(takes, time, 3 * Frame);
        }

        [Test]
        public void HalfOpenItGoesOnFromWhatIsSeen()
        {
            Run(Waiting(), 1);
            Run(Opening(100), 1.5f);
            var half = _ring.Opened;
            Assert.That(half, Is.InRange(0.4f, 0.7f));
            // The time runs slower, so there would be more of it left.
            Run(Waiting(), 0.5f);
            Assert.Greater(_ring.Opened, half);

            // No trip any more.
            half = _ring.Opened;
            Run(default, Frame);
            Assert.That(half - _ring.Opened, Is.InRange(0, 0.2f));
            Run(default, UiMotion.Long);
            Assert.IsFalse(_ring.Visible || _ring.Opened > 0 || _ring.Opening);
        }

        [Test]
        public void ItLeavesOnlyWithItsOwnShip([Values] bool same)
        {
            Run(Opening(0), 1);
            var goal = new MeetingRing.Goal { Ship = same ? Ship(1) : Ship(2), Changed = !same, Passed = true };
            Run(goal, Frame);
            goal.Changed = false;
            Run(goal, Frame);
            Assert.AreEqual(same, Field("_leaving") > 0);
            Run(goal, 0.5f);
            Assert.IsFalse(_ring.Visible);
            Run(goal, 0.5f);
            Assert.IsFalse(_ring.Visible || _ring.Moving, "And stays away");
        }

        [Test]
        public void PlannedAnewItGlidesALittleWayAndFadesOverAFarOne()
        {
            var goal = Waiting();
            Run(goal, 1);
            goal.Place.x += 0.5f;
            goal.Changed = true;
            var before = _ring.Place;
            Run(goal, Frame);
            Assert.Less(math.distance(before, _ring.Place) * Points, 2);
            goal.Changed = false;
            Run(goal, 0.3f);
            Assert.AreEqual(goal.Place.x, _ring.Place.x, 1e-4f);

            before = _ring.Place;
            goal.Place.x += 5;
            goal.Changed = true;
            Run(goal, Frame);
            goal.Changed = false;
            Run(goal, 0.1f);
            Assert.AreEqual(before, _ring.Place);
            Run(goal, 0.5f);
            Assert.AreEqual(goal.Place.x, _ring.Place.x);
            Assert.AreEqual(1, Field("_seen"));
        }

        [Test]
        public void WithLessMotionItOnlyFades()
        {
            UiMotion.Reduced = true;
            Run(Waiting(), 1);
            for (var (i, last) = (0, 0f); i < 60; i++)
            {
                var seen = Field("_seen");
                Run(Opening(100), Frame);
                Assert.IsTrue(_ring.Opened == last || Field("_seen") == 0, "It changes its shape out of sight");
                Assert.Less(Mathf.Abs(Field("_seen") - seen), 0.2f);
                last = _ring.Opened;
            }
            Assert.AreEqual((1f, 1f), (_ring.Opened, Field("_seen")));
        }

        // The worst there is: it opens while the view turns.
        [Test]
        public void AnOpenRingMakesNoGarbage()
        {
            Run(Opening(100), 1);
            Show(0);
            NoGarbage.InFrames(600, i =>
            {
                _ring.Follow(Opening(100), Points, Frame / 10);
                Show(i);
            });
        }

        [Test]
        public void OnlyWhatChangesItsShapeIsWrittenAnew()
        {
            var arrow = Parts("_arrowMesh");
            var all = Parts("_arrowMesh", "_farMesh", "_nearMesh");
            Run(Opening(100), 1.5f);
            Show(0);
            Written(all);
            Show(0);
            Assert.Zero(Written(all), "Nothing has changed");
            Run(Opening(100), Frame);
            Show(0);
            Assert.AreEqual(3, Written(all), "The gap and the arrow grow");
            Run(Opening(100), 2);
            Assert.AreEqual(1, _ring.Opened);
            Show(0);
            Written(all);
            for (var turn = 1; turn <= 360; turn++)
            {
                Show(turn);
                Assert.Zero(Written(arrow), $"The arrow only turns, here by {turn}");
            }
        }

        private void Show(int turn) => _ring.Show(new Vector3(0, 0, 50), Quaternion.Euler(-40, turn, 0), 500, 1, Color.white, Color.red);

        private Mesh[] Parts(params string[] names) => System.Array.ConvertAll(names, name =>
            (Mesh)typeof(MeetingRing).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(_ring));

        // How many since the last time. A point far away stays in each until then.
        private static int Written(Mesh[] meshes)
        {
            var away = 1000 * Vector3.one;
            var count = 0;
            foreach (var mesh in meshes)
            {
                var points = mesh.vertices;
                count += points[0] == away ? 0 : 1;
                points[0] = away;
                mesh.vertices = points;
            }
            return count;
        }

        private void Run(in MeetingRing.Goal goal, float seconds)
        {
            for (var time = Frame / 2; time < seconds; time += Frame)
            {
                _ring.Follow(goal, Points, Frame);
            }
        }

        private static Entity Ship(int number) => new() { Index = number, Version = 1 };

        private static MeetingRing.Goal Waiting() => new() { Ship = Ship(1), Shown = true, Place = new float3(0, 0, 26), Push = 0.02f };

        private static MeetingRing.Goal Opening(float left)
        {
            var goal = Waiting();
            (goal.Open, goal.Left) = (true, left);
            return goal;
        }

        private float Field(string name) =>
            (float)typeof(MeetingRing).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(_ring);
    }
}
