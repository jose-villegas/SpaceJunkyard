using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.Tools.Camera;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // The sums behind the flight view, without a scene.
    public class FlightLookTests
    {
        private const float Frame = 1 / 60f;
        private const float Planet = 17;
        // No planet of this size reaches higher, see PlanetBake.MostHigh. The Earth reaches 18.80.
        private const float Clouds = 18.85f;

        private FlightLook _look;
        private Vector3 _planet;
        private bool _reduced;

        [SetUp]
        public void Open()
        {
            _reduced = UiMotion.Reduced;
            _look = new FlightLook(60, 0, 34);
            _look.Limit(4, 180, true);
            _planet = 26 * Vector3.forward;
        }

        [TearDown]
        public void Close()
        {
            UiMotion.Reduced = _reduced;
        }

        [Test]
        public void ThePlanetNeverHidesTheShip()
        {
            var random = new System.Random(3);
            for (var i = 0; i < 3000; i++)
            {
                Open();
                var angle = random.NextDouble() * 2 * Mathf.PI;
                _planet = new Vector3(Mathf.Sin((float)angle), 0, Mathf.Cos((float)angle)) * (random.Next(2) == 0 ? 26 : 44);
                _look.Zoom((float)(0.2 + 5 * random.NextDouble()));
                _look.Move(new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f));
                Drag(new Vector2(random.Next(-360, 360), random.Next(-300, 60)));
                Run(1);
                Assert.Greater(Gap(), Clouds, $"View {i}, tilt {_look.Tilt}");
                Assert.LessOrEqual(Mathf.Abs(_look.Tilt), YardView.Steepest);
                var view = Quaternion.Inverse(_look.Rotation) * -_look.Place;
                Assert.Less(Vector3.Angle(Vector3.forward, view), 24, $"View {i} lost the ship");
            }
        }

        // The planet between the camera and the ship: the view has to go over it.
        [Test]
        public void ItWaitsBeforeItComesBackDown()
        {
            Drag(new Vector2(0, -100));
            Run(1);
            Assert.AreEqual(10, _look.Tilt, 0.01f, "Nothing in the way");
            _planet = 26 * Vector3.back;
            Run(1);
            var risen = _look.Tilt;
            Assert.Greater(risen, 30);
            _planet = 26 * Vector3.forward;
            Run(19);
            Assert.AreEqual(risen, _look.Tilt, "Too early");
            Run(2);
            Assert.That(_look.Tilt, Is.InRange(11, risen - 5), "Slowly");
            Run(5);
            Assert.AreEqual(10, _look.Tilt, 0.01f, "The chosen tilt");
        }

        [Test]
        public void ALowOrbitAtFullSpeedDoesNotMakeTheViewBob()
        {
            Drag(new Vector2(0, -100));
            var last = _look.Tilt;
            for (var second = 0f; second < 40; second += Frame)
            {
                _planet = Quaternion.Euler(0, 45 * second, 0) * (26 * Vector3.forward);
                Step();
                Assert.GreaterOrEqual(_look.Tilt, last - 1e-4f, $"Down after {second}");
                Assert.Less(_look.Tilt - last, 5, $"A jump after {second}");
                Assert.Greater(Gap(), Clouds, $"Hidden after {second}");
                last = _look.Tilt;
            }
        }

        [Test]
        public void AFingerAgainstThePlanetGetsAnswers()
        {
            _planet = 26 * Vector3.back;
            Drag(new Vector2(0, -60), false);
            var held = _look.Tilt;
            Assert.Greater(held, 31, "Held above the planet");
            _look.Turn(new Vector2(0, 4));
            Run(0.1f);
            Assert.AreEqual(held + 2, _look.Tilt, 0.05f, "Back up, at once");
            _look.Turn(new Vector2(20, 0));
            Run(0.1f);
            Assert.AreNotEqual(0, _look.Place.x, "Sideways");
            for (var pull = 0; pull < 30; pull++)
            {
                _look.Turn(new Vector2(0, -2));
                Step();
            }
            Run(0.5f);
            Assert.Less(_look.Tilt, -20, "Pulled on, it goes to the other side");
            Assert.Greater(Gap(), Clouds);
        }

        // The planet pushes the view up on the way round. That is no pull of the finger.
        [Test]
        public void ASidewaysDragStaysOnItsSideOfThePlanet([Values(0, 10, 20, 25, 30)] int tilt, [Values(-2, 2)] int points)
        {
            Drag(new Vector2(0, 2 * (tilt - 60)));
            var highest = 0f;
            _look.Hold();
            for (var i = 0; i < 360; i++)
            {
                _look.Turn(new Vector2(points, 0));
                Step();
                highest = Mathf.Max(highest, _look.Tilt);
                Assert.Greater(_look.Tilt, tilt - 0.01f, $"After {i} steps");
            }
            Assert.Greater(highest, 40, "Over the planet");
            Assert.AreEqual(tilt, _look.Tilt, 0.1f, "All the way round");
        }

        // One point up and one down again and again, as every finger does.
        [Test]
        public void AWobblyFingerKeepsTheLowTilt([Values(0, 10, 25)] int tilt, [Values(1, 2)] int wobble)
        {
            Drag(new Vector2(0, 2 * (tilt - 60)));
            _look.Hold();
            var highest = 0f;
            for (var i = 0; i < 360; i++)
            {
                _look.Turn(new Vector2(2, i % 2 == 0 ? wobble : -wobble));
                Step();
                highest = Mathf.Max(highest, _look.Tilt);
            }
            _look.LetGo();
            Run(0.5f);
            Assert.Greater(highest, 40, "Over the planet");
            Assert.AreEqual(tilt, _look.Tilt, 0.1f, "All the way round");
        }

        // 15 degrees down, half a degree or 12 up, and 15 down again: more than 20 in all, or less.
        [Test]
        public void WhatGoesBackUpIsTakenOffThePull([Values(1, 24)] int up)
        {
            RestAbove();
            Zigzag(30, 0, -1);
            // So far to the side that the raised tilt does not become the chosen one.
            Zigzag(up, 1.2f, 1);
            Zigzag(30, 0, -1);
            Assert.AreEqual(up == 1 ? -1 : 1, Mathf.Sign(_look.Tilt), $"At {_look.Tilt}");
        }

        [Test]
        public void ATremblingPullCrossesThePlanet()
        {
            RestAbove();
            var pulled = 0f;
            for (var i = 1; _look.Tilt > 40; i++)
            {
                var by = i % 8 == 0 ? 0.2f : -2;
                pulled -= by / 2;
                Assert.Less(pulled, 22, "It never crosses");
                _look.Turn(new Vector2(0, by));
                Step();
            }
            Assert.Greater(pulled, 19.9f, "Too early");
            Run(0.5f);
            Assert.Less(_look.Tilt, -40);
        }

        [Test]
        public void OnlyAFingerThatGoesMoreUpThanSidewaysTakesTheRaisedTilt([Values] bool more)
        {
            var held = RestAbove();
            Zigzag(30, more ? 1 : 1.2f, more ? 1.2f : 1);
            if (more)
            {
                Assert.Greater(_look.Tilt, held + 5, "It follows the finger up");
            }
            else
            {
                Assert.AreEqual(held, _look.Tilt, 1, "Still the planet's");
            }
        }

        [Test]
        public void AFingerThatOnlyRestedDoesNotThrowTheView([Values(-1, 0, 1)] int sideways, [Values(-1, 0, 1)] int up)
        {
            Drag(new Vector2(0, -100), false);
            _planet = 26 * Vector3.back;
            Run(1);
            var held = _look.Tilt;
            Assert.Greater(held, 40);
            _look.Turn(new Vector2(sideways, up));
            for (var i = 0; i < 30; i++)
            {
                Step();
                Assert.AreEqual(held, _look.Tilt, 1);
            }
        }

        // At 120x the planet comes and goes, and with it the least tilt that clears it.
        [Test]
        public void ADragThatEndsAgainstThePlanetWaitsToo([Values(0, 0.4f, 45)] float speed)
        {
            _planet = 26 * Vector3.back;
            Drag(new Vector2(0, -48), false);
            Assert.Greater(_look.Tilt, 40, "Held above the planet");
            var held = 0f;
            for (var second = 0f; second < 19; second += Frame)
            {
                _planet = Quaternion.Euler(0, speed * second, 0) * (26 * Vector3.back);
                Step();
                if (second < 0.4f)
                {
                    // It moves under the finger already.
                    held = _look.Tilt;
                    continue;
                }
                _look.LetGo();
                Assert.Greater(_look.Tilt, held - 1, $"Down after {second}");
            }
        }

        [Test]
        public void RestoringDuringTheWaitGoesStraightThere()
        {
            Drag(new Vector2(0, -100));
            _planet = 26 * Vector3.back;
            Run(1);
            _planet = 26 * Vector3.forward;
            Run(2);
            var last = _look.Tilt;
            Assert.Greater(last, 40, "Still up");
            _look.Restore();
            for (var i = 0; i < 30; i++)
            {
                Step();
                Assert.GreaterOrEqual(_look.Tilt, last, $"Down in step {i}");
                last = _look.Tilt;
            }
            Assert.AreEqual(60, last, 0.01f);
        }

        // The camera glides through the planet to a ship on the other side.
        [Test]
        public void AnotherShipKeepsTheChosenTilt([Values(60, 10)] int tilt, [Values(6, 10, 15, 20, 34)] int distance,
            [Values(90, 120, 180)] int apart)
        {
            Drag(new Vector2(0, 2 * (tilt - 60)));
            _look.Zoom(distance / 34f);
            Run(1);
            var from = Quaternion.Euler(0, apart, 0) * _planet;
            Glide(from, _planet);
            Run(0.4f);
            Assert.AreEqual(tilt, _look.Tilt, 0.01f, "Soon after it lands");
            Run(5);
            Assert.AreEqual(tilt, _look.Tilt, 0.01f, "Later");
        }

        // From so close no tilt takes the camera over the planet, so it does not try, not even for a part of the way.
        [Test]
        public void ACameraThatCannotClearThePlanetDoesNotClimb([Values(6, 10, 15)] int distance)
        {
            _look.Zoom(distance / 34f);
            Run(1);
            Glide(26 * Vector3.back, 26 * Vector3.forward, () => Assert.AreEqual(60, _look.Tilt, 0.01f, "On the way"));
            Assert.AreEqual(60, _look.Tilt, 0.01f);
        }

        [Test]
        public void AFingerOnTheWayToAnotherShipDoesNotHurryTheClimb()
        {
            Drag(new Vector2(0, -100));
            _look.Hold();
            Glide(26 * Vector3.forward, 26 * Vector3.back, () => _look.Turn(new Vector2(1, 0)));
            Assert.Greater(Gap(), Clouds);
        }

        [Test]
        public void TwoTapsOnTheWayToAnotherShipAreAsQuickAsEver()
        {
            Drag(new Vector2(0, -280));
            Assert.AreEqual(-80, _look.Tilt, 0.01f);
            _look.Restore();
            for (var i = 0; i < 18; i++)
            {
                _look.Step(Frame, _planet, Planet, false, _planet);
            }
            Assert.AreEqual(60, _look.Tilt, 0.01f, "After 0.3 seconds");
        }

        // Its climb is over when the camera gets there, and gentle.
        [Test]
        public void AShipBehindThePlanetIsInSightOnArrival([Values(6, 10, 20, 34)] int distance)
        {
            Drag(new Vector2(0, -100));
            _look.Zoom(distance / 34f);
            Run(1);
            Glide(26 * Vector3.forward, 26 * Vector3.back);
            Assert.Greater(Gap(), Clouds);
            var landed = _look.Tilt;
            Run(2);
            Assert.AreEqual(landed, _look.Tilt, 0.5f);
        }

        [Test]
        public void ZoomKeepsTheShipWhereItIsOnTheScreen()
        {
            _look.Move(new Vector2(0.1f, 0.2f));
            Run(1);
            var before = Quaternion.Inverse(_look.Rotation) * _look.Place / _look.Distance;
            _look.Zoom(0.3f);
            Run(2);
            var after = Quaternion.Inverse(_look.Rotation) * _look.Place / _look.Distance;
            Assert.Less(_look.Distance, 11);
            Assert.Less(Vector3.Distance(before, after), 1e-4f);
            Assert.AreEqual(0.1f, after.x, 1e-4f);
            Assert.AreEqual(0.2f, after.y, 1e-4f);
        }

        [Test]
        public void RestoringKeepsTheZoom([Values] bool reduced)
        {
            UiMotion.Reduced = reduced;
            Drag(new Vector2(500, 40));
            _look.Move(new Vector2(0.2f, 0.1f));
            _look.Zoom(2);
            Run(2);
            _look.Restore();
            Step();
            Assert.AreEqual(reduced, Quaternion.Angle(Quaternion.Euler(60, 0, 0), _look.Rotation) < 0.1f, "Jumps only with less motion");
            Run(0.5f);
            Assert.Less(Vector3.Distance(new Vector3(0, 0.5f * Mathf.Sqrt(3), -0.5f) * 68, _look.Place), 0.01f);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(60, 0, 0), _look.Rotation), 0.1f);
        }

        [Test]
        public void ADragTakesOverFromTheWayBack()
        {
            Drag(new Vector2(200, 0));
            _look.Restore();
            Run(0.1f);
            _look.Hold();
            var turn = _look.Rotation;
            Run(1);
            Assert.Less(Quaternion.Angle(turn, _look.Rotation), 0.1f);
        }

        // On the way to another ship, or with none, only the camera itself keeps out of the planet.
        [Test]
        public void WithoutASightLineOnlyTheCameraKeepsOutOfThePlanet()
        {
            _planet = 26 * Vector3.back;
            _look.Zoom(2);
            Drag(new Vector2(0, -100), false, false);
            Assert.AreEqual(10, _look.Tilt, 0.01f, "Beyond the planet");
            _look.Zoom(0.4f);
            Run(1, false);
            Assert.Greater(Vector3.Distance(_planet, _look.Place), Clouds);
            Assert.Greater(_look.Tilt, 11);
        }

        private void Drag(Vector2 by, bool release = true, bool sight = true)
        {
            _look.Hold();
            for (var i = 0; i < 20; i++)
            {
                _look.Turn(by / 20);
                Step(sight);
            }
            if (release)
            {
                _look.LetGo();
            }
            Run(0.3f, sight);
        }

        // The planet comes in the way of a finger that rests at 10 degrees. Returns the tilt it raises the view to.
        private float RestAbove()
        {
            Drag(new Vector2(0, -100), false);
            _planet = 26 * Vector3.back;
            Run(1);
            Assert.Greater(_look.Tilt, 40);
            return _look.Tilt;
        }

        // Left and right by turns, so that the view does not turn away from the planet.
        private void Zigzag(int steps, float sideways, float up)
        {
            for (var i = 0; i < steps; i++)
            {
                _look.Turn(new Vector2(i % 2 == 0 ? sideways : -sideways, up));
                Step();
            }
            Run(0.5f);
        }

        // As the camera's rig does it. Both places are those of the planet, seen from the ships.
        private void Glide(Vector3 from, Vector3 to, System.Action each = null)
        {
            var ease = 0f;
            while (ease < 1)
            {
                var last = _look.Tilt;
                _look.Step(Frame, from, Planet, false, to);
                Assert.Less(Mathf.Abs(_look.Tilt - last), 3, "A jerk on the way");
                each?.Invoke();
                from = Vector3.Lerp(from, to, CameraTracker.Glide(ref ease, Frame, 1));
            }
            _planet = to;
            Step();
        }

        private void Run(float seconds, bool sight = true)
        {
            for (var i = Mathf.RoundToInt(seconds / Frame); i > 0; i--)
            {
                Step(sight);
            }
        }

        private void Step(bool sight = true)
        {
            _look.Step(Frame, _planet, Planet, sight);
        }

        // From the middle of the planet to the line between the camera and the ship.
        private float Gap()
        {
            var eye = _look.Place;
            return Vector3.Distance(_planet, eye * Mathf.Clamp01(Vector3.Dot(_planet, eye) / eye.sqrMagnitude));
        }
    }
}
