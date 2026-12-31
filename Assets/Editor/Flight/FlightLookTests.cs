using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Tools.Camera;
using UnityEngine;

namespace SpaceJunkyard.Tests.Flight
{
    // The sums behind the flight view, without a scene.
    public class FlightLookTests
    {
        private const float Frame = 1 / 60f;
        private const float Planet = 17;
        // As near as the camera may come to its centre. No planet of this size reaches above 18.85.
        private const float Clear = 1.15f * Planet - 0.01f;
        // From a third of the ring ahead, a ship goes down to here to wait for its pocket or station. No way is lower.
        private const float Lowest = 23.16f;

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

        // Down past the planet, with the finger as heavy as it gets, and the same way back.
        [Test]
        public void TheCameraSlidesSoftlyToTheShipAndBack([Values(Lowest, 26)] float orbit, [Values(9, 18, 34, 48)] int zoom, [Values(10, 60, 200)] int speed)
        {
            // As close as most ships are seen from. A larger one has no room before the planet in the lowest orbit.
            _look.Limit(3.5f, 180, true);
            _planet = orbit * Vector3.back;
            _look.Zoom(zoom / 34f);
            Run(1);
            var degrees = speed * Frame;
            var (strokes, step) = (0, 0f);
            void Turn(float way)
            {
                var (tilt, distance) = (_look.Tilt, _look.Distance);
                _look.Hold();
                _look.Turn(new Vector2(0, 2 * way * degrees));
                Step();
                var now = Mathf.Log(_look.Distance / distance);
                Assert.That(way * (_look.Tilt - tilt), Is.InRange(0, degrees + 0.01f), "Not the finger's way");
                Assert.Less(Mathf.Abs(now), Mathf.Min(0.055f * degrees, 0.095f) + 0.001f, $"Too fast at {tilt}");
                Assert.Less(Mathf.Abs(now - step), 0.075f, $"A jolt at {tilt}");
                Assert.Greater(Seen(), Planet, $"The ship is hidden at {tilt}");
                step = now;
            }
            while (_look.Tilt > -60 && strokes * degrees < 300)
            {
                Turn(-1);
                strokes++;
            }
            Assert.Less(strokes * degrees, speed > 60 ? 280 : 190, "Too heavy");
            // The direction changes, and so may the slide.
            step = -step;
            for (; strokes > 0; strokes--)
            {
                Turn(1);
            }
            Assert.AreEqual(60, _look.Tilt, 1.5f, "Another way back");
            Run(0.5f);
            Assert.AreEqual(zoom, _look.Distance, 0.01f * zoom, "The chosen zoom");
        }

        // The farthest place beyond the planet is 54.05. Close to that the camera only draws back to it.
        [Test]
        public void ASlideToTheShipBeginsNoFartherThan([Values(50, 52, 53, 54)] int zoom)
        {
            _planet = 26 * Vector3.back;
            _look.Zoom(zoom / 34f);
            Run(1);
            Turn(new Vector2(0, -120), 60);
            Assert.That(_look.Distance, zoom > 51 ? Is.InRange(zoom, 54.1f) : Is.InRange(6, 8));
        }

        [Test]
        public void FromFarAwayThePlanetChangesNothing([Values(55, 100, 180)] int zoom)
        {
            _look.Zoom(zoom / 34f);
            Run(1);
            var tilt = 60f;
            for (var i = 0; i < 360; i++)
            {
                _look.Turn(new Vector2(2, i < 120 ? -1 : 0));
                Step();
                tilt -= i < 120 ? 0.5f : 0;
                Assert.AreEqual(tilt, _look.Tilt, 0.01f, "The planet held the finger");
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
                    Assert.Greater(Vector3.Distance(_planet, _look.Place), Clear, $"View {i}, frame {frame}");
                }
            }
        }

