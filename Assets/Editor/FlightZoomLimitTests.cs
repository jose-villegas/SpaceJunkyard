using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests
{
    public partial class FlightViewTests
    {
        // A frame on a busy machine, in which the wings open at once at 120x.
        private const float LongFrame = 0.25f;
        // A frame short enough to see the wings half open at 120x.
        private const float ShortFrame = 0.02f;

        private static SalvageHudSystem Bridge =>
            Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();

        [UnityTest]
        public IEnumerator TheFarthestViewKeepsEveryOrbitAndTheStationRingInView()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            var ship = _tracker.TrackedEntity;
            var guide = GameObject.Find("Current orbit").GetComponent<LineRenderer>();
            foreach (var aspect in new[] { 1600f / 900, 1600f / 720 })
            {
                _camera.aspect = aspect;
                // In the parking orbit, then in the station orbit the ship flies after its first pickup or sale.
                foreach (var radius in new[] { 26.0, 44 })
                {
                    for (var phase = 0; phase < 8; phase++)
                    {
                        Manager.SetComponentData(ship, new Orbiter(radius, phase * math.PI_DBL / 4));
                        yield return HoldOut();
                        AssertAllInView(guide, $"{radius} at phase {phase}, aspect {aspect:F2}");
                    }
                }
            }

            // On the way out to a pocket, with the whole transfer drawn.
            Manager.SetComponentData(ship, new Orbiter(26));
            yield return null;
            Assert.IsTrue(Bridge.Request(OrderAction.Collect), "Collect");
            Bridge.RequestSpeed(120);
            var deadline = Time.realtimeSinceStartup + 60;
            yield return new WaitUntil(() => Manager.GetComponentData<OrbitTransfer>(ship).Remaining > 0 ||
                Time.realtimeSinceStartup > deadline);
            var checks = 0;
            var ellipses = 0;
            var targets = 0;
            var target = GameObject.Find("Target orbit").GetComponent<LineRenderer>();
            InputSystem.QueueStateEvent(_keys, new KeyboardState(Key.Minus));
            while (Manager.GetComponentData<OrbitTransfer>(ship).Remaining > 0)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "The transfer never ended");
                yield return null;
                var settled = Distance;
                yield return null;
                var flight = Manager.GetComponentData<OrbitTransfer>(ship);
                if (settled == Distance && flight.Remaining > 0)
                {
                    var where = $"Transfer at {flight.Remaining:F1}";
                    AssertAllInView(guide, where);
                    if (target.enabled)
                    {
                        AssertLineInView(target, $"Target orbit, {where}");
                        targets++;
                    }
                    checks++;
                    // Along the half ellipse itself, not while waiting to set off.
                    if (flight.Shape.High - flight.Shape.Low > 1)
                    {
                        ellipses++;
                    }
                }
            }
            InputSystem.QueueStateEvent(_keys, new KeyboardState());
            Assert.Greater(checks, 3, "The transfer was too quick to look at");
            Assert.Greater(ellipses, 0, "No settled look along the transfer ellipse");
            Assert.Greater(targets, 0, "The target orbit was never shown");
        }

        [UnityTest]
        public IEnumerator TheViewNeverComesInsideTheNearLimitWhileTheShipGrows([Values(LongFrame, ShortFrame)] float frame)
        {
            yield return new EnterPlayMode();
            yield return Fly();
            var ship = _tracker.TrackedEntity;
            var bridge = Bridge;
            yield return Landed();
            // Paused with the wings folded, as close as the ship allows.
            Time.timeScale = 0;
            var energy = Manager.GetComponentData<ShipEnergy>(ship);
            energy.OpenSeconds = 0;
            Manager.SetComponentData(ship, energy);
            var aim = Manager.GetComponentData<SolarAim>(ship);
            aim.Deployment = 0;
            Manager.SetComponentData(ship, aim);
            yield return null;
            yield return null;
            var open = bridge.ShipRadius;
            yield return Hold(Key.Equals);
            Assert.AreEqual(0, Manager.GetComponentData<SolarAim>(ship).Deployment, "The wings opened before the test could look");
            var worst = float.MaxValue;
            var frames = 0;
            var spill = float.MinValue;
            var behind = float.MinValue;
            var halfOpen = 0;
            var drawn = true;
            System.Action check = () =>
            {
                frames++;
                worst = math.min(worst, Distance - FlightView.Near(bridge.ShipRadius, _camera.fieldOfView, _camera.aspect));
                if (drawn)
                {
                    // As this frame is drawn, against the ship's reach measured here.
                    spill = math.max(spill, Spill(_camera, ship));
                    behind = math.max(behind, Reach(ship) - bridge.ShipRadius);
                    var deployment = Manager.GetComponentData<SolarAim>(ship).Deployment;
                    halfOpen += deployment > 0 && deployment < 1 ? 1 : 0;
                }
            };
            var capture = Time.captureDeltaTime;
            bridge.Updated += check;
            try
            {
                // The wings open at 120x in frames of a fixed length, so that the wings and the ship move as far between
                // two frames as they do on a machine this busy.
                Time.timeScale = 1;
                Time.captureDeltaTime = frame;
                bridge.RequestSpeed(120);
                var deadline = Time.realtimeSinceStartup + 20;
                yield return new WaitUntil(() => Manager.GetComponentData<ShipEnergy>(ship).Deployment == 1 &&
                    Manager.GetComponentData<SolarAim>(ship).Deployment == 1 || Time.realtimeSinceStartup > deadline);
                Assert.Less(Time.realtimeSinceStartup, deadline, "The wings never opened");
                Time.captureDeltaTime = capture;
                bridge.RequestSpeed(1);
                Assert.GreaterOrEqual(worst, -1e-3f, $"Inside the near limit while the wings opened, over {frames} frames");
                yield return SpaceJunkyardTests.AwaitChange(() => Clock().Speed == 1);
                yield return null;
                yield return Resting(bridge);
                drawn = false;
                Assert.Greater(bridge.ShipRadius, open * 1.1f, "Open wings reach further");
                if (frame == ShortFrame)
                {
                    Assert.Greater(halfOpen, 0, "The wings were never seen half open");
                }
                Assert.LessOrEqual(behind, 1e-3f, $"The measured ship lagged its wings, over {frames} frames");
                Assert.LessOrEqual(spill, 0, $"Cut off while the wings opened, over {frames} frames");
                AssertShipFits(_camera, ship, 0.4f);

                // Another ship twice the size, seen from as close as this one allows.
                var big = Copy(ship, Entity.Null);
                foreach (var child in Manager.GetBuffer<Child>(ship).ToNativeArray(Allocator.Temp))
                {
                    var part = Copy(child.Value, big);
                    var place = Manager.GetComponentData<LocalTransform>(part);
                    Manager.SetComponentData(part, place.WithPosition(2 * place.Position).WithScale(2 * place.Scale));
                }
                var small = bridge.ShipRadius;
                frames = 0;
                worst = float.MaxValue;
                using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));
                selection.SetSingleton(new ShipSelection { Ship = big });
                deadline = Time.realtimeSinceStartup + 10;
                yield return new WaitUntil(() => bridge.ShipRadius > 1.5f * small || Time.realtimeSinceStartup > deadline);
                Assert.Greater(bridge.ShipRadius, 1.5f * small, "The bigger ship was never measured");
                yield return Landed();
                yield return Resting(bridge);
                Assert.GreaterOrEqual(worst, -1e-3f, $"Inside the bigger ship's near limit, over {frames} frames");
                AssertShipFits(_camera, big, 0.4f);
            }
            finally
            {
                Time.captureDeltaTime = capture;
                bridge.Updated -= check;
            }
        }

        [UnityTest]
        public IEnumerator AChosenDistanceOutlastsAMomentWithoutAShip()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            var ship = _tracker.TrackedEntity;
            InputSystem.QueueStateEvent(_keys, new KeyboardState(Key.Minus));
            yield return new WaitForSecondsRealtime(0.5f);
            InputSystem.QueueStateEvent(_keys, new KeyboardState());
            yield return Settled();
            var chosen = Distance;
            Assert.Greater(chosen, 40, "Minus drew back");
            using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));

            // Nothing selected for a few frames, then another ship.
            selection.SetSingleton(new ShipSelection { Ship = Entity.Null });
            for (var frame = 0; frame < 5; frame++)
            {
                yield return null;
                Assert.AreEqual(chosen, Distance, 0.001f, $"Without a ship, frame {frame}");
            }
            var other = Copy(ship, Entity.Null);
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return new WaitUntil(() => Bridge.Selected == other && Bridge.ShipRadius > 0);
            yield return Settled();
            Assert.AreEqual(chosen, Distance, 0.001f, "Another ship after none");

            // The selected ship switched off for a few frames, then on again.
            Manager.SetEnabled(other, false);
            for (var frame = 0; frame < 5; frame++)
            {
                yield return null;
                Assert.AreEqual(chosen, Distance, 0.001f, $"With the ship switched off, frame {frame}");
            }
            Manager.SetEnabled(other, true);
            yield return new WaitUntil(() => Bridge.Selected == other && Bridge.ShipRadius > 0);
            yield return Settled();
            Assert.AreEqual(chosen, Distance, 0.001f, "The same ship switched on again");
        }

        // The entity and everything below it, hung from another parent. Returns the copy of the entity itself.
        private static Entity Copy(Entity entity, Entity parent)
        {
            var below = Manager.HasBuffer<Child>(entity)
                ? Manager.GetBuffer<Child>(entity).ToNativeArray(Allocator.Temp)
                : new NativeArray<Child>(0, Allocator.Temp);
            var copy = Manager.Instantiate(entity);
            Manager.RemoveComponent<Child>(copy);
            Manager.RemoveComponent<PreviousParent>(copy);
            if (parent != Entity.Null)
            {
                Manager.SetComponentData(copy, new Parent { Value = parent });
            }
            foreach (var child in below)
            {
                Copy(child.Value, copy);
            }
            return copy;
        }

        // The drawn orbit and every pocket, inside the view.
        private void AssertAllInView(LineRenderer guide, string where)
        {
            Assert.IsTrue(guide.enabled, where);
            AssertLineInView(guide, where);
            using var pockets = Manager.CreateEntityQuery(typeof(GarbageSpawnControl), typeof(LocalToWorld));
            foreach (var pocket in pockets.ToComponentDataArray<LocalToWorld>(Allocator.Temp))
            {
                AssertInView(pocket.Position, $"Pocket, {where}");
            }
        }

        private void AssertLineInView(LineRenderer line, string where)
        {
            for (var i = 0; i < line.positionCount; i += 4)
            {
                AssertInView(line.transform.TransformPoint(line.GetPosition(i)), $"Point {i}, {where}");
            }
        }

        private void AssertInView(Vector3 point, string what)
        {
            var view = _camera.WorldToViewportPoint(point);
            Assert.That(view.x, Is.InRange(0.005f, 0.995f), $"{what} leaves the side: {view}, distance {Distance:F1}");
            Assert.That(view.y, Is.InRange(0.005f, 0.995f), $"{what} leaves the top or bottom: {view}, distance {Distance:F1}");
        }

        private IEnumerator HoldOut()
        {
            yield return Hold(Key.Minus);
        }

        // The camera glides onto a newly followed ship over a second of game time, which stands still while paused,
        // and trails the ship until it arrives.
        private IEnumerator Landed()
        {
            var deadline = Time.realtimeSinceStartup + 10;
            yield return new WaitUntil(() => _camera.transform.parent.position == (Vector3)_tracker.TrackedTransform.Position ||
                Time.realtimeSinceStartup > deadline);
            Assert.Less(Time.realtimeSinceStartup, deadline, "The camera never reached the ship");
        }

        // Until the view stops for two frames, or rides the near limit of a ship that is still turning its wings.
        private IEnumerator Resting(SalvageHudSystem bridge)
        {
            var deadline = Time.realtimeSinceStartup + 10;
            var last = float.NaN;
            var still = 0;
            while (still < 2)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "The view kept moving");
                var near = FlightView.Near(bridge.ShipRadius, _camera.fieldOfView, _camera.aspect);
                still = last.Equals(Distance) || Distance <= 1.001f * near ? still + 1 : 0;
                last = Distance;
                yield return null;
            }
        }

        private IEnumerator Hold(Key key)
        {
            InputSystem.QueueStateEvent(_keys, new KeyboardState(key));
            yield return null;
            yield return Settled();
            InputSystem.QueueStateEvent(_keys, new KeyboardState());
            yield return null;
        }
    }
}
