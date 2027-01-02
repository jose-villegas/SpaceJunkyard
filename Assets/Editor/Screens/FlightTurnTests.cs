using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class FlightViewTests
    {
        private const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

        private Vector3 Angles => _camera.transform.eulerAngles;

        // Panel points for a drag on the screen.
        private float Points => _hud.panel.visualTree.layout.height / Screen.height;

        [UnityTest]
        public IEnumerator HandsTurnMoveAndRestoreTheView()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            GameSound.Played += Count;
            // Paused, so that nothing but the view can move.
            Time.timeScale = 0;
            yield return null;
            var (clock, place) = (Clock().ElapsedTime, Manager.GetComponentData<Orbiter>(ship).CurrentAngle);
            var opening = _camera.transform.rotation;
            var yaw = Angles.y;

            // One finger turns, and a drag that begins on a panel does not.
            yield return Stroke(1, Middle(_hud.Q(className: "command-pair")), new Vector2(200, 100));
            Assert.Less(Turned(opening), 0.1f, "From a panel");
            yield return Stroke(1, Free(), new Vector2(100, -20));
            Assert.AreEqual(50 * Points, Mathf.DeltaAngle(yaw, Angles.y), 1, "Half a degree a point");
            Assert.AreEqual(60 + 10 * Points, Angles.x, 1, "Down shows more from above");
            Assert.Less(OffCentre(ship), 0.002f, "The ship stays in the middle");
            Assert.AreEqual(34, Distance, 0.01f);

            // Two fingers apart come closer and change nothing else.
            var turn = _camera.transform.rotation;
            yield return Pinch(Free(), 0.08f, 0.16f, 8);
            yield return Resting(Bridge);
            Assert.AreEqual(17, Distance, 0.3f, "Twice as far apart, twice as close");
            Assert.Less(Turned(turn), 0.1f, "A pinch turned the view");
            Assert.Less(OffCentre(ship), 0.002f, "A pinch moved the ship");

            // Side by side they move it, and one of them left over does nothing.
            Touch(2, Free(), TouchPhase.Began);
            Touch(3, Free() + Vector2.right * 100, TouchPhase.Began);
            yield return null;
            for (var step = 1; step <= 10; step++)
            {
                Touch(2, Free() + new Vector2(10, 5) * step, TouchPhase.Moved);
                Touch(3, Free() + Vector2.right * 100 + new Vector2(10, 5) * step, TouchPhase.Moved);
                yield return null;
            }
            Touch(3, Free() + new Vector2(200, 50), TouchPhase.Ended);
            yield return Wait(0.5f);
            var seen = Seen(ship);
            Assert.AreEqual(100, seen.x * Screen.width, 2, "To the right with the fingers");
            Assert.AreEqual(50, seen.y * Screen.height, 2, "Up with the fingers");
            Touch(2, Free() + new Vector2(-200, 50), TouchPhase.Moved);
            yield return null;
            Touch(2, Free() + new Vector2(-200, 50), TouchPhase.Ended);
            yield return null;
            Assert.Less(Vector2.Distance(seen, Seen(ship)), 0.002f, "A finger left over moved the view");
            Assert.Less(Turned(turn), 0.1f, "A finger left over turned the view");

            // Two taps bring back the angle and the middle, and leave the zoom.
            yield return Wheel(Free(), -1);
            yield return Resting(Bridge);
            Assert.Less(Vector2.Distance(seen, Seen(ship)), 0.002f, "The wheel moved the ship on the screen");
            var scale = Bridge.ViewScale;
            yield return Tap(4, Free());
            yield return Wait(0.6f);
            Assert.Greater(Turned(opening), 5, "One tap");
            yield return Tap(4, Free());
            yield return Tap(4, Free());
            yield return Wait(0.5f);
            Assert.Less(Turned(opening), 0.1f, "Two taps");
            Assert.Less(OffCentre(ship), 0.002f);
            Assert.AreEqual(scale, Bridge.ViewScale, 1e-4f, "The zoom stays");

            // The mouse: left turns, right moves, Home brings all back.
            yield return MouseDrag(MouseButton.Left, new Vector2(-80, 0));
            Assert.AreEqual(-40 * Points, Mathf.DeltaAngle(yaw, Angles.y), 1);
            yield return MouseDrag(MouseButton.Right, new Vector2(-80, 0));
            Assert.AreEqual(-80, Seen(ship).x * Screen.width, 2);
            yield return TapKey(Key.Home);
            yield return Wait(0.5f);
            Assert.Less(Turned(opening), 0.1f, "Home");
            Assert.Less(OffCentre(ship), 0.002f);

            // So does a panel that asks for it.
            yield return MouseDrag(MouseButton.Left, new Vector2(-80, 0));
            yield return MouseDrag(MouseButton.Right, new Vector2(-80, 0));
            Assert.Greater(Turned(opening), 5);
            ((FlightCamera)typeof(SalvageHud).GetField("_flight", Hidden).GetValue(Object.FindAnyObjectByType<SalvageHud>())).Restore();
            yield return Wait(0.5f);
            Assert.Less(Turned(opening), 0.1f, "From outside");
            Assert.Less(OffCentre(ship), 0.002f);
            Assert.AreEqual(scale, Bridge.ViewScale, 1e-4f, "The zoom stays");

            Assert.AreEqual((clock, place), (Clock().ElapsedTime, Manager.GetComponentData<Orbiter>(ship).CurrentAngle), "The world moved");
            Assert.AreEqual(0, _sounds);
            Assert.IsFalse(Manager.GetComponentData<CollectRequest>(ship).Pending);
        }

        [UnityTest]
        public IEnumerator TheAngleStaysForAnotherShipAndForNone()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            yield return Stroke(1, Free(), new Vector2(100, 0));
            yield return MouseDrag(MouseButton.Right, new Vector2(100, 0));
            var turn = Look.Rotation;
            using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));

            // Nobody to follow: the hands go on working.
            selection.SetSingleton(new ShipSelection { Ship = Entity.Null });
            yield return null;
            yield return null;
            Assert.Less(Quaternion.Angle(turn, _camera.transform.localRotation), 0.1f, "A jump without a ship");
            var yaw = Angles.y;
            yield return Stroke(1, Free(), new Vector2(100, 0));
            Assert.AreEqual(50 * Points, Mathf.DeltaAngle(yaw, Angles.y), 1, "Turns without a ship");
            turn = Look.Rotation;

            var other = Copy(ship, Entity.Null);
            Manager.SetComponentData(other, new Orbiter(26, 1));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return new WaitUntil(() => Bridge.Selected == other);
            yield return null;
            yield return Landed();
            yield return Wait(0.3f);
            Assert.Less(Quaternion.Angle(turn, _camera.transform.localRotation), 0.1f, "Another ship keeps the angle");
            Assert.Less(Quaternion.Angle(_camera.transform.parent.rotation, Quaternion.Euler(0, _tracker.Heading, 0)), 0.1f, "To the ship");
            Assert.Less(OffCentre(other), 0.01f, "Another ship is in the middle");
        }

        // The camera glides round the planet.
        [UnityTest]
        public IEnumerator AShipAcrossThePlanetSeenFromCloseKeepsTheAngle()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            yield return Pinch(Free(), 0.08f, 0.3f, 8);
            yield return Resting(Bridge);
            Assert.Less(Distance, 12);
            var other = Copy(ship, Entity.Null);
            Manager.SetComponentData(other, new Orbiter(26, Manager.GetComponentData<Orbiter>(ship).CurrentAngle + Mathf.PI));
            using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return new WaitUntil(() => Bridge.Selected == other);
            yield return Round(100);
            yield return Landed();
            yield return Wait(0.5f);
            Assert.AreEqual(60, Angles.x, 0.1f);
            Assert.Less(OffCentre(other), 0.01f);

            // And back while the planet goes 2 units around the sun in each long frame, now with the view fixed to the ship.
            Assert.AreEqual(Quaternion.identity, _camera.transform.parent.rotation, "Fixed in space");
            yield return Stroke(1, Free(), new Vector2(60, 0));
            Bridge.RequestSpeed(120);
            Time.captureDeltaTime = 0.1f;
            try
            {
                yield return null;
                yield return null;
                var planet = _tracker.HomePosition;
                yield return null;
                Assert.Greater(Vector3.Distance(planet, _tracker.HomePosition), 1, "The planet stands still");
                selection.SetSingleton(new ShipSelection { Ship = ship });
                yield return new WaitUntil(() => Bridge.Selected == ship);
                yield return Round(90, true);
            }
            finally
            {
                Time.captureDeltaTime = 0;
            }
            Assert.Less(OffCentre(ship), 0.01f);
        }

        // The kept angle would show only the planet.
        [UnityTest]
        public IEnumerator AShipBehindThePlanetIsShownInTheUsualView()
        {
            yield return new EnterPlayMode();
            yield return LookPastThePlanet();
            var other = Across();
            using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return new WaitUntil(() => Bridge.Selected == other);
            yield return null;
            yield return Landed();
            yield return Wait(0.5f);
            Assert.AreEqual(60, Angles.x, 0.1f);
            Assert.Less(OffCentre(other), 0.01f);
            var (planet, place) = (Planet, Look.Place);
            var along = Mathf.Clamp01(Vector3.Dot(planet, place) / place.sqrMagnitude);
            Assert.Greater(Vector3.Distance(planet, along * place), Bridge.PlanetRadius, "The ship is hidden");
        }

        // One finger turns the view while the ship is chosen, or two begin a pinch on the way to it.
        [UnityTest]
        public IEnumerator HandsKeepTheViewFromTurningToAHiddenShip([Values] bool pinch)
        {
            yield return new EnterPlayMode();
            yield return LookPastThePlanet();
            var other = Across();
            using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));
            Time.captureDeltaTime = 1 / 60f;
            try
            {
                if (!pinch)
                {
                    Touch(1, Free(), TouchPhase.Began);
                    yield return null;
                    Touch(1, Free() + 40 * Vector2.up, TouchPhase.Moved);
                    yield return null;
                }
                selection.SetSingleton(new ShipSelection { Ship = other });
                yield return new WaitUntil(() => Bridge.Selected == other);
                yield return null;
                yield return null;
                if (pinch)
                {
                    Touch(1, Free(), TouchPhase.Began);
                    Touch(2, Free() + 100 * Vector2.right, TouchPhase.Began);
                    yield return null;
                    yield return null;
                }
                var tilt = Look.Tilt;
                Assert.Less(tilt, 45, "Turned already");
                for (var i = 1; i <= 60; i++)
                {
                    Touch(1, Free() + (pinch ? 2 * i * Vector2.left : (40 + i) * Vector2.up), TouchPhase.Moved);
                    yield return null;
                    Assert.Less(Look.Tilt, tilt + 0.1f, "Turned against the hands");
                }
                Assert.AreEqual(pinch, ((TwoFingers)typeof(FlightHands).GetField("_two", Hidden).GetValue(Hands)).Zooming, "A pinch");
                Touch(1, Free() + (pinch ? 120 * Vector2.left : 100 * Vector2.up), TouchPhase.Ended);
                if (pinch)
                {
                    Touch(2, Free() + 100 * Vector2.right, TouchPhase.Ended);
                }
                for (var i = 0; i < 60; i++)
                {
                    yield return null;
                }
                Assert.Less(Look.Tilt, tilt + 0.1f, "Turned after the hands let go");
            }
            finally
            {
                Time.captureDeltaTime = 0;
            }
        }

        // The next ship is not measured yet when it is chosen, and the finger is up by then.
        [UnityTest]
        public IEnumerator ATurnThatEndsAsAHiddenShipIsChosenKeepsTheView()
        {
            yield return new EnterPlayMode();
            yield return LookPastThePlanet();
            var other = Across();
            using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));
            Touch(1, Free(), TouchPhase.Began);
            yield return null;
            Touch(1, Free() + 40 * Vector2.up, TouchPhase.Moved);
            yield return null;
            Assert.IsTrue(Hands.Busy, "The finger does not turn it");
            Measure(false);
            float tilt;
            try
            {
                selection.SetSingleton(new ShipSelection { Ship = other });
                yield return null;
                Assert.AreEqual((other, 0f, true), (Bridge.Selected, Bridge.ShipRadius, Hands.Busy), "Not held at the choice");
                tilt = Look.Tilt;
                Touch(1, Free() + 40 * Vector2.up, TouchPhase.Ended);
                yield return null;
                Assert.AreEqual((other, 0f, false), (Bridge.Selected, Bridge.ShipRadius, Hands.Busy), "Not let go before the size is known");
            }
            finally
            {
                Measure(true);
            }
            yield return null;
            yield return Landed();
            yield return Wait(0.5f);
            Assert.Greater(Bridge.ShipRadius, 0);
            Assert.AreEqual(tilt, Look.Tilt, 0.5f, "Turned against the hands");
        }

        private static void Measure(bool on)
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            world.Unmanaged.ResolveSystemStateRef(world.GetExistingSystem<ShipExtentSystem>()).Enabled = on;
        }

        private static FlightCamera Flight => (FlightCamera)typeof(SalvageHud).GetField("_flight", Hidden)
            .GetValue(Object.FindAnyObjectByType<SalvageHud>());
        private static FlightLook Look => Flight.Look;
        private static FlightHands Hands => (FlightHands)typeof(FlightCamera).GetField("_hands", Hidden).GetValue(Flight);

        // Seen from the ship, as the look has it.
        private Vector3 Planet => Quaternion.Inverse(_camera.transform.parent.rotation) * Bridge.PlanetFromShip;

        // From a high orbit and far away, over the edge of the planet. At this angle it hides a ship on a low orbit.
        private IEnumerator LookPastThePlanet()
        {
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            Manager.SetComponentData(ship, new Orbiter(44, Manager.GetComponentData<Orbiter>(ship).CurrentAngle));
            yield return null;
            yield return null;
            Look.Zoom(2.5f);
            yield return Resting(Bridge);
            Look.Turn(new Vector2(4, 0));
            yield return null;
            yield return null;
            var patience = new Patience(20);
            while (Mathf.Abs(Mathf.DeltaAngle(0, Look.Rotation.eulerAngles.y)) > 1.5f && !patience.IsOver())
            {
                Look.Turn(new Vector2(4, 0));
                yield return null;
            }
            while (Look.Tilt > 37 && !patience.IsOver())
            {
                Look.Turn(new Vector2(0, -4));
                yield return null;
            }
            Assert.That(Vector3.Angle(Look.Place, Planet), Is.InRange(30, 42), "Not over the edge of the planet");
        }

        // Another ship on the other side of the planet.
        private Entity Across()
        {
            var other = Copy(_tracker.TrackedEntity, Entity.Null);
            Manager.SetComponentData(other, new Orbiter(26, Manager.GetComponentData<Orbiter>(_tracker.TrackedEntity).CurrentAngle + Mathf.PI));
            return other;
        }

        // From ship to ship on their orbit, and never into the planet.
        private IEnumerator Round(int frames, bool rides = false)
        {
            for (var i = 0; i < frames; i++)
            {
                yield return null;
                var rig = _camera.transform.parent;
                Assert.AreEqual(26, Vector3.Distance(_tracker.HomePosition, rig.position), 0.1f, $"Off the way in frame {i}");
                Assert.Less(rides ? Vector3.Angle(rig.rotation * Vector3.back, _tracker.HomePosition - rig.position) : 0, 0.5f, $"The planet left its place in the picture in frame {i}");
                Assert.Greater(Vector3.Distance(_tracker.HomePosition, _camera.transform.position), 1.15f * Bridge.PlanetRadius - 0.05f, "In the planet");
            }
        }

        // At 120x. The planet takes the camera along while there is no ship, so it neither leaves it nor runs over it.
        [UnityTest]
        public IEnumerator WithoutAShipTheCameraStaysWithThePlanet()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            yield return Pinch(Free(), 0.08f, 0.3f, 8);
            yield return Resting(Bridge);
            Assert.Less(Distance, 12);
            var rig = _camera.transform.parent;
            using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));
            Bridge.RequestSpeed(120);
            selection.SetSingleton(new ShipSelection { Ship = Entity.Null });
            yield return null;
            yield return null;
            var (from, planet) = (rig.position - _tracker.HomePosition, _tracker.HomePosition);
            var patience = new Patience(20);
            while (Vector3.Distance(planet, _tracker.HomePosition) < 60 && !patience.IsOver())
            {
                yield return null;
                Assert.Less(Vector3.Distance(from, rig.position - _tracker.HomePosition), 0.05f, "Left behind");
                Assert.Greater(Vector3.Distance(_tracker.HomePosition, _camera.transform.position), 1.15f * Bridge.PlanetRadius - 0.05f, "In the planet");
            }
            Assert.Greater(Vector3.Distance(planet, _tracker.HomePosition), 60, "The planet stands still");
            selection.SetSingleton(new ShipSelection { Ship = ship });
            yield return new WaitUntil(() => Bridge.Selected == ship);
            yield return Round(120);
            yield return Landed();
            Assert.Less(OffCentre(ship), 0.01f);

            // Even when it finds itself inside.
            selection.SetSingleton(new ShipSelection { Ship = Entity.Null });
            yield return null;
            yield return null;
            rig.position = _tracker.HomePosition + Vector3.up;
            selection.SetSingleton(new ShipSelection { Ship = ship });
            for (var i = 0; i < 120; i++)
            {
                yield return null;
                Assert.Greater(Vector3.Distance(_tracker.HomePosition, _camera.transform.position), 1.15f * Bridge.PlanetRadius - 0.05f, $"In the planet in frame {i}");
            }
        }

        [UnityTest]
        public IEnumerator APinchWithAThumbThatRestsLeavesTheShipWhereItIs()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            Time.timeScale = 0;
            yield return null;
            // Off the middle, or a zoom could not take it anywhere. One finger begins a little late.
            var (left, right) = (Free() + Vector2.left * 60, Free() + Vector2.right * 60);
            Touch(2, left, TouchPhase.Began);
            Touch(3, right, TouchPhase.Began);
            yield return null;
            for (var step = 1; step <= 10; step++)
            {
                Touch(2, left + Mathf.Max(0, 8 * step - 8) * Vector2.right, TouchPhase.Moved);
                Touch(3, right + 8 * step * Vector2.right, TouchPhase.Moved);
                yield return null;
            }
            Touch(2, left + 72 * Vector2.right, TouchPhase.Ended);
            Touch(3, right + 80 * Vector2.right, TouchPhase.Ended);
            yield return Wait(0.5f);
            Assert.Greater(Seen(ship).x * Screen.width, 60, "The fingers moved it");
            // The ship is off the middle, so the straight way to it is longer than the way into the view.
            var ahead = _camera.transform.InverseTransformPoint(_camera.transform.parent.position).z;
            Assert.AreEqual(34, ahead, 0.05f, "A move does not zoom");

            foreach (var way in new[] { 1, -1 })
            {
                var seen = Seen(ship);
                var thumb = Free() + 0.4f * Screen.height * Vector2.left;
                var (from, to) = way > 0 ? (0.8f, 0.15f) : (0.15f, 0.8f);
                Touch(4, thumb, TouchPhase.Began);
                Touch(5, thumb + from * Screen.height * Vector2.right, TouchPhase.Began);
                yield return null;
                for (var step = 1; step <= 40; step++)
                {
                    Touch(5, thumb + Mathf.Lerp(from, to, step / 40f) * Screen.height * Vector2.right, TouchPhase.Moved);
                    yield return null;
                    var off = Vector2.Scale(Seen(ship) - seen, new Vector2(Screen.width, Screen.height)) * Points;
                    Assert.Less(off.magnitude, 1, $"The ship left its place in step {step}");
                }
                Touch(4, thumb, TouchPhase.Ended);
                Touch(5, thumb + to * Screen.height * Vector2.right, TouchPhase.Ended);
                yield return Wait(0.5f);
                Assert.That(Distance, way > 0 ? Is.GreaterThan(100) : Is.LessThan(60), "Out, and in again");
            }

            // As near as it goes, one finger begins far too early. What looks like a pinch until then leaves nothing behind.
            for (var i = 0; i < 40; i++)
            {
                yield return Wheel(Free(), 1);
            }
            yield return Wait(1);
            float Ahead() => _camera.transform.InverseTransformPoint(_camera.transform.parent.position).z;
            var near = Ahead();
            Assert.Less(near, 6, "Not as near as it goes");
            Touch(2, left, TouchPhase.Began);
            Touch(3, right, TouchPhase.Began);
            yield return null;
            for (var step = 1; step <= 10; step++)
            {
                Touch(3, right + 8 * step * Vector2.right, TouchPhase.Moved);
                Touch(2, left + Mathf.Max(0, 8 * step - 14) * Vector2.right, TouchPhase.Moved);
                yield return null;
            }
            Touch(2, left + 66 * Vector2.right, TouchPhase.Ended);
            Touch(3, right + 80 * Vector2.right, TouchPhase.Ended);
            yield return Wait(0.5f);
            Assert.AreEqual(near, Ahead(), 0.001f * near, "A move at the limit does not zoom");
        }

        [UnityTest]
        public IEnumerator AMoveThatEndsNearTheMiddleSettlesThere()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            Time.timeScale = 0;
            yield return null;
            float Off() => Vector2.Scale(Seen(ship), new Vector2(Screen.width, Screen.height)).magnitude * Points;
            IEnumerator MoveBy(float points)
            {
                Touch(2, Free(), TouchPhase.Began);
                Touch(3, Free() + 100 * Vector2.right, TouchPhase.Began);
                yield return null;
                for (var step = 1; step <= 10; step++)
                {
                    Touch(2, Free() + step * points / 10 / Points * Vector2.up, TouchPhase.Moved);
                    Touch(3, Free() + 100 * Vector2.right + step * points / 10 / Points * Vector2.up, TouchPhase.Moved);
                    yield return null;
                }
                yield return Wait(0.5f);
                Assert.AreEqual(Mathf.Abs(points), Off(), 1, "It pulls under the fingers");
                Touch(2, Free() + points / Points * Vector2.up, TouchPhase.Ended);
                yield return Wait(0.3f);
                Assert.AreEqual(Mathf.Abs(points), Off(), 1, "It pulls under one of them");
                Touch(3, Free() + 100 * Vector2.right + points / Points * Vector2.up, TouchPhase.Ended);
            }
            yield return MoveBy(20);
            yield return Wait(0.5f);
            Assert.Less(Off(), 0.1f);
            Assert.AreEqual(34, Distance, 0.01f);
            // So quick that all of the way is still to catch up when the fingers are gone.
            foreach (var frames in new[] { 1, 2 })
            {
                yield return Flick(20, frames);
                yield return Wait(1);
                Assert.Less(Off(), 0.1f, $"In {frames} frames");
            }
            yield return MoveBy(30);
            yield return Wait(0.5f);
            Assert.AreEqual(30, Off(), 1, "Too far away");
            yield return Tap(4, Free());
            yield return Tap(4, Free());
            yield return Wait(0.5f);

            // A pinch and a turn take over from where it is, and leave it there.
            foreach (var pinches in new[] { true, false })
            {
                yield return MoveBy(20);
                yield return Wait(0.05f);
                Touch(5, Free(), TouchPhase.Began);
                if (pinches)
                {
                    Touch(6, Free() + 100 * Vector2.right, TouchPhase.Began);
                }
                yield return null;
                var off = Off();
                Assert.That(off, Is.InRange(0.5f, 19.5f), "Not on its way");
                for (var step = 1; step <= 10; step++)
                {
                    Touch(pinches ? 6 : 5, Free() + (pinches ? 100 + 10 * step : -10 * step) * Vector2.right, TouchPhase.Moved);
                    yield return null;
                }
                Touch(5, Free() - (pinches ? 0 : 100) * Vector2.right, TouchPhase.Ended);
                if (pinches)
                {
                    Touch(6, Free() + 200 * Vector2.right, TouchPhase.Ended);
                }
                yield return Wait(0.5f);
                Assert.AreEqual(off, Off(), pinches ? 0.5f : 2, pinches ? "After a pinch" : "After a turn");
                yield return Tap(4, Free());
                yield return Tap(4, Free());
                yield return Wait(0.5f);
            }

            yield return MouseDrag(MouseButton.Right, new Vector2(15 / Points, 0));
            yield return Wait(0.5f);
            Assert.Less(Off(), 0.1f, "The mouse");
        }

        [UnityTest]
        public IEnumerator NothingOfAMoveGoesToAnotherShipOrTheUsualView()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            var other = Copy(ship, Entity.Null);
            Manager.SetComponentData(other, new Orbiter(26, 1));
            using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));
            yield return Flick(60, 1);
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return new WaitUntil(() => Bridge.Selected == other);
            yield return null;
            yield return Landed();
            yield return Wait(1);
            Assert.Less(OffCentre(other), 0.01f, "Another ship is in the middle");

            yield return Flick(60, 1);
            var hud = Object.FindAnyObjectByType<SalvageHud>();
            ((FlightCamera)typeof(SalvageHud).GetField("_flight", Hidden).GetValue(hud)).Restore();
            yield return Wait(1);
            Assert.Less(OffCentre(other), 0.01f, "The usual view is in the middle");

            yield return Flick(60, 1);
            yield return TapKey(Key.Home);
            yield return Wait(1);
            Assert.Less(OffCentre(other), 0.01f, "And with the key");
        }

        // Two fingers go up this many panel points in so few frames and lift.
        private IEnumerator Flick(float points, int frames)
        {
            var (one, other) = (Free(), Free() + 100 * Vector2.right);
            Touch(2, one, TouchPhase.Began);
            Touch(3, other, TouchPhase.Began);
            yield return null;
            var way = points / Points * Vector2.up;
            for (var frame = 1; frame <= frames; frame++)
            {
                Touch(2, one + way * frame / frames, TouchPhase.Moved);
                Touch(3, other + way * frame / frames, TouchPhase.Moved);
                yield return null;
            }
            Touch(2, one + way, TouchPhase.Ended);
            Touch(3, other + way, TouchPhase.Ended);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FingersThatComeAndGoNeitherTurnNorJump()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("collect").enabledInHierarchy);
            IgnoreThreeFingers();
            Time.timeScale = 0;
            yield return null;
            var opening = _camera.transform.rotation;
            var left = Free() + Vector2.left * 60;
            var right = Free() + Vector2.right * 60;
            Touch(2, left, TouchPhase.Began);
            Touch(3, right, TouchPhase.Began);
            yield return null;
            yield return Slide(3, right, 60 * Vector2.right);
            yield return Resting(Bridge);
            var one = Distance;
            Assert.Less(one, 30, "Two fingers");

            // One goes: the other does nothing. One comes back: they pinch on from where they are.
            Touch(3, right + 60 * Vector2.right, TouchPhase.Ended);
            yield return null;
            yield return Slide(2, left, 80 * Vector2.up);
            yield return Slide(2, left + 80 * Vector2.up, 80 * Vector2.down);
            Touch(3, right, TouchPhase.Began);
            yield return null;
            yield return Resting(Bridge);
            Assert.AreEqual(one, Distance, 0.001f, "One left, and back to two");
            yield return Slide(3, right, 40 * Vector2.right);
            yield return Resting(Bridge);
            var two = Distance;
            Assert.AreEqual(one * 120 / 160, two, 0.05f * one, "Two again");

            // Three do nothing. Without the third, the two go on.
            var above = Free() + 120 * Vector2.up;
            Touch(4, above, TouchPhase.Began);
            yield return null;
            yield return Slide(4, above, 60 * Vector2.left);
            yield return Slide(3, right + 40 * Vector2.right, 40 * Vector2.left);
            Touch(4, above + 60 * Vector2.left, TouchPhase.Ended);
            yield return null;
            yield return Resting(Bridge);
            Assert.AreEqual(two, Distance, 0.001f, "Three");
            yield return Slide(3, right, 40 * Vector2.right);
            yield return Resting(Bridge);
            Assert.AreEqual(two * 120 / 160, Distance, 0.05f * two, "Two after three");
            Touch(2, left, TouchPhase.Ended);
            Touch(3, right + 40 * Vector2.right, TouchPhase.Ended);
            yield return null;
            Assert.Less(Turned(opening), 0.1f, "Something turned the view");

            // A finger on a button, joined by one in space.
            var three = Distance;
            var collect = Middle(_hud.Q("collect"));
            Touch(5, collect, TouchPhase.Began);
            yield return null;
            Touch(6, Free(), TouchPhase.Began);
            yield return null;
            yield return Slide(6, Free(), 80 * Vector2.up);
            Touch(5, collect, TouchPhase.Ended);
            yield return null;
            yield return Slide(6, Free() + 80 * Vector2.up, 80 * Vector2.right);
            Touch(6, Free() + new Vector2(80, 80), TouchPhase.Ended);
            yield return Resting(Bridge);
            Assert.Less(Distance, three, "They pinch");
            Assert.Less(Turned(opening), 0.1f, "The one left over turned the view");
            Assert.IsFalse(Manager.GetComponentData<CollectRequest>(ship).Pending, "Collect was pressed");
        }

        // The game hears nothing of the end of a touch or a press, as when it is out of focus just then.
        [UnityTest]
        public IEnumerator AnEndThatGetsLostLeavesNoFingerBehind()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            IgnoreThreeFingers();
            Time.timeScale = 0;
            yield return null;
            var held = Fingers();
            var module = Object.FindAnyObjectByType<InputSystemUIInputModule>();
            var click = module.leftClick;
            foreach (var count in new[] { 1, 2, 3 })
            {
                for (var finger = 0; finger < count; finger++)
                {
                    Touch(20 + finger, Free() + 50 * finger * Vector2.right, TouchPhase.Began);
                    yield return null;
                }
                yield return null;
                Assert.AreEqual(count, held.Count, "Fingers down");
                module.leftClick = null;
                for (var finger = 0; finger < count; finger++)
                {
                    Touch(20 + finger, Free() + 50 * finger * Vector2.right, TouchPhase.Ended);
                }
                yield return null;
                yield return null;
                Assert.AreEqual(0, held.Count, $"{count} lifted unheard");
                yield return Refresh(module, click);
                var yaw = Angles.y;
                yield return Stroke(1, Free(), new Vector2(100, 0));
                Assert.AreEqual(50 * Points, Mathf.DeltaAngle(yaw, Angles.y), 1, $"One finger turns after {count}");
            }

            // The mouse does not go on turning without its button.
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() + Vector2.up * 5 });
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            Assert.AreEqual(1, held.Count, "The button down");
            module.leftClick = null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() });
            yield return null;
            yield return null;
            Assert.AreEqual(0, held.Count, "The button let go unheard");
            var turn = _camera.transform.rotation;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() + Vector2.right * 80 });
            yield return null;
            yield return null;
            Assert.Less(Turned(turn), 0.1f, "The mouse alone turned the view");
            yield return Refresh(module, click);
        }

        // A swipe that a second finger joins from space is a pinch from then on, and the message goes back to its place.
        [UnityTest]
        public IEnumerator ASwipeOnAMessageBecomesAPinchWithASecondFinger()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            PopUp line = null;
            yield return ShowMessage(shown => line = shown);
            var still = Distance;
            var from = Middle(line);
            var aside = from + 30 / Points * Vector2.left;
            Touch(1, from, TouchPhase.Began);
            yield return null;
            Touch(1, aside, TouchPhase.Moved);
            yield return null;
            yield return null;
            Assert.IsTrue(line.Held, "It follows the finger");
            Assert.Less(line.resolvedStyle.translate.x, -10);
            Assert.AreEqual(0, Fingers().Count, "Nothing for the view yet");
            Touch(2, Free(), TouchPhase.Began);
            yield return null;
            yield return null;
            Assert.AreEqual((false, 2), (line.Held, Fingers().Count), "Both are for the view");
            yield return Slide(2, Free(), 60 / Points * Vector2.right);
            Touch(1, aside, TouchPhase.Ended);
            Touch(2, Free() + 60 / Points * Vector2.right, TouchPhase.Ended);
            yield return Wait(0.4f);
            yield return Settled();
            Assert.AreNotEqual(still, Distance, "It zooms");
            Assert.AreEqual((true, 0f), (line.Shown, line.resolvedStyle.translate.x), "Back in its place");
            Assert.AreEqual(0, Fingers().Count + Fingers("_others").Count, "All fingers are up");
        }

        [UnityTest]
        public IEnumerator ASwipeSendsAMessageAwayAndLeavesTheViewAlone()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            PopUp line = null;
            yield return ShowMessage(shown => line = shown);
            var turn = _camera.transform.rotation;
            yield return Stroke(1, Middle(line), 90 / Points * Vector2.left);
            Assert.IsFalse(line.Shown, "Sent away");
            Assert.Less(Turned(turn), 0.1f, "The swipe turned the view");
            Assert.AreEqual(0, Fingers().Count + Fingers("_others").Count, "The finger is up");
        }

        [UnityTest]
        public IEnumerator AMessageIsNotHeldByAFingerWhoseEndGotLost()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            PopUp line = null;
            yield return ShowMessage(shown => line = shown);
            var module = Object.FindAnyObjectByType<InputSystemUIInputModule>();
            var click = module.leftClick;
            var at = Middle(line);
            Touch(1, at, TouchPhase.Began);
            yield return null;
            yield return null;
            Assert.IsTrue(line.Held);
            module.leftClick = null;
            Touch(1, at, TouchPhase.Ended);
            for (var frame = 0; frame < 4; frame++)
            {
                yield return null;
            }
            Assert.AreEqual((false, true), (line.Held, line.Shown), "Its time goes on");
            yield return Refresh(module, click);
        }

        // That the ship in view has no energy, in its place and there to stay. An idle one keeps quiet about it.
        private IEnumerator ShowMessage(System.Action<PopUp> shown)
        {
            var ship = _tracker.TrackedEntity;
            var order = Manager.GetComponentData<Collector>(ship);
            order.Phase = CollectionPhase.WaitingForBurn;
            Manager.SetComponentData(ship, order);
            var energy = Manager.GetComponentData<ShipEnergy>(ship);
            energy.ChargeRate = energy.DrainRate = 0;
            energy.Remaining = 0;
            Manager.SetComponentData(ship, energy);
            // The open panel says it, so the message has to be asked for.
            var icon = _hud.Q<Button>("message-toggle");
            yield return SpaceJunkyardTests.AwaitChange(() => icon.worldBound.width > 0);
            SpaceJunkyardTests.Submit(icon);
            PopUp line = null;
            yield return SpaceJunkyardTests.AwaitChange(() =>
                (line = _hud.Q("messages").Query<PopUp>().Where(each => each.Shown).First()) != null);
            line.Kept = true;
            yield return Wait(0.6f);
            shown(line);
        }

        // As when a frame takes long. The button hears it, and the next finger in space must not start from there.
        [UnityTest]
        public IEnumerator ATapWithinOneFrameLeavesNoFingerBehind()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var toggle = Middle(_hud.Q("time-toggle"));
            Touch(1, toggle, TouchPhase.Began);
            Touch(1, toggle, TouchPhase.Ended);
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("speed-120").worldBound.width > 0);
            var left = Fingers("_others").Count;
            var yaw = Angles.y;
            // In one move, as the first points of a slow one could still be a tap.
            var aside = Free() + 20 / Points * Vector2.right;
            Touch(1, Free(), TouchPhase.Began);
            yield return null;
            Touch(1, aside, TouchPhase.Moved);
            yield return null;
            Touch(1, aside, TouchPhase.Ended);
            yield return null;
            yield return Wait(0.2f);
            Assert.AreEqual(10, Mathf.DeltaAngle(yaw, Angles.y), 1, "20 points turn by 10 degrees");
            Assert.AreEqual(0, left, "The tap is over");
        }

        // One leaves its button in the same frame as the other moves far.
        [UnityTest]
        public IEnumerator AFingerThatJustLeftItsButtonMakesNoPinch()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var label = Middle(_hud.Q(className: "command-pair"));
            var toggle = Middle(_hud.Q("time-toggle"));
            var still = Distance;
            Touch(1, label, TouchPhase.Began);
            yield return null;
            Touch(2, toggle, TouchPhase.Began);
            yield return null;
            yield return null;
            Touch(1, label + 40 * Vector2.up, TouchPhase.Moved);
            Touch(2, toggle, TouchPhase.Ended);
            yield return null;
            yield return null;
            Assert.AreEqual(0, Fingers().Count, "Neither is in space");
            Assert.AreEqual(1, Fingers("_others").Count, "One is left on the controls");
            Touch(1, label + 40 * Vector2.up, TouchPhase.Ended);
            yield return Settled();
            Assert.AreEqual(still, Distance, 0.001f, "One finger zoomed");
        }

        // One finger taps a button and another lands in space, both in one long frame.
        [UnityTest]
        public IEnumerator ATapBesideAFingerThatLandsLeavesOnlyThatOne()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var toggle = Middle(_hud.Q("time-toggle"));
            Touch(1, toggle, TouchPhase.Began);
            Touch(2, Free(), TouchPhase.Began);
            Touch(1, toggle, TouchPhase.Ended);
            yield return null;
            yield return null;
            Assert.AreEqual(1, Fingers().Count, "The one in space");
            Assert.AreEqual(0, Fingers("_others").Count, "The tap is over");
            Touch(2, Free(), TouchPhase.Ended);
            yield return null;
            yield return null;
            Assert.AreEqual(0, Fingers().Count, "All are up");
        }

        // Three fingers have no spread, and the two that are left must not take their distance for a pinch.
        [UnityTest]
        public IEnumerator TwoFingersLeftOfThreeStillPressButtons()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            IgnoreThreeFingers();
            yield return Tap(4, Middle(_hud.Q("time-toggle")));
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("speed-120").worldBound.width > 0);
            yield return Settled();
            var still = Distance;
            var label = Middle(_hud.Q(className: "command-pair"));
            var fastest = Middle(_hud.Q("speed-120"));
            var values = Middle(_hud.Query(className: "command-pair").Last());
            Touch(1, label, TouchPhase.Began);
            yield return null;
            Touch(2, fastest, TouchPhase.Began);
            yield return null;
            Touch(3, values, TouchPhase.Began);
            yield return null;
            yield return null;
            Assert.AreEqual(3, Fingers("_others").Count, "Three fingers on the controls");
            Touch(3, values, TouchPhase.Ended);
            yield return null;
            Touch(1, label + Vector2.right, TouchPhase.Moved);
            yield return null;
            yield return null;
            Touch(2, fastest, TouchPhase.Ended);
            yield return null;
            Touch(1, label + Vector2.right, TouchPhase.Ended);
            yield return Settled();
            Assert.AreEqual(120, Clock().RequestedSpeed, "The button under the second finger");
            Assert.AreEqual(still, Distance, 0.001f, "No pinch");
        }

        // A panel that scrolls keeps the moves of its finger to itself, as a button does.
        [UnityTest]
        public IEnumerator AFingerOnAScrollingPanelStillPinches()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            SpaceJunkyardTests.Submit(_hud.Q<Button>("collect"));
            var values = _hud.Q<ScrollView>(className: "station-rows");
            yield return SpaceJunkyardTests.AwaitChange(() => values.verticalScroller.highValue > 0);
            yield return Tap(3, Middle(_hud.Q("time-toggle")));
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("speed-120").worldBound.width > 0);
            yield return Settled();
            var still = Distance;
            var rest = Middle(values);
            Touch(1, rest, TouchPhase.Began);
            yield return null;
            yield return Slide(1, rest, 30 * Vector2.up);
            Assert.Greater(values.scrollOffset.y, 0, "One finger scrolls");
            rest += 30 * Vector2.up;

            yield return Tap(2, Middle(_hud.Q("speed-20")));
            yield return SpaceJunkyardTests.AwaitChange(() => Clock().Speed == 20);
            Assert.AreEqual(still, Distance, 0.001f, "A finger that scrolled and a tap are no pinch");

            var fastest = Middle(_hud.Q("speed-120"));
            Touch(2, fastest, TouchPhase.Began);
            yield return null;
            yield return Slide(1, rest, 60 * Vector2.up);
            Touch(2, fastest, TouchPhase.Ended);
            yield return null;
            Touch(1, rest + 60 * Vector2.up, TouchPhase.Ended);
            yield return Settled();
            Assert.AreNotEqual(still, Distance, "The finger on the panel makes a pinch");
            Assert.AreEqual(20, Clock().RequestedSpeed, "The pinch pressed 120x");
            Assert.AreEqual(0, Fingers("_others").Count + Fingers().Count, "All fingers are up");
        }

        // Whatever the zoom does, and all the way round at 120x.
        [UnityTest]
        public IEnumerator TheUsualViewIsFixedInSpace()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var opening = _camera.transform.rotation;
            yield return Wheel(Free(), -1);
            yield return Pinch(Free(), 0.1f, 0.14f, 8);
            yield return Stroke(1, Free(), 2 / Points * Vector2.right);
            Bridge.RequestSpeed(120);
            var (last, round) = (_tracker.Heading, 0f);
            yield return TestClock.Trip(12, () =>
            {
                Assert.Less(Turned(opening), 0.1f, "It turned");
                round += Mathf.DeltaAngle(last, _tracker.Heading);
                last = _tracker.Heading;
                return Mathf.Abs(round) > 360;
            });
        }

        // From the first frame of the turn on: round the orbit at 1x, in steps, and at 120x, and on a trip to a higher one with
        // both burns. Then two taps.
        [UnityTest]
        public IEnumerator AViewTurnedByHandKeepsItsAngleToTheShip()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            // 45 degrees a second, and up to a quarter more where a trip is lowest.
            const float most = 57;
            // Half the frames: the camera sits on the ship in every frame, however long.
            const float frame = 1 / 30f;
            var ship = _tracker.TrackedEntity;
            var opening = _camera.transform.rotation;
            Bridge.RequestSpeed(120);
            yield return TestClock.Trip(5, () => Clock().Speed == 120);
            var (seen, frames) = (opening, 0);
            yield return TestClock.Trip(5, () =>
            {
                Assert.Less(Turned(seen), most * TestClock.Step + 1.1f, $"A jump in frame {frames}");
                seen = _camera.transform.rotation;
                Look.Turn(new Vector2(2, 0));
                return ++frames > 40;
            });
            // Steep enough for the planet never to matter, wherever the ship is by now.
            Look.Turn(new Vector2(0, 20));
            yield return null;
            yield return null;
            var (turn, distance, last, round) = (Look.Rotation, Distance, _tracker.Heading, 0f);
            void Check(float limit)
            {
                var heading = (float)math.degrees(Manager.GetComponentData<OrbitTransfer>(ship).Heading);
                Assert.Less(Turned(Quaternion.Euler(0, heading, 0) * turn), 0.1f, "Another angle to the ship");
                Assert.AreEqual(distance, Distance, 0.01f, "The planet moved the camera");
                Assert.Less(OffCentre(ship), 0.002f, "The ship left the middle");
                var step = Mathf.DeltaAngle(last, heading);
                Assert.Less(Mathf.Abs(step), limit, "A swing");
                (last, round) = (heading, round + step);
            }
            Bridge.RequestSpeed(1);
            for (var angle = 0; angle < 360; angle += 30)
            {
                Manager.SetComponentData(ship, new Orbiter(26, math.radians(angle)));
                yield return null;
                yield return null;
                Check(360);
            }
            Bridge.RequestSpeed(120);
            yield return null;
            yield return null;
            Check(360);
            round = 0;
            yield return TestClock.Trip(10, () =>
            {
                Check(most * frame);
                return Mathf.Abs(round) > 360;
            }, frame);
            var orbit = Manager.GetComponentData<Orbiter>(ship);
            var mass = Manager.GetComponentData<Orbitable>(Manager.GetComponentData<OrbiterPoint>(ship).Body).Mass;
            // Just before the ship has to leave, so that it hardly waits.
            Manager.SetComponentData(ship, OrbitTransfer.Plan(orbit, new Orbiter(44, orbit.CurrentAngle + 1), mass));
            var (left, braked, arrived) = (false, false, 0);
            yield return TestClock.Trip(40, () =>
            {
                Check(most * frame);
                var flight = Manager.GetComponentData<OrbitTransfer>(ship);
                left |= flight.Burning && !flight.Circularizing;
                braked |= flight.Circularizing;
                arrived += flight.Remaining > 0 ? 0 : 1;
                return arrived > 10;
            }, frame);
            Assert.IsTrue(left && braked, "Not both burns");

            // Two taps, and the ship goes on turning. The way back is the short one.
            seen = _camera.transform.rotation;
            var (way, gone, still) = (Turned(opening), 0f, 0);
            Flight.Restore();
            // The view turns in real time, however many frames this machine draws in it.
            var patience = new Patience(10);
            while (still <= 30)
            {
                patience.Check("The view did not come back");
                yield return null;
                gone += Turned(seen);
                seen = _camera.transform.rotation;
                still = Turned(opening) < 0.1f ? still + 1 : 0;
            }
            Assert.Less(gone, 1.2f * way + 1, "A swing on the way back");
            Assert.AreEqual(Quaternion.identity, _camera.transform.parent.rotation, "Fixed in space again");
        }

        [UnityTest]
        public IEnumerator TurningLeavesNothingForTheGarbageCollector()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            var flight = (FlightCamera)typeof(SalvageHud).GetField("_flight", Hidden)
                .GetValue(Object.FindAnyObjectByType<SalvageHud>());
            var update = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), flight,
                typeof(FlightCamera).GetMethod("Update", Hidden));
            var look = flight.Look;
            void Turn()
            {
                look.Hold();
                look.Turn(new Vector2(3, -1));
                look.Move(new Vector2(0.01f, 0));
                update();
            }
            Turn();
            NoGarbage.InFrames(200, _ => Turn());
        }

        // Three fingers open the cheats, which a player's game does not have.
        private static void IgnoreThreeFingers()
        {
            var input = GameCheats.Menu.GetType().GetField("_input", Hidden).GetValue(GameCheats.Menu);
            var disconnect = input.GetType().GetField("_disconnect", Hidden);
            ((System.Action)disconnect.GetValue(input))();
            disconnect.SetValue(input, (System.Action)(() => { }));
        }

        // Those that the view counts, in space or on the controls.
        private static ICollection Fingers(string which = "_fingers")
        {
            var flight = typeof(SalvageHud).GetField("_flight", Hidden).GetValue(Object.FindAnyObjectByType<SalvageHud>());
            var hands = typeof(FlightCamera).GetField("_hands", Hidden).GetValue(flight);
            return (ICollection)typeof(FlightHands).GetField(which, Hidden).GetValue(hands);
        }

        // Hears clicks again, and forgets the pointers it still takes for pressed.
        private static IEnumerator Refresh(InputSystemUIInputModule module, InputActionReference click)
        {
            module.leftClick = click;
            module.enabled = false;
            yield return null;
            module.enabled = true;
            yield return null;
            yield return null;
        }

        private float Turned(Quaternion from)
        {
            return Quaternion.Angle(from, _camera.transform.rotation);
        }

        // From the middle of the screen, as shares of it.
        private Vector2 Seen(Entity ship)
        {
            return (Vector2)_camera.WorldToViewportPoint(Manager.GetComponentData<LocalToWorld>(ship).Position) - new Vector2(0.5f, 0.5f);
        }

        private float OffCentre(Entity ship)
        {
            return Seen(ship).magnitude;
        }

        private static IEnumerator Wait(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
        }

        private IEnumerator Stroke(int finger, Vector2 from, Vector2 by)
        {
            Touch(finger, from, TouchPhase.Began);
            yield return null;
            for (var step = 1; step <= 10; step++)
            {
                Touch(finger, from + by * step / 10, TouchPhase.Moved);
                yield return null;
            }
            Touch(finger, from + by, TouchPhase.Ended);
            yield return null;
            yield return Wait(0.2f);
        }

        // A finger that is down already, and stays down.
        private IEnumerator Slide(int finger, Vector2 from, Vector2 by)
        {
            for (var step = 1; step <= 10; step++)
            {
                Touch(finger, from + by * step / 10, TouchPhase.Moved);
                yield return null;
            }
        }

        private IEnumerator MouseDrag(MouseButton button, Vector2 by)
        {
            // After touches the pointer is a new one, which knows its place only once it has moved.
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() + Vector2.up * 5 });
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() });
            yield return null;
            for (var step = 0; step <= 10; step++)
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() + by * step / 10 }.WithButton(button));
                yield return null;
            }
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() + by });
            yield return null;
            yield return Wait(0.2f);
        }
    }
}