        // At 120x, in the lowest orbit and higher ones.
        [Test]
        public void TheUsualViewKnowsNoPlanet([Values(Lowest, 26, 30, 44)] float orbit, [Values(5, 13, 18, 34, 150)] int zoom)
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
                Assert.Greater(Vector3.Distance(_planet, _look.Place * Mathf.Clamp01(along)), Clear, "The ship is hidden");
            }
        }

        // Nothing moves but the view, so nothing else could clear the way.
        [Test]
        public void TwoTapsBringTheZoomBackWhilePaused([Values(Lowest, 26)] float orbit, [Values(9, 34)] int zoom)
        {
            _planet = orbit * Vector3.back;
            _look.Zoom(zoom / 34f);
            Run(1);
            Turn(new Vector2(0, -110), 60);
            Assert.Greater(Mathf.Abs(_look.Distance - zoom), 1, "The planet is in the way");
            _look.Restore();
            Run(2);
            Assert.AreEqual(zoom, _look.Distance, 0.001f * zoom, "The chosen zoom");
        }

        [Test]
        public void RememberingBringsBackTheSideOfThePlanet()
        {
            FlyBehind();
            var distance = _look.Distance;
            var back = _look.Remember();
            _look.Restore();
            Run(1);
            Turn(new Vector2(0, -110), 60);
            Run(1);
            Assert.Less(_look.Distance, 26, "Before the planet");
            back();
            Step();
            Assert.AreEqual(distance, _look.Distance, 0.01f);
        }

        // The planet comes between them and goes again, and all that changes is the distance.
        [Test]
        public void WithoutAFingerTheViewStays([Values(Lowest, 26)] float orbit, [Values(10, 0, -20)] int tilt)
        {
            _planet = orbit * Vector3.forward;
            Turn(new Vector2(0, 2 * (tilt - 60)), 60);
            var (last, hidden) = (_look.Distance, 0);
            for (var second = 0f; second < 40; second += Frame)
            {
                _planet = Quaternion.Euler(0, 45 * second, 0) * (orbit * Vector3.forward);
                Step();
                Assert.AreEqual(tilt, _look.Tilt, 0.001f);
                Assert.Less(Mathf.Abs(Mathf.Log(_look.Distance / last)), 0.02f, "A jerk");
                Assert.That(_look.Distance, Is.InRange(33.9f, orbit + 1.66f * Planet), "Beyond the planet");
                if (Vector3.Angle(_planet, _look.Place) < 25)
                {
                    hidden++;
                    Assert.Greater(Vector3.Distance(_planet, _look.Place), Planet + 10.9f, "Too deep into the planet");
                }
                last = _look.Distance;
            }
            Assert.Greater(hidden, 60);
        }

        [Test]
        public void ATurnBringsAHiddenShipBackInSight([Values(50, 60)] int up)
        {
            FlyBehind();
            Assert.Less(Seen(), Planet, "In sight already");
            Turn(new Vector2(0, 60), 30);
            Turn(new Vector2(0, -60), 30);
            Assert.Greater(_look.Distance, 50, "Through the planet to the ship");
            var last = _look.Distance;
            Turn(new Vector2(0, 2 * up), 60, () =>
            {
                Assert.Less(Mathf.Abs(Mathf.Log(_look.Distance / last)), 0.03f, "A jerk");
                last = _look.Distance;
            });
            Assert.Greater(Seen(), Planet, "The way is clear");
            Turn(new Vector2(0, -150), 90, () =>
            {
                Assert.Less(Mathf.Abs(Mathf.Log(_look.Distance / last)), 0.095f, "A jerk");
                Assert.Greater(Seen(), Planet, "Hidden again");
                last = _look.Distance;
            });
            Assert.Less(_look.Distance, 12, "The camera is at the ship");
        }

        // At 120x. The ship goes on, and brings the planet faster than the camera may slide.
        [Test]
        public void AFingerThatLetsGoInTheSlideLeavesTheShipInSight([Values(Lowest, 26)] float orbit, [Values(1, 5, 10, 20, 40)] int degrees)
        {
            var before = 0f;
            void Fly(float angle) => _planet = Quaternion.Euler(0, angle, 0) * (orbit * Vector3.back);
            Turn(new Vector2(0, -110), 60);
            Fly(-61);
            Run(1);
            Turn(new Vector2(-2 * degrees, 0), degrees);
            var last = _look.Distance;
            for (var second = 0f; second < 20; second += Frame)
            {
                Fly(-61 + 45 * second);
                Step();
                var step = Mathf.Log(_look.Distance / last);
                Assert.Less(Mathf.Abs(step), 0.095f, "A jerk");
                Assert.Less(Mathf.Abs(step - before), 0.06f, "A jolt");
                Assert.AreEqual(5, _look.Tilt, 0.01f, "Turned without a finger");
                Assert.Greater(Vector3.Distance(_planet, _look.Place), Clear);
                if (_look.Distance < 25 || last < 25)
                {
                    Assert.Greater(Seen(), Planet, "The ship is hidden");
                }
                (last, before) = (_look.Distance, step);
            }
            _planet = orbit * Vector3.forward;
            Turn(new Vector2(20, 0), 30);
            Run(1);
            Turn(new Vector2(20, 0), 30);
            Assert.AreEqual(34, _look.Distance, 0.5f, "A turn brings back the chosen zoom");
        }

        // Wherever the planet hides the ship, for close zooms as well.
        [Test]
        public void BeyondThePlanetItsGroundIsNeverClose([Values(Lowest, 26)] float orbit, [Values(18, 24, 34, 50)] int zoom)
        {
            _planet = orbit * Vector3.forward;
            _look.Zoom(zoom / 34f);
            Run(1);
            Turn(new Vector2(0, -110), 60);
            var seen = 0;
            for (var angle = 90; angle <= 180; angle++)
            {
                _planet = Quaternion.Euler(0, angle, 0) * (orbit * Vector3.forward);
                Run(0.3f);
                if (Seen() < Planet && Vector3.Dot(_planet, _look.Place) > 0)
                {
                    seen++;
                    Assert.Greater(Vector3.Distance(_planet, _look.Place), Planet + 10.99f, $"{angle} degrees round");
                }
            }
            Assert.Greater(seen, 30);
        }

        [Test]
        public void AtTheShipTheCameraWaits([Values(30, 60, 120)] int rate, [Values] bool ahead)
        {
            _planet = 26 * Vector3.back;
            Turn(new Vector2(0, -110), 60);
            Run(1);
            var distance = _look.Distance;
            Assert.Less(distance, 8);
            _planet = ahead ? 26 * Vector3.forward : Quaternion.Euler(0, 40, 0) * _planet;
            for (var i = 0; i < 300 * rate; i++)
            {
                _look.Step(1f / rate, _planet, Planet);
            }
            Assert.AreEqual(distance, _look.Distance, 0.001f, "It crept away");
        }

        // At 1x the ship takes minutes to leave the planet behind.
        [Test]
        public void ASlowShipDoesNotTakeTheCameraAway([Values(30, 120)] int rate)
        {
            _planet = 26 * Vector3.back;
            Turn(new Vector2(0, -110), 60);
            Run(1);
            var distance = _look.Distance;
            for (var i = 0; i < 160 * rate; i++)
            {
                _planet = Quaternion.Euler(0, 0.375f * i / rate, 0) * (26 * Vector3.back);
                _look.Step(1f / rate, _planet, Planet);
            }
            Assert.AreEqual(distance, _look.Distance, 0.1f);
        }

        // The ship goes down to where it has no room before the planet, or another one is too large. The camera goes round.
        [Test]
        public void WithoutRoomTheCameraLeavesTheShipSoftly([Values(0, 5, 30)] int tilt, [Values] bool lower)
        {
            _look.Limit(lower ? 5.4f : 3.5f, 180, true);
            _planet = (lower ? 26 : Lowest) * Vector3.back;
            Turn(new Vector2(0, 2 * (tilt - 60) - 40), 90);
            Run(1);
            Assert.Less(_look.Distance, 12, "Not at the ship");
            _look.Limit(5.4f, 180, true);
            for (var i = 0; i < 600; i++)
            {
                var last = _look.Place + (_planet.magnitude - 26) * Vector3.forward;
                _planet = (lower ? Mathf.Max(Lowest, 26 - 0.01f * i) : Lowest) * Vector3.back;
                Step();
                Assert.Greater(Vector3.Distance(_planet, _look.Place), Clear);
                Assert.Less(Vector3.Distance(last, _look.Place + (_planet.magnitude - 26) * Vector3.forward), 6.25f, $"A jump in frame {i}");
            }
            Assert.Greater(_look.Distance, 5.3f, "Closer than the ship allows");
        }

        // The planet hides the ship already, and rests or hardly moves. The camera has all the time to go round.
        [Test]
        public void BehindThePlanetTheCameraDrawsBackWithoutALeap([Values(4.5f, 5.4f, 6.5f, 7.8f)] float near, [Values(0, 0.375f)] float speed,
            [Values(30, 60, 120)] int rate)
        {
            for (var tilt = 0; tilt <= 30; tilt += 5)
            {
                for (var aside = -25; aside <= 25; aside += 5)
                {
                    Open();
                    _look.Limit(2.7f, 180, true);
                    _planet = Quaternion.Euler(0, aside, 0) * (Lowest * Vector3.back);
                    Turn(new Vector2(0, 2 * (tilt - 60) - 40), 90);
                    Run(1);
                    _look.Limit(near, 180, true);
                    var (began, last) = (false, 0f);
                    for (var i = 0; i < 2 * rate; i++)
                    {
                        _planet = Quaternion.Euler(0, aside + speed * i / rate, 0) * (Lowest * Vector3.back);
                        var distance = _look.Distance;
                        _look.Step(1f / rate, _planet, Planet);
                        var now = Mathf.Log(_look.Distance / distance) * rate;
                        // It is under way from its second frame on.
                        Assert.Less(now, began ? last + 1 : 5.5f, $"A leap in frame {i}, tilt {tilt}, planet {aside} aside");
                        (began, last) = (began || now > 1, now);
                    }
                }
            }
        }

        // The planet swings aside while the camera begins to go round it.
        [Test]
        public void OnTheWayToALargeShipTheCameraDoesNotLeap([Values(0, 10, 30)] int tilt, [Values(9, 34)] int zoom, [Values] bool low,
            [Values(30, 90, 150, 179)] int apart)
        {
            _look.Limit(3.5f, 180, true);
            _planet = (low ? Lowest : 26) * Vector3.back;
            _look.Zoom(zoom / 34f);
            Run(1);
            Turn(new Vector2(0, 2 * (tilt - 60)), 90);
            Run(1);
            _look.Limit(low ? 5.4f : 8, 180, true);
            _look.Centre();
            var (from, to, ease) = (-_planet, Quaternion.Euler(0, apart, 0) * -_planet, 0f);
            var pace = CameraTracker.Pace(from, to);
            while (ease < 1)
            {
                var last = _look.Place;
                from = CameraTracker.Round(from, to, ref ease, Frame, pace);
                _planet = -from;
                Step();
                Assert.Greater(Vector3.Distance(_planet, _look.Place), Clear);
                Assert.Less(Vector3.Distance(last, _look.Place), 5, $"A leap {ease} of the way");
            }
        }

        // From every angle that hands can choose. It keeps that angle wherever the planet leaves the next ship in view.
        [Test]
        public void AFlightEndsWithTheShipInView([Values(Lowest, 26)] float orbit, [Values(2.7f, 5.4f, 7.8f)] float near,
            [Values] bool slid)
        {
            var starts = new List<(int Zoom, int Tilt, int Yaw, int Apart)>();
            foreach (var zoom in new[] { 9, 16, 34, 70 })
            {
                for (var tilt = -85; tilt <= 85; tilt += 34)
                {
                    for (var yaw = 0; yaw < 360; yaw += 60)
                    {
                        for (var apart = 30; apart < 360; apart += 100)
                        {
                            starts.Add((zoom, tilt, yaw, apart));
                        }
                    }
                }
            }
            var turned = 0;
            CheckAll(starts, (test, start) =>
            {
                var fault = test.EndFlight(orbit, near, slid, start, out var turns);
                Interlocked.Add(ref turned, turns ? 1 : 0);
                return fault;
            });
            Assert.Greater(turned, 0);
        }

        // One flight from one view. What is wrong at its end, or null, and whether the view had to turn.
        private string EndFlight(float orbit, float near, bool slid, (int Zoom, int Tilt, int Yaw, int Apart) start, out bool turned)
        {
            _look = new FlightLook(60, 0, 34);
            _look.Limit(2.7f, 180, true);
            _planet = slid ? 26 * Vector3.back : 1000 * Vector3.up;
            Step();
            _look.Zoom(start.Zoom / 34f);
            Turn(new Vector2(2 * start.Yaw, 2 * (start.Tilt - 60)), 90);
            _planet = 26 * Vector3.back;
            Run(1);
            var kept = _look.Rotation;
            var (from, to, ease) = (-_planet, Quaternion.Euler(0, start.Apart, 0) * (orbit * Vector3.forward), 0f);
            var pace = CameraTracker.Pace(from, to);
            _look.Limit(near, 180, true);
            _look.Arrive(-to, Planet, false);
            while (ease < 1)
            {
                from = CameraTracker.Round(from, to, ref ease, Frame, pace);
                _planet = -from;
                Step();
            }
            _planet = -to;
            Run(1);
            turned = Quaternion.Angle(kept, _look.Rotation) > 0.1f;
            if (!(Seen() > Planet))
            {
                return $"The ship is hidden: {start}";
            }
            if (turned && !(Mathf.Abs(_look.Tilt - 60) <= 0.01f))
            {
                return $"Not the usual view but {_look.Tilt}: {start}";
            }
            return turned && !(Vector3.Angle(_planet, kept * Vector3.back) < Mathf.Asin(1.151f * Planet / orbit) * Mathf.Rad2Deg)
                ? $"No reason to turn: {start}"
                : null;
        }

        // A pinch asks for a place before the planet, and the camera is still beyond it. Hands that hold the view keep it.
        [Test]
        public void AFlightFromBeyondThePlanetEndsWithTheShipInViewUnlessHandsHoldIt([Values(30, 60, 120)] int rate, [Values] bool held)
        {
            _look.Limit(2.7f, 180, true);
            _planet = 1000 * Vector3.up;
            _look.Zoom(45 / 34f);
            Turn(new Vector2(0, -110), 90);
            for (var i = 0; i < 300; i++)
            {
                _planet = Quaternion.Euler(0, Mathf.Min(160, i), 0) * (44 * Vector3.forward);
                Step();
            }
            Assert.Less(Seen(), Planet, "The planet hides nothing");
            _look.Zoom(9 / _look.Distance);
            Run(1);
            Assert.Less(Seen(), Planet, "The camera is not beyond the planet any more");
            var kept = _look.Rotation;
            var (from, to, ease) = (-_planet, Quaternion.Euler(0, 40, 0) * -_planet, 0f);
            var pace = CameraTracker.Pace(from, to);
            _look.Arrive(-to, Planet, held);
            for (var i = 0; i < 3 * rate; i++)
            {
                from = ease < 1 ? CameraTracker.Round(from, to, ref ease, 1f / rate, pace) : to;
                _planet = -from;
                _look.Step(1f / rate, _planet, Planet);
            }
            if (held)
            {
                Assert.Less(Quaternion.Angle(kept, _look.Rotation), 0.1f, "Turned against the hands");
            }
            else
            {
                Assert.Greater(Seen(), Planet, "The ship is hidden");
            }
        }

        // The camera is close enough to stay before the planet, but on its way out.
        [Test]
        public void AFlightWhileTheViewZoomsOutEndsWithTheShipInView()
        {
            _look.Limit(2.7f, 180, true);
            _look.Zoom(5 / 34f);
            Turn(new Vector2(0, -110), 90);
            Run(1);
            _look.Zoom(9);
            Step();
            Assert.Less(_look.Distance, 17);
            var (from, to, ease) = (-_planet, _planet, 0f);
            var pace = CameraTracker.Pace(from, to);
            _look.Arrive(-to, Planet, false);
            while (ease < 1)
            {
                from = CameraTracker.Round(from, to, ref ease, Frame, pace);
                _planet = -from;
                Step();
            }
            _planet = -to;
            Run(2);
            Assert.Greater(Seen(), Planet, "The ship is hidden");
        }

        // The camera is before the planet already, and stays there.
        [Test]
        public void AFlightToAShipCloseByKeepsTheAngleBeforeThePlanet([Values(Lowest, 26)] float orbit)
        {
            _look.Limit(2.7f, 180, true);
            _planet = orbit * Vector3.back;
            Turn(new Vector2(0, -120), 90);
            Run(1);
            Assert.Less(_look.Distance, 12, "Not at the ship");
            var kept = _look.Rotation;
            var (from, to, ease) = (-_planet, Quaternion.Euler(0, 10, 0) * -_planet, 0f);
            _look.Arrive(-to, Planet, false);
            while (ease < 1)
            {
                from = CameraTracker.Round(from, to, ref ease, Frame, 1);
                _planet = -from;
                Step();
            }
            Run(1);
            Assert.Less(Quaternion.Angle(kept, _look.Rotation), 0.1f);
            Assert.Greater(Seen(), Planet, "The ship is hidden");
        }

        [Test]
        public void TheWayRoundEndsOnTheNearSide([Values(-1, 1)] int way)
        {
            _look.Zoom(31 / 34f);
            Run(1);
            _planet = 26 * Vector3.back;
            Turn(new Vector2(0, -200), 90);
            Run(1);
            _look.Limit(7.8f, 180, true);
            _look.Centre();
            var (from, to, ease) = (-_planet, Quaternion.Euler(0, 75 * way, 0) * -_planet, 0f);
            var pace = CameraTracker.Pace(from, to);
            while (ease < 1)
            {
                var last = _look.Place;
                from = CameraTracker.Round(from, to, ref ease, Frame, pace);
                _planet = -from;
                Step();
                Assert.Less(Vector3.Distance(last, _look.Place), 5, $"A leap {ease} of the way");
            }
        }

        // At 120x the planet passes the line to the ship while the camera goes round.
        [Test]
        public void TheCameraGoesRoundOnOneSide([Values(-20, -11, -5, 0)] int begins, [Values(0, 1, 4)] int beside, [Values(1, -1)] int way)
        {
            _look.Limit(3.5f, 180, true);
            _planet = Quaternion.Euler(beside, way * -30, 0) * (Lowest * Vector3.back);
            Turn(new Vector2(0, -120), 90);
            Run(1);
            Assert.Less(_look.Distance, 12, "Not at the ship");
            // Across the middle of the view, whatever its tilt.
            _planet = _look.Rotation * Quaternion.Euler(beside, way * -30, 0) * (Lowest * Vector3.back);
            Step();
            for (var angle = -30f; angle < 50; angle += 45 * Frame)
            {
                if (angle >= begins)
                {
                    _look.Limit(5.4f, 180, true);
                }
                var last = _look.Place;
                _planet = _look.Rotation * Quaternion.Euler(beside, way * angle, 0) * (Lowest * Vector3.back);
                Step();
                Assert.Greater(Vector3.Distance(_planet, _look.Place), Clear);
                Assert.Less(Vector3.Distance(last, _look.Place), 6.25f, $"A jump at {angle}");
            }
            Assert.Greater(_look.Distance, 30, "Beyond the planet");
        }

        // The planet holds the camera at the ship or beyond, and then it is gone. A pinch comes in one piece or in many.
        [Test]
        public void APinchFromAViewThatThePlanetHoldsStartsThere([Values(18, 34)] int zoom, [Values] bool behind, [Values(5, 39)] int angle,
            [Values(0.5f, 0.9f, 1.1f, 1.6f)] float by, [Values(1, 30)] int pieces)
        {
            _look.Zoom(zoom / 34f);
            Run(1);
            _planet = Quaternion.Euler(0, behind ? 70 : angle, 0) * (26 * (behind ? Vector3.forward : Vector3.back));
            Turn(new Vector2(0, -120), 90);
            for (var degrees = 70; behind && degrees <= 180 - angle; degrees++)
            {
                _planet = Quaternion.Euler(0, degrees, 0) * (26 * Vector3.forward);
                Step();
            }
            Run(1);
            var shown = _look.Distance;
            Assert.Greater(Mathf.Abs(Mathf.Log(shown / zoom)), 0.05f, "The planet holds nothing");
            for (var i = 0; i < pieces; i++)
            {
                _look.Zoom(Mathf.Pow(by, 1f / pieces));
                Step();
            }
            _planet = 1000 * Vector3.right;
            Run(2);
            if (!behind)
            {
                // At the ship it waits for a finger.
                Assert.That(_look.Distance, Is.InRange(Mathf.Min(1, by) * shown - 0.01f, Mathf.Max(4, by * shown) + 0.01f));
                Turn(new Vector2(4, 0), 30);
            }
            Assert.AreEqual(Mathf.Max(4, by * shown), _look.Distance, 0.01f * shown);
        }

        // Above the planet's edge the farthest place is nearer than straight beyond it.
        [Test]
        public void EachPinchBeyondThePlanetStartsFromWhatShows([Values(0, 15, 25, 35)] int tilt, [Values(18, 34)] int zoom, [Values(0, 39)] int angle)
        {
            _look.Zoom(zoom / 34f);
            Run(1);
            _planet = 26 * Vector3.forward;
            Turn(new Vector2(0, 2 * (tilt - 60)), 60);
            for (var degrees = 0; degrees <= 180 - angle; degrees++)
            {
                _planet = Quaternion.Euler(0, degrees, 0) * (26 * Vector3.forward);
                Step();
            }
            Run(1);
            for (var pinch = 0; pinch < 4; pinch++)
            {
                var shown = _look.Distance;
                Assert.Greater(shown, 1.02f * zoom, "The planet holds nothing");
                _look.Zoom(1.1f);
                Run(1);
                Assert.AreEqual(1.1f * shown, _look.Distance, 0.01f * shown, $"Pinch {pinch}");
            }
        }

        // A pinch starts from what shows, also where the planet holds the camera.
        [Test]
        public void APinchStartsFromWhatShows([Values] bool behind)
        {
            _planet = 26 * Vector3.back;
            if (behind)
            {
                FlyBehind();
            }
            else
            {
                Turn(new Vector2(0, -110), 60);
                Run(1);
            }
            var distance = _look.Distance;
            var by = behind ? 1.1f : 0.9f;
            _look.Zoom(by);
            _look.Zoom(by);
            Run(1);
            Assert.AreEqual(by * by * distance, _look.Distance, 0.02f * distance);
        }

        // The camera waits at the ship. A pinch starts from what shows.
        [Test]
        public void APinchGoesOnFromTheShip()
        {
            _planet = 26 * Vector3.back;
            Turn(new Vector2(0, -110), 60);
            Run(1);
            _planet = 26 * Vector3.forward;
            Run(1);
            var distance = _look.Distance;
            Assert.Less(distance, 12, "Away without a finger");
            _look.Zoom(1.2f);
            _look.Zoom(1.25f);
            Run(1);
            Assert.AreEqual(1.5f * distance, _look.Distance, 0.02f * distance);
            Turn(new Vector2(40, 0), 30);
            Assert.AreEqual(1.5f * distance, _look.Distance, 0.02f * distance, "The turn took it away");
        }

        // From where the planet changes nothing to where it does, and back.
        [Test]
        public void APinchInFrontOfThePlanetIsCalm([Values] bool behind)
        {
            _planet = 26 * Vector3.back;
            if (behind)
            {
                FlyBehind();
            }
            else
            {
                Turn(new Vector2(0, -110), 60);
            }
            foreach (var way in new[] { 60 / 34f, 34 / 60f })
            {
                for (var i = 0; i < 90; i++)
                {
                    var last = _look.Distance;
                    _look.Zoom(i < 60 ? Mathf.Pow(way, 1 / 60f) : 1);
                    Step();
                    Assert.Less(Mathf.Abs(Mathf.Log(_look.Distance / last)), 0.02f, "A jump");
                    Assert.AreEqual(behind, _look.Distance > 26, "The other side");
                }
            }
        }

        [Test]
        public void AZoomThroughThePlanetWaitsUntilTheWayIsClear([Values] bool closer)
        {
            _planet = 26 * Vector3.back;
            if (closer)
            {
                FlyBehind();
            }
            else
            {
                _look.Zoom(9 / 34f);
                Run(1);
                Turn(new Vector2(0, -110), 60);
            }
            _look.Zoom((closer ? 9 : 34) / _look.Distance);
            Run(1);
            Assert.AreEqual(closer, _look.Distance > 26, "Still on its side");
            var before = _look.Distance;
            Turn(new Vector2(0, 160), 160, () =>
            {
                Assert.Greater(Vector3.Distance(_planet, _look.Place), Clear);
                Assert.Less(Mathf.Abs(Mathf.Log(_look.Distance / before)), 0.095f, "A jump");
                before = _look.Distance;
            });
            Assert.AreEqual(closer ? 9 : 34, _look.Distance, 0.1f, "The chosen zoom");
        }

        // It has no room before the planet, so the camera stays beyond it.
        [Test]
        public void ALargeShipInALowOrbitGoesBehindThePlanet()
        {
            _planet = Lowest * Vector3.back;
            Turn(new Vector2(0, -110), 60);
            Assert.AreEqual(5, _look.Tilt, 0.01f, "Nothing to slide along");
            Assert.Greater(_look.Distance, 50);
        }

        // The ground and the clouds of a small planet need as much room for the camera as those of a large one.
        [Test]
        public void TheCameraKeepsOutOfPlanetsOfAnySize([Values(10, 17, 40)] int radius)
        {
            var clear = Mathf.Max(1.15f * radius, radius + 2.55f) - 0.01f;
            _look.Zoom(radius / Planet);
            // The planet comes by itself first.
            Turn(new Vector2(0, -120), 60);
            for (var degrees = 0; degrees <= 180; degrees++)
            {
                _planet = Quaternion.Euler(0, degrees, 0) * (1.6f * radius * Vector3.forward);
                _look.Step(Frame, _planet, radius);
            }
            Assert.Greater(Vector3.Distance(_planet, _look.Place), Mathf.Max(1.65f * radius, radius + 11) - 0.1f, "Too deep into the planet");
            _look.Restore();
            for (var i = 0; i < 300; i++)
            {
                _look.Turn(new Vector2(0, i < 150 ? -2 : 2));
                _look.Step(Frame, _planet, radius);
                Assert.Greater(Vector3.Distance(_planet, _look.Place), clear);
            }
        }

        // As the camera's rig goes, also to a ship exactly opposite.
        [Test]
        public void TheWayToAnotherShipKeepsOutOfThePlanet([Values(60, 10, -10)] int tilt, [Values(6, 17, 34)] int distance,
            [Values(0, 90, 120, 179, 180)] int apart, [Values(30, 60)] int rate)
        {
            _look.Turn(new Vector2(0, 2 * (tilt - 60)));
            _look.Zoom(distance / 34f);
            Run(1);
            var (from, to, ease, seconds) = (-_planet, apart == 180 ? _planet : Quaternion.Euler(0, apart, 0) * -_planet, 0f, 0f);
            var pace = CameraTracker.Pace(from, to);
            while (ease < 1)
            {
                var last = from;
                from = CameraTracker.Round(from, to, ref ease, 1f / rate, pace);
                seconds += 1f / rate;
                Assert.AreEqual(26, from.magnitude, 0.01f, "Straight through");
                Assert.Less(Vector3.Distance(last, from), 5 * 60f / rate, "Faster than straight through");
                _look.Step(1f / rate, -from, Planet);
                Assert.AreEqual(tilt, _look.Tilt, 0.01f);
                Assert.Greater(Vector3.Distance(-from, _look.Place), Clear);
            }
            Assert.Less(Vector3.Distance(from, to), 0.01f);
            Assert.Less(seconds, 2.6f);
        }

        [Test]
        public void ACameraInThePlanetStartsFromAboveIt([Values(0, 0.01f, 9, 17, 19, 22)] float from, [Values(4, 9, 17, 34)] int distance)
        {
            var random = new System.Random(5);
            for (var i = 0; i < 200; i++)
            {
                Open();
                var way = Quaternion.Euler(360 * (float)random.NextDouble(), 360 * (float)random.NextDouble(), 0) * Vector3.forward;
                _look.Turn(new Vector2(0, -300 * (float)random.NextDouble()));
                _look.Zoom(distance / 34f);
                var (rig, to, ease) = (CameraTracker.Outside(from * way, Planet), 26 * Vector3.forward, 0f);
                while (ease < 1)
                {
                    rig = CameraTracker.Round(rig, to, ref ease, Frame, 1);
                    _look.Step(Frame, -rig, Planet);
                    Assert.Greater(Vector3.Distance(-rig, _look.Place), Clear, $"View {i}");
                }
            }
            Assert.AreEqual(Lowest * Vector3.right, CameraTracker.Outside(Lowest * Vector3.right, Planet), "A ship's own place");
        }

        // On a screen 800 points high.
        [Test]
        public void AMoveThatEndsNearTheMiddleGoesOnToIt([Values(10, 23, 25, 60)] int points, [Values(0, 40, 130)] int turned,
            [Values] bool reduced)
        {
            UiMotion.Reduced = reduced;
            // An older move, and then a turn.
            _look.Move(new Vector2(turned > 0 ? 0.3f : 0, 0));
            Turn(new Vector2(2 * turned, 0), 30);
            _look.Move(Shows() * (-Depth() / _look.Distance));
            _look.Move(new Vector2(0.6f, 0.8f) * (points * Point * Depth() / _look.Distance));
            var (rotation, depth, shows) = (_look.Rotation, Depth(), Shows());
            _look.Settle(Point);
            Assert.AreEqual(depth, Depth(), 1e-3f, "It looks closer");
            Assert.Less(Vector2.Distance(shows, Shows()), 1e-4f, "A jump");
            Step();
            Assert.AreEqual(reduced && points < 24, Shows().magnitude < 1e-4f, "At once only with less motion");
            var last = Shows();
            for (var i = 0; i < 12; i++)
            {
                Step();
                Assert.Less(Vector2.Distance(last, Shows()), 0.2f * points * Point, "A jump");
                last = Shows();
            }
            Assert.AreEqual(points < 24 ? 0 : shows.magnitude, Shows().magnitude, 1e-4f);
            Assert.AreEqual(depth, Depth(), 1e-3f, "The zoom stays");
            Assert.Less(Quaternion.Angle(rotation, _look.Rotation), 0.01f, "The angle stays");
            Turn(new Vector2(100, 0), 30);
            Assert.IsTrue(points > 24 || Shows().magnitude < 1e-4f, "A turn takes it away again");
        }

        // The rest of an older move along the view would ask for more zoom than there is.
        [Test]
        public void AtTheZoomLimitsTheWayToTheMiddleNeverLeaps([Values] bool closest, [Values(-130, 130)] int turned, [Values(-0.3f, 0.3f)] float aside)
        {
            _look.Zoom(closest ? 0.01f : 100);
            Run(2);
            _look.Move(new Vector2(aside, 0));
            Turn(new Vector2(2 * turned, 0), 30);
            _look.Move(Shows() * (-Depth() / _look.Distance));
            var last = Depth();
            _look.Settle(Point);
            Assert.AreEqual(last, Depth(), 1e-3f * last, "At once");
            for (var i = 0; i < 30; i++)
            {
                Step();
                Assert.AreEqual(1, Depth() / last, 0.05f, $"A leap in frame {i}");
                last = Depth();
            }
            Assert.Less(Shows().magnitude, 1e-4f);
            Assert.That(_look.Distance, Is.InRange(4f, 180f));
        }

        [Test]
        public void HandsStopTheWayToTheMiddle()
        {
            _look.Move(new Vector2(20 * Point, 0));
            _look.Settle(Point);
            Run(0.1f);
            var shows = Shows();
            Assert.That(shows.magnitude, Is.InRange(5 * Point, 15 * Point));
            _look.Stay();
            Run(0.5f);
            Assert.Less(Vector2.Distance(shows, Shows()), 1e-5f);
            // The way to another ship goes on under a finger.
            _look.Centre();
            _look.Stay();
            Run(1.1f);
            Assert.Less(Shows().magnitude, 1e-5f);
        }

        private const float Point = 2 * 0.57735f / 800;

        private float Depth() => Vector3.Dot(_look.Rotation * Vector3.back, _look.Place);

        // Where the camera is beside the ship, as a tangent.
        private Vector2 Shows()
        {
            var place = Quaternion.Inverse(_look.Rotation) * _look.Place;
            return new Vector2(place.x, place.y) / -place.z;
        }

        // What one finger does while the other goes this way, in shares of it, across and along the line between them.
        [Test]
        public void APinchOnlyZooms([Values(0, -0.43f, 0.35f)] float alongOther, [Values(0, 0.5f, -0.5f)] float across,
            [Values(1, -1)] int way, [Values(1, 5, 15)] int speed)
        {
            var (one, other) = (Vector2.zero, new Vector2(150, 0));
            var (zoom, moved) = Slide(one, other, way * new Vector2(alongOther, 0), way * new Vector2(1, across), speed, 0);
            Assert.AreEqual(0, moved.magnitude, "It moved the ship");
            Assert.AreEqual(150 / (other + 90 * way * new Vector2(1, across) - 90 * way * new Vector2(alongOther, 0)).magnitude, zoom, 0.001f);
        }

        [Test]
        public void APinchZoomsAtOnceAndNeverTurnsIntoAMove()
        {
            var two = new TwoFingers();
            var finger = new Vector2(150, 0);
            two.Begin(Both(Vector2.zero, finger), 34);
            Assert.Less(two.Follow(Both(Vector2.zero, finger + new Vector2(5, 0))).Zoom, 0.98f * 34, "Dead under the fingers");
            two.Follow(Both(Vector2.zero, finger + new Vector2(30, 0)));
            var aside = new Vector2(0, 200);
            Assert.AreEqual(0, two.Follow(Both(aside, finger + new Vector2(30, 0) + aside)).Move.magnitude);
            Assert.AreEqual(0, two.CatchUp(Frame).magnitude);
        }

        // At its limit the view turns round with the fingers, and nothing is made up for later.
        [Test]
        public void APinchBeyondTheLimitComesBackAtOnce([Values] bool closer)
        {
            _look.Limit(4, 149, true);
            var ways = closer ? new[] { 30, 600, 40, 30, 29 } : new[] { 300, 50, 299, 300, 301 };
            var two = new TwoFingers();
            _look.Begin(ref two, Both(Vector2.zero, new Vector2(ways[0], 0)));
            var least = _look.Distance;
            for (var i = 1; i < ways.Length; i++)
            {
                for (var part = 1; part <= 60; part++)
                {
                    var last = _look.Distance;
                    var apart = Mathf.Lerp(ways[i - 1], ways[i], part / 60f);
                    var before = Mathf.Lerp(ways[i - 1], ways[i], (part - 1) / 60f);
                    _look.Follow(ref two, Both(Vector2.zero, new Vector2(apart, 0)));
                    Run(0.7f);
                    Assert.AreEqual(Mathf.Clamp(last * before / apart, 4, 149), _look.Distance, 1e-3f * last, $"{apart} apart");
                }
                least = i == 1 ? _look.Distance : least;
            }
            Assert.AreEqual(closer ? 4 : 149, least, 0.01f);
            Assert.AreEqual(least * ways[1] / ways[^1], _look.Distance, 0.1f);
        }

        [Test]
        public void NothingOfAMoveIsLeftInTheNextPinch()
        {
            var two = new TwoFingers();
            var finger = new Vector2(150, 0);
            two.Begin(Both(Vector2.zero, finger), 34);
            var by = new Vector2(20, 0);
            two.Follow(Both(by, finger + by));
            Assert.Greater(two.CatchUp(Frame).magnitude, 1);
            two.Begin(new Dictionary<int, Vector2> { [1] = by }, 34);
            Assert.Greater(two.CatchUp(Frame).magnitude, 1, "It goes on without them");
            two.Begin(Both(by, finger), 34);
            Assert.AreEqual(0, two.CatchUp(Frame).magnitude);
        }

        [Test]
        public void QuickFingersThatGoTheSameWayMoveInOneFrame([Values(60, 100)] int one)
        {
            var two = new TwoFingers();
            var other = 1.35f * one;
            two.Begin(Both(Vector2.zero, new Vector2(150, 0)), 34);
            Assert.AreEqual(1, two.Follow(Both(new Vector2(one, 0), new Vector2(150 + other, 0))).Change);
            Assert.AreEqual((one + other) / 2f, two.CatchUp(100).x, 1e-3f);
        }

        // The other one shakes a little.
        [Test]
        public void AQuickFingerBesideAThumbZooms([Values(0, 25, 55, 135)] int way, [Values(0, 3)] int shakes)
        {
            var two = new TwoFingers();
            two.Begin(Both(Vector2.zero, new Vector2(150, 0)), 34);
            var by = 160 * new Vector2(Mathf.Cos(way * Mathf.Deg2Rad), Mathf.Sin(way * Mathf.Deg2Rad));
            Assert.Greater(Mathf.Abs(two.Follow(Both(new Vector2(shakes, 0), new Vector2(150, 0) + by)).Change - 1), 0.2f);
            Assert.AreEqual(0, two.CatchUp(100).magnitude);
        }

        // The first finger alone asks for more than the limit allows.
        [Test]
        public void AMoveAtTheLimitKeepsTheZoom()
        {
            _look.Limit(4, 149, true);
            _look.Zoom(10);
            Run(1);
            var two = new TwoFingers();
            _look.Begin(ref two, Both(Vector2.zero, new Vector2(150, 0)));
            foreach (var (one, other) in new[] { (0, -14), (-14, -28), (-60, -60) })
            {
                _look.Follow(ref two, Both(new Vector2(one, 0), new Vector2(150 + other, 0)));
                Step();
            }
            Run(1);
            Assert.AreEqual(149, _look.Distance, 0.01f);
        }

        // At 120x the ship brings the planet round. From every zoom and angle that hands can choose, on the slowest and the
        // fastest screen.
        [Test]
        public void WithoutAFingerTheCameraDrawsBackCalmlyAndFarEnough([Values(Lowest, 24, 26)] float orbit, [Values(2.7f, 4, 5.4f, 7.8f)] float near,
            [Values(30, 120)] int rate)
        {
            var starts = new List<(int Tilt, float Zoom)>();
            for (var tilt = -85; tilt < 60; tilt += 12)
            {
                for (var zoom = near; zoom < 56; zoom *= 1.1f)
                {
                    starts.Add((tilt, zoom));
                }
            }
            var hidden = 0;
            CheckAll(starts, (test, start) =>
            {
                var fault = test.DrawBack(orbit, near, rate, start.Tilt, start.Zoom, out var hides);
                Interlocked.Add(ref hidden, hides);
                return fault;
            });
            Assert.Greater(hidden, 0);
        }

        // Two rounds of the planet from one start. What went wrong first, or null, and in how many frames the ship was hidden.
        private string DrawBack(float orbit, float near, int rate, int tilt, float zoom, out int hidden)
        {
            hidden = 0;
            var speed = 45 * Mathf.Pow(26 / orbit, 1.5f);
            // A ship without room before the planet sends the camera beyond it from much closer.
            var fits = orbit - Clear > near;
            var most = orbit < 24 ? fits ? 4.7f : 9.7f : fits ? 3.5f : orbit < 26 ? 7 : 4.2f;
            _look = new FlightLook(60, 0, 34);
            _look.Limit(near, 180, true);
            _look.Zoom(zoom / _look.Distance);
            _planet = 1000 * Vector3.up;
            Turn(new Vector2(0, 2 * (tilt - 60)), 60);
            Run(3);
            for (var angle = 180f; angle < 900; angle += speed / rate)
            {
                _planet = Quaternion.Euler(0, angle, 0) * (orbit * Vector3.forward);
                var last = _look.Distance;
                _look.Step(1f / rate, _planet, Planet);
                if (angle < 500)
                {
                    continue;
                }
                var tug = Mathf.Abs(Mathf.Log(_look.Distance / last)) * rate;
                if (!(tug < most))
                {
                    return $"A tug of {tug}, more than {most}, at {angle}, tilt {tilt}, zoom {zoom}";
                }
                if (Seen() >= Planet)
                {
                    continue;
                }
                hidden++;
                var away = Vector3.Distance(_planet, _look.Place);
                if (!(away > Planet + 10.95f))
                {
                    return $"Close to the ground, {away} from its middle, at {angle}, tilt {tilt}, zoom {zoom}";
                }
            }
            return null;
        }

        // The planet is gone, and the camera waits at the ship. One finger begins late.
        [Test]
        public void AMoveAtTheShipKeepsTheDistanceAndTheChosenZoom([Values(0, 5, 14, -14)] int late)
        {
            _planet = 26 * Vector3.back;
            Turn(new Vector2(0, -110), 60);
            Run(1);
            _planet = 26 * Vector3.forward;
            Run(1);
            var distance = _look.Distance;
            Assert.Less(distance, 8);
            var two = new TwoFingers();
            _look.Begin(ref two, Both(Vector2.zero, new Vector2(150, 0)));
            var moved = 0f;
            for (var gone = 5; gone <= 100; gone += 5)
            {
                moved += _look.Follow(ref two, Both(new Vector2(gone - Mathf.Min(gone, Mathf.Max(0, late)), 0), new Vector2(150 + gone + Mathf.Max(-gone, Mathf.Min(0, late)), 0))).x;
                Step();
                Assert.AreEqual(distance, _look.Distance, (moved == 0 ? 0.1f : 0.001f) * distance, $"After {gone} points");
            }
            Assert.Greater(moved, 40);
            Run(2);
            Assert.AreEqual(distance, _look.Distance, 0.01f, "A leap");
            Turn(new Vector2(20, 0), 60);
            Assert.AreEqual(34, _look.Distance, 0.1f, "The chosen zoom is gone");
        }

        [Test]
        public void APinchRightAfterAMoveStartsFromWhatShows()
        {
            _planet = 26 * Vector3.back;
            Turn(new Vector2(0, -110), 60);
            Run(1);
            var distance = _look.Distance;
            var two = new TwoFingers();
            _look.Begin(ref two, Both(Vector2.zero, new Vector2(150, 0)));
            _look.Follow(ref two, Both(Vector2.zero, new Vector2(155, 0)));
            Step();
            _look.Follow(ref two, Both(new Vector2(30, 0), new Vector2(180, 0)));
            Step();
            _look.Begin(ref two, Both(Vector2.zero, new Vector2(150, 0)));
            _look.Follow(ref two, Both(Vector2.zero, new Vector2(187.5f, 0)));
            Run(1);
            Assert.AreEqual(0.8f * distance, _look.Distance, 0.02f * distance);
        }

        // Not quite parallel, one a little faster, and the other a little late.
        [Test]
        public void TwoFingersThatGoTheSameWayOnlyMove([Values(0, 45, 90, 180)] int way, [Values(0, 15, 30)] int apart,
            [Values(1, 1.2f)] float faster, [Values(0, 10)] int late)
        {
            Vector2 Way(float degrees) => new(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
            var (a, b) = (Way(way - apart / 2f), faster * Way(way + apart / 2f));
            var (zoom, moved) = Slide(Vector2.zero, new Vector2(150, 0), a, b, 5, late);
            Assert.AreEqual(1, zoom, 1e-4f, "It zoomed");
            Assert.Less(Vector2.Distance((90 * b + (90 - late) * a) / 2, moved), 0.01f, "Some of the way is lost");
        }

        // Both go on for 90 points, or a little less for the first when it begins late. Then they lift.
        private static (float Zoom, Vector2 Moved) Slide(Vector2 one, Vector2 other, Vector2 a, Vector2 b, int speed, int late)
        {
            var two = new TwoFingers();
            two.Begin(Both(one, other), 1);
            var (zoom, moved) = (1f, Vector2.zero);
            void Move(Vector2 by)
            {
                Assert.Less(by.magnitude, 2.5f * speed + 4, "A jump");
                moved += by;
            }
            for (var gone = speed; gone <= 90; gone += speed)
            {
                var (now, change, by) = two.Follow(Both(one + Mathf.Max(0, gone - late) * a, other + gone * b));
                zoom *= change;
                Assert.AreEqual(now, zoom, 1e-4f);
                Move(by + two.CatchUp(Frame));
            }
            two.Begin(new Dictionary<int, Vector2>(), 1);
            for (var i = 0; i < 60; i++)
            {
                Move(two.CatchUp(Frame));
            }
            Assert.AreEqual(0, two.CatchUp(Frame).magnitude, "It never comes to rest");
            return (zoom, moved);
        }

        private static Dictionary<int, Vector2> Both(Vector2 one, Vector2 other) => new() { [1] = one, [2] = other };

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

        // As the view goes over from space to the ship, or back.
        [Test]
        public void AnotherFrameLeavesThePictureAsItIs([Values(-170, 40, 300)] int degrees)
        {
            _planet = 26 * Vector3.back;
            Turn(new Vector2(30, -90), 30);
            _look.Move(new Vector2(0.1f, 0.05f));
            Run(0.3f);
            var (place, turn, frame) = (_look.Place, _look.Rotation, Quaternion.Euler(0, degrees, 0));
            var back = _look.Remember();
            Run(0.3f);
            var (laterPlace, laterTurn) = (_look.Place, _look.Rotation);
            back();
            _look.Reframe(degrees);
            _planet = frame * _planet;
            Assert.Less(Vector3.Distance(frame * place, _look.Place), 1e-3f, "A jump");
            Assert.Less(Quaternion.Angle(frame * turn, _look.Rotation), 0.05f, "A turn");
            Run(0.3f);
            Assert.Less(Quaternion.Angle(frame * laterTurn, _look.Rotation), 0.05f, "It goes on in another way");
            Assert.Less(Vector3.Distance(frame * laterPlace, _look.Place), 0.01f, "It goes on to another place");
        }

        [Test]
        public void OnlyATurnOrAMoveIsByHandUntilTheWayBack([Values] bool moves)
        {
            _look.Zoom(1.2f);
            _look.Hold();
            Run(0.1f);
            Assert.IsFalse(_look.ByHand, "A zoom");
            if (moves)
            {
                _look.Move(new Vector2(0.1f, 0));
            }
            else
            {
                _look.Turn(new Vector2(5, 0));
            }
            Assert.IsTrue(_look.ByHand);
            _look.Zoom(0.8f);
            _look.Centre();
            Run(0.1f);
            Assert.IsTrue(_look.ByHand, "Another ship or a zoom");
            // From the ship's frame into that of space, the short way.
            _look.Restore();
            Assert.IsFalse(_look.ByHand);
            _look.Reframe(200);
            var (last, gone, way) = (_look.Rotation, 0f, Quaternion.Angle(_look.Rotation, Quaternion.Euler(60, 0, 0)));
            for (var i = 0; i < 30; i++)
            {
                Step();
                gone += Quaternion.Angle(last, _look.Rotation);
                last = _look.Rotation;
            }
            Assert.Less(Quaternion.Angle(Quaternion.Euler(60, 0, 0), _look.Rotation), 0.1f);
            Assert.Less(gone, 1.2f * way + 1, "The long way");
        }

        // As with the Home key during a drag, which goes on without a new Hold.
        [Test]
        public void ADragThatGoesOnEndsTheWayBack()
        {
            Turn(new Vector2(120, -40), 20);
            _look.Restore();
            Run(0.1f);
            var turn = Quaternion.Euler(0, 200, 0) * _look.Rotation;
            _look.Turn(new Vector2(2, 0));
            _look.Reframe(200);
            Step();
            Assert.Less(Quaternion.Angle(turn, _look.Rotation), 1.1f, "A jump");
            Run(0.5f);
            Assert.Less(Quaternion.Angle(turn, _look.Rotation), 1.1f, "It went on to the usual view");
        }

        [Test]
        public void RestoringKeepsTheZoom([Values] bool reduced)
        {
            UiMotion.Reduced = reduced;
            Turn(new Vector2(500, 40), 20);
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
            Turn(new Vector2(200, 0), 20);
            _look.Restore();
            Run(0.1f);
            _look.Hold();
            var turn = _look.Rotation;
            Run(1);
            Assert.Less(Quaternion.Angle(turn, _look.Rotation), 0.1f);
        }

        // The planet came between the camera and the ship by itself.
        private void FlyBehind()
        {
            _planet = 26 * Vector3.forward;
            Turn(new Vector2(0, -110), 60);
            for (var degrees = 0; degrees <= 180; degrees++)
            {
                _planet = Quaternion.Euler(0, degrees, 0) * (26 * Vector3.forward);
                Step();
            }
            Assert.Greater(_look.Distance, 50, "Beyond the planet");
        }

        // From every start on all cores, each with a camera of its own. The checks say what is wrong instead of asserting it, as
        // they run on other threads, and build no text for a frame that is right: there are millions.
        private static void CheckAll<T>(IReadOnlyList<T> starts, Func<FlightLookTests, T, string> check)
        {
            var faults = new string[starts.Count];
            Parallel.For(0, starts.Count, i => faults[i] = check(new FlightLookTests(), starts[i]));
            Assert.IsNull(Array.Find(faults, fault => fault != null));
        }

        // How far the line from the camera to the ship stays from the planet's centre.
        private float Seen()
        {
            var along = Mathf.Clamp01(Vector3.Dot(_planet, _look.Place) / _look.Place.sqrMagnitude);
            return Vector3.Distance(_planet, along * _look.Place);
        }

        // With a finger, over so many frames.
        private void Turn(Vector2 by, int frames, System.Action check = null)
        {
            _look.Hold();
            for (var i = 0; i < frames; i++)
            {
                _look.Turn(by / frames);
                Step();
                check?.Invoke();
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
