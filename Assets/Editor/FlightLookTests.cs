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

        // Down past the planet and up again, then all the way round. The zooms are far, beyond the planet, at its edge and
        // before it.
        [Test]
        public void TheAngleIsAlwaysTheFingers([Values(180, 34, 18, 17.7f, 17, 7)] float zoom, [Values(20, 60, 500)] int speed)
        {
            _planet = 26 * Vector3.back;
            _look.Zoom(zoom / 34);
            Run(1);
            var tilt = 60f;
            var by = 2 * speed * Frame;
            foreach (var way in new[] { new Vector2(0, -by), new Vector2(0, by), new Vector2(0, -by / 2), new Vector2(by, 0) })
            {
                _look.Hold();
                for (var turned = 0f; turned < (way.x > 0 ? 360 : 110); turned += way.magnitude / 2)
                {
                    var (place, distance) = (_look.Place, _look.Distance);
                    _look.Turn(way);
                    Step();
                    tilt += way.y / 2;
                    Assert.AreEqual(tilt, _look.Tilt, 0.01f, "The planet took the angle");
                    Assert.Less(Mathf.Abs(Mathf.Log(_look.Distance / distance)), 0.032f * Vector3.Angle(place, _look.Place) + 0.001f, $"A jump at {tilt}");
                    Assert.Greater(Vector3.Distance(_planet, _look.Place), Clouds, $"In the planet at {tilt}");
                }
            }
            _look.Restore();
            Run(1);
            Assert.AreEqual(zoom, _look.Distance, 0.01f * zoom, "The chosen zoom");
        }

        [Test]
        public void FromFarAwayThePlanetChangesNothing([Values(48, 100, 180)] int zoom)
        {
            _look.Zoom(zoom / 34f);
            Run(1);
            for (var i = 0; i < 360; i++)
            {
                _look.Turn(new Vector2(2, i < 120 ? -1 : 0));
                Step();
                Assert.AreEqual(zoom, _look.Distance, 0.001f * zoom, $"After {i} degrees");
            }
        }

        [Test]
        public void TheCameraKeepsOutOfThePlanet()
        {
            var random = new System.Random(3);
            for (var i = 0; i < 3000; i++)
            {
                Open();
                _planet = Quaternion.Euler(0, 360 * (float)random.NextDouble(), 0) * ((26 + 30 * (float)random.NextDouble()) * Vector3.forward);
                _look.Zoom((float)(0.15 + 5 * random.NextDouble()));
                _look.Move(new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f));
                _look.Turn(new Vector2(0, -300 * (float)random.NextDouble()));
                for (var frame = 0; frame < 30; frame++)
                {
                    Step();
                    Assert.Greater(Vector3.Distance(_planet, _look.Place), Clouds, $"View {i}, frame {frame}");
                }
            }
        }

        // At 120x, in the lowest orbit and higher ones.
        [Test]
        public void TheUsualViewKnowsNoPlanet([Values(26, 30, 44)] int orbit, [Values(5, 18, 34, 150)] int zoom)
        {
            _look.Zoom(zoom / 34f);
            Run(1);
            for (var second = 0f; second < 10; second += Frame)
            {
                _planet = Quaternion.Euler(0, 45 * second, 0) * (orbit * Vector3.forward);
                Step();
                Assert.AreEqual(60, _look.Tilt);
                Assert.AreEqual(zoom, _look.Distance, 0.001f * zoom);
                var along = Vector3.Dot(_planet, _look.Place) / _look.Place.sqrMagnitude;
                Assert.Greater(Vector3.Distance(_planet, _look.Place * Mathf.Clamp01(along)), Clouds, "The ship is hidden");
            }
        }

        [Test]
        public void WithoutAFingerTheAngleStays()
        {
            _look.Turn(new Vector2(0, -100));
            for (var second = 0f; second < 40; second += Frame)
            {
                _planet = Quaternion.Euler(0, 45 * second, 0) * (26 * Vector3.forward);
                Step();
                Assert.AreEqual(10, _look.Tilt, 0.001f);
                Assert.Greater(Vector3.Distance(_planet, _look.Place), Clouds);
            }
        }

        [Test]
        public void AZoomThroughThePlanetWaitsUntilTheWayIsClear([Values] bool closer)
        {
            _planet = 26 * Vector3.back;
            _look.Zoom(closer ? 1 : 9 / 34f);
            Run(1);
            _look.Turn(new Vector2(0, -110));
            Run(1);
            _look.Zoom(closer ? 9 / 34f : 34 / 9f);
            Run(1);
            var beyond = _look.Distance > 26;
            Assert.AreEqual(closer, beyond, "Still on its side");
            for (var i = 0; i < 55; i++)
            {
                var last = _look.Distance;
                _look.Turn(new Vector2(0, 2));
                Step();
                Assert.Greater(Vector3.Distance(_planet, _look.Place), Clouds);
                // No more than any zoom that catches up.
                Assert.Less(Mathf.Abs(Mathf.Log(_look.Distance / last)), 0.25f, "A jump");
            }
            Run(1);
            Assert.AreEqual(closer ? 9 : 34, _look.Distance, 0.1f, "The chosen zoom");
        }

        // Round the planet, as the camera's rig goes.
        [Test]
        public void TheWayToAnotherShipKeepsOutOfThePlanet([Values(60, 10, -10)] int tilt, [Values(6, 17, 34)] int distance,
            [Values(90, 120, 179, 180)] int apart)
        {
            _look.Turn(new Vector2(0, 2 * (tilt - 60)));
            _look.Zoom(distance / 34f);
            Run(1);
            var (from, to, ease) = (_planet, Quaternion.Euler(0, apart, 0) * _planet, 0f);
            while (ease < 1)
            {
                from = Vector3.Slerp(from, to, CameraTracker.Glide(ref ease, Frame, 1));
                _look.Step(Frame, from, Planet);
                Assert.AreEqual(tilt, _look.Tilt, 0.01f);
                Assert.Greater(Vector3.Distance(from, _look.Place), Clouds);
            }
            Assert.Less(Vector3.Distance(from, to), 0.01f);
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

        private void Drag(Vector2 by)
        {
            _look.Hold();
            for (var i = 0; i < 20; i++)
            {
                _look.Turn(by / 20);
                Step();
            }
        }

        private void Run(float seconds)
        {
            for (var i = Mathf.RoundToInt(seconds / Frame); i > 0; i--)
            {
                Step();
            }
        }

        private void Step()
        {
            _look.Step(Frame, _planet, Planet);
        }
    }
}
