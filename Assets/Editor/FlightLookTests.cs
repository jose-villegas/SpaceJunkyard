using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // The sums behind the flight view, without a scene.
    public class FlightLookTests
    {
        private const float Frame = 1 / 60f;
        private const float Planet = 17;
        // Where the clouds end.
        private const float Clouds = 18.3f;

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
