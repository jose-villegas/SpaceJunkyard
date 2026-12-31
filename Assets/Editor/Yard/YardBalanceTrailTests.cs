using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard
{
    public class YardBalanceTrailTests
    {
        private const float Frame = 1 / 60f;

        private ShipCatalog _catalog;
        private ShipDraft _draft;
        private YardBalancePreview _preview;
        private YardBalanceTrail _trail;
        private bool _reduced;

        [SetUp]
        public void SetUp()
        {
            (_reduced, UiMotion.Reduced) = (UiMotion.Reduced, false);
            _catalog = ShipBlueprintTests.Catalog();
            _draft = new ShipDraft(_catalog, ShipBlueprintTests.Mochi());
            _preview = new YardBalancePreview(_catalog);
            _trail = new YardBalanceTrail();
        }

        [TearDown]
        public void TearDown()
        {
            _preview.Dispose();
            UiMotion.Reduced = _reduced;
        }

        [Test]
        public void ADragWithLateAnswersIsOneMotion()
        {
            Answer(Push(0, 2));
            _trail.Follow(_preview, Frame, true);
            var length = _trail.Push.magnitude;
            Assert.AreEqual(2 * YardBalanceTrail.OneEngine, length, 0.01f);
            var share = UiMotion.Follow(Frame);
            for (var frame = 1; frame <= 240; frame++)
            {
                MoveTank(frame);
                var late = frame % 8 != 0;
                // The way round, right to the opposite of where it began.
                var exact = Push(180 * Mathf.Sin(frame * 0.05f), 2 + 0.3f * Mathf.Sin(frame));
                Answer(late ? null : exact);
                Assert.AreEqual(!late, _preview.HasAnswer);
                Assert.AreEqual(late ? 0 : exact.Push, _preview.Balance.Push, "What the preview says is exact or nothing");
                Assert.AreEqual(late, _preview.Throttles.IsEmpty);
                var before = (_trail.Push, _trail.Centre);
                _trail.Follow(_preview, Frame, false);
                Assert.Greater(_trail.Push.magnitude, 0.8f * length, $"Frame {frame}");
                Assert.LessOrEqual(Vector3.Angle(before.Push, _trail.Push), 180 * share + 0.1f, $"Frame {frame}");
                var left = _preview.Fault.Centre - before.Centre;
                Assert.LessOrEqual((_trail.Centre - before.Centre).magnitude, left.magnitude * share + 0.002f, $"Frame {frame}");
                Assert.AreEqual(2, _trail.Engines.Count);
                Assert.IsTrue(_trail.Engines.All(engine => engine.Presence == 1 && engine.Share == 1));
            }
        }

        [Test]
        public void ALeanStaysWhileItsAnswerIsLateAndGoesWithARefusal()
        {
            Answer(Push(0, 2), 8);
            _trail.Follow(_preview, Frame, true);
            AssertLean(8);
            for (var frame = 1; frame <= 60; frame++)
            {
                MoveTank(frame);
                var late = frame % 8 != 0;
                Answer(late ? null : Push(0, 2), 8);
                Assert.AreEqual(late, _preview.Ways.IsEmpty);
                _trail.Follow(_preview, Frame, false);
                AssertLean(8);
            }
            Turn(1);
            Answer(null);
            Pass(2);
            AssertLean(8);

            Answer(default(ShipBalance));
            Pass(2);
            AssertLean(0);
            MoveTank(1);
            MoveTank(2);
            Answer(null);
            Pass(2);
            AssertLean(0);
            Answer(Push(0, 2), 5);
            Pass(2);
            AssertLean(5);
        }

        [Test]
        public void ItSettlesInAFifthOfASecondAtAnyRateAndThenRests()
        {
            var seen = new Vector3[2];
            foreach (var (index, rate) in new[] { (0, 30), (1, 120) })
            {
                Answer(Push(0, 2));
                _trail.Follow(_preview, Frame, true);
                Turn(1);
                Answer(Push(90, 1));
                for (var i = 0; i < rate / 5; i++)
                {
                    _trail.Follow(_preview, 1f / rate, false);
                    Assert.LessOrEqual(Vector3.Angle(Vector3.left, _trail.Push), 90.1f, "It never goes past its goal");
                    Assert.GreaterOrEqual(_trail.Push.magnitude, YardBalanceTrail.OneEngine);
                }
                seen[index] = _trail.Push;
                Assert.Less(Vector3.Angle(Aim(90), _trail.Push), 5);
                Pass(2);
                var version = _trail.Version;
                Pass(1);
                Assert.AreEqual(version, _trail.Version, "Nothing is drawn anew once it rests");
                Turn(1);
            }
            Assert.Less(Vector3.Distance(seen[0], seen[1]), 0.05f);
        }

        [Test]
        public void OnlyTheEngineThatComesOrGoesGrowsOrShrinks()
        {
            Answer(Push(0, 2));
            _trail.Follow(_preview, Frame, true);
            var kept = _trail.Engines.ToArray();
            Assert.IsTrue(_draft.TryAdd("drive.booster", new Vector3(-1.35f, -1.9f, 0)));
            Answer(Push(0, 2));
            _trail.Follow(_preview, Frame, false);
            CollectionAssert.IsSubsetOf(kept, _trail.Engines);
            Assert.IsTrue(kept.All(engine => engine.Presence == 1 && engine.Share == 1));
            Assert.AreEqual(3, _trail.Engines.Count);
            Assert.That(_trail.Engines[2].Presence, Is.GreaterThan(0).And.LessThan(0.5f));
            Pass(1);
            Assert.AreEqual(1, _trail.Engines[2].Presence);

            _draft.Remove(1);
            Answer(null);
            _trail.Follow(_preview, Frame, false);
            Assert.That(kept[0].Presence, Is.GreaterThan(0.5f).And.LessThan(1));
            Assert.AreEqual(1, kept[1].Presence);
            Pass(1);
            CollectionAssert.DoesNotContain(_trail.Engines, kept[0]);

            _draft.Undo();
            Answer(null);
            _trail.Follow(_preview, Frame, false);
            Assert.AreEqual(1, kept[1].Presence, "Undo brings new parts, and those that stood still are the same");
            CollectionAssert.Contains(_trail.Engines, kept[1]);
        }

        [Test]
        public void ThePushGrowsOnlyFirstAndGoesWithTheLastEngine()
        {
            Answer(null);
            _trail.Follow(_preview, Frame, true);
            Assert.AreEqual(Vector3.zero, _trail.Push);
            Turn(1);
            Answer(Push(30, 2));
            _trail.Follow(_preview, Frame, false);
            Assert.That(_trail.Push.magnitude, Is.GreaterThan(0).And.LessThan(YardBalanceTrail.OneEngine));
            Assert.Less(Vector3.Angle(Aim(30), _trail.Push), 0.1f, "It grows in its own direction");
            Pass(1);
            _draft.Remove(2);
            _draft.Remove(1);
            Answer(null);
            Pass(1);
            Assert.AreEqual(Vector3.zero, _trail.Push);
            CollectionAssert.IsEmpty(_trail.Engines);
        }

        [Test]
        public void AtTheLimitThePictureWaitsAndTheAnswerDoesNot()
        {
            Answer(Push(0, 2));
            _trail.Follow(_preview, Frame, true);
            for (var i = 0; i < 40; i++)
            {
                Turn(2);
                Search();
                Assert.AreEqual(i % 2 != 0, _preview.Balance.Flies, "The exact answer changes at once");
                for (var frame = 0; frame < 6; frame++)
                {
                    _trail.Follow(_preview, Frame, false);
                    Assert.AreEqual(YardBalanceTrail.Picture.Push, _trail.Shown);
                }
            }
            Turn(2);
            Search();
            Pass(0.25f);
            Assert.AreEqual(YardBalanceTrail.Picture.Push, _trail.Shown);
            Pass(0.1f);
            Assert.AreEqual(YardBalanceTrail.Picture.Opposed, _trail.Shown);
            Assert.Greater(_trail.Push.magnitude, YardBalanceTrail.OneEngine, "The push keeps its length while it fades");
            Turn(2);
            Answer(Push(0, 2));
            _trail.Follow(_preview, Frame, false);
            Assert.AreEqual(YardBalanceTrail.Picture.Push, _trail.Shown, "The finished check counts at once");
        }

        [Test]
        public void AnotherShipStartsAfreshWithoutTheRedMarksOfTheOneBefore()
        {
            Turn(2);
            Answer(default(ShipBalance));
            _trail.Follow(_preview, Frame, true);
            Assert.AreEqual(YardBalanceTrail.Picture.Opposed, _trail.Shown);
            _draft.Load(ShipBlueprintTests.Mochi());
            Answer(null);
            _trail.Follow(_preview, Frame, false);
            Assert.AreEqual(YardBalanceTrail.Picture.Push, _trail.Shown);
            Assert.AreEqual(Vector3.zero, _trail.Push);
            Assert.AreEqual(_preview.Fault.Centre, _trail.Centre);
        }

        [Test]
        public void WithLessMotionItJumpsButKeepsTheLastAnswer()
        {
            UiMotion.Reduced = true;
            Answer(Push(0, 2));
            _trail.Follow(_preview, Frame, true);
            var push = _trail.Push;
            MoveTank(20);
            Answer(null);
            _trail.Follow(_preview, Frame, false);
            Assert.AreEqual(push, _trail.Push);
            Assert.AreEqual(_preview.Fault.Centre, _trail.Centre);
            Answer(Push(90, 1));
            _trail.Follow(_preview, Frame, false);
            Assert.Less(Vector3.Distance(Aim(90) * YardBalanceTrail.OneEngine, _trail.Push), 0.01f);
        }

        // The finished check of the design as it is now, or none yet.
        private void Answer(ShipBalance? answer, float lean = 0)
        {
            var throttles = Enumerable.Repeat(1f, _draft.Blueprint.Parts.Count).ToArray();
            var engines = _draft.Blueprint.Parts.Where(part => _catalog.TryFind(part.Id, out var module) && module.BurnSeconds > 0)
                .Select(part => new ShipEngine { Direction = Quaternion.Euler(0, lean, 0) * Axis(ShipBalanceJob.FullThrust(part, 1)) });
            _preview.Show(_draft, default, true, false, answer, throttles, engines.ToArray());
            if (answer is { } balance)
            {
                _draft.Balance(balance);
            }
        }

        private void AssertLean(float degrees)
        {
            for (var i = 0; i < _preview.Engines.Length; i++)
            {
                var way = Quaternion.Euler(0, degrees, 0) * Axis(_preview.Engines[i]);
                Assert.Less(Vector3.Distance(way, _trail.Engines[i].Way), 0.005f);
            }
        }

        private static Vector3 Axis(in Engine engine) => (float3)math.normalizesafe(engine.Push);

        // The live answer, however long it takes.
        private void Search()
        {
            _preview.Show(_draft, default, true, true, null);
            var worker = typeof(YardBalancePreview).GetField("_worker", BindingFlags.Instance | BindingFlags.NonPublic);
            ((JobHandle)worker.GetValue(_preview)).Complete();
            _preview.Show(_draft, default, true, false, null);
            Assert.IsTrue(_preview.HasAnswer);
        }

        private void Pass(float seconds)
        {
            for (var left = seconds; left > Frame / 2; left -= Frame)
            {
                _trail.Follow(_preview, Frame, false);
            }
        }

        private void MoveTank(int frame)
        {
            var tank = _draft.Blueprint.Parts.FindIndex(part => part.Id == "tank.standard");
            var part = _draft.Blueprint.Parts[tank];
            // Back and forth, too far for the last answer.
            _draft.Place(tank, new Vector3(part.Position.x, -0.9f - 0.4f * (frame % 2), 0), part.Rotation);
        }

        private void Turn(int engine)
        {
            var part = _draft.Blueprint.Parts[engine];
            Assert.IsTrue(_draft.Place(engine, part.Position, Quaternion.Euler(0, 180, 0) * part.Rotation));
        }

        private static Vector3 Aim(float degrees) => Quaternion.Euler(0, degrees, 0) * Vector3.left;

        private static ShipBalance Push(float degrees, float push)
        {
            return new ShipBalance { Forward = (float3)Aim(degrees), Push = push, BurnSeconds = 1 };
        }
    }
}
