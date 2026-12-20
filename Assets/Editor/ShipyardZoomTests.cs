using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.Tools.Camera;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using InputKey = UnityEngine.InputSystem.Key;
using TouchPhase = UnityEngine.TouchPhase;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        private InputSettings.BackgroundBehavior _background;
        private InputSettings.EditorInputBehaviorInPlayMode _routing;

        [UnityTest]
        public IEnumerator FullShipStartsInTheUsualViewAndFitsAtBothLimits()
        {
            yield return new EnterPlayMode();
            var keys = AddKeys();
            try
            {
                yield return OpenRichYard(3000);
                OpenDesign(BigShipTests.Full());
                yield return Settle();
                Press("launch");
                yield return EnterFlight();
                var ship = Ship(World);
                var view = Camera.main;
                Assert.AreEqual(34, Distance(view), 0.01f, "Today's largest ships begin in the usual view");
                PressFlight("speed-120");
                yield return Within(30, () => World.GetComponentData<ShipEnergy>(ship).Deployment == 1 &&
                    World.GetComponentData<SolarAim>(ship).Deployment == 1);
                PressFlight("speed-1");
                yield return HoldKey(keys, InputKey.NumpadPlus, view, 0);
                FlightZoomTests.AssertShipFits(view, ship, 0.4f);
                var close = Distance(view);
                yield return HoldKey(keys, InputKey.NumpadMinus, view, 0);
                Assert.AreEqual(FlightView.Far, Distance(view), 0.01f);
                FlightZoomTests.AssertOrbitInView(view, ship);
                Debug.Log($"Flight zoom for the full ship: {close:F2} to {Distance(view):F1}.");
            }
            finally
            {
                RemoveKeys(keys);
            }
        }

        [UnityTest]
        public IEnumerator FlightZoomCarriesOverARefitAndAnotherShip()
        {
            yield return new EnterPlayMode();
            var keys = AddKeys();
            try
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return MoorMochi();
                var ship = Ship(World);
                var view = Camera.main;
                Assert.AreEqual(34, Distance(view), 0.01f, "The starter begins in the usual view");
                yield return HoldKey(keys, InputKey.Equals, view, 0);
                var close = Distance(view);
                Assert.Less(close, 10, "Plus came closer");
                FlightZoomTests.AssertShipFits(view, ship, 0.4f);

                // The yard covers the flight. Its pinch is its own, and the flight hears no keys.
                yield return OpenBay();
                var yardView = _camera.orthographicSize;
                var middle = At(Vector3.zero);
                Touch(0, middle + Vector2.left * 200, TouchPhase.Began);
                Touch(1, middle + Vector2.right * 200, TouchPhase.Began);
                Touch(1, middle + Vector2.right * 60, TouchPhase.Moved);
                Touch(0, middle + Vector2.left * 60, TouchPhase.Moved);
                Touch(1, middle + Vector2.right * 60, TouchPhase.Ended);
                Touch(0, middle + Vector2.left * 60, TouchPhase.Ended);
                yield return HoldKey(keys, InputKey.Equals, null, 20);
                Assert.Greater(_camera.orthographicSize, yardView, "The yard zooms with its own pinch");
                Assert.AreEqual(close, Distance(view), 0.001f, "The flight moved under the yard");

                // A refit keeps the distance, as long as the new ship still fits.
                SwapHold();
                yield return Settle();
                Press("launch");
                yield return LeaveBay();
                yield return Steady(view);
                Assert.GreaterOrEqual(Distance(view), close - 0.001f);
                FlightZoomTests.AssertShipFits(view, ship, 0.4f);

                // Open wings need more room. The view backs off just enough to keep them.
                PressFlight("speed-120");
                yield return Within(30, () => World.GetComponentData<ShipEnergy>(ship).Deployment == 1 &&
                    World.GetComponentData<SolarAim>(ship).Deployment == 1);
                PressFlight("speed-1");
                yield return Steady(view);
                FlightZoomTests.AssertShipFits(view, ship, 0.4f);

                // Back out a little. Another ship and back again keep that distance.
                yield return HoldKey(keys, InputKey.Minus, view, 12);
                var chosen = Distance(view);
                yield return Follow(Bare(ship), view);
                Assert.AreEqual(chosen, Distance(view), 0.01f, "Switching ships kept the chosen distance");
                yield return Follow(ship, view);
                Assert.AreEqual(chosen, Distance(view), 0.01f, "Switching back kept the chosen distance");
            }
            finally
            {
                RemoveKeys(keys);
            }
        }

        // Batch mode has no focused Game view, so keys must reach the game regardless.
        private Keyboard AddKeys()
        {
            var settings = InputSystem.settings;
            _background = settings.backgroundBehavior;
            _routing = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            return InputSystem.AddDevice<Keyboard>();
        }

        private void RemoveKeys(Keyboard keys)
        {
            InputSystem.RemoveDevice(keys);
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _routing;
        }

        private static float Distance(Camera view)
        {
            return view.transform.localPosition.magnitude;
        }

        // A ship with nothing to show, on the station ring.
        private static Entity Bare(Entity ship)
        {
            var other = World.CreateEntity(typeof(LocalTransform), typeof(LocalToWorld), typeof(OrbitTransfer),
                typeof(CollectRequest));
            World.SetComponentData(other, LocalTransform.Identity);
            World.AddComponentData(other, new Orbiter(44));
            World.AddComponentData(other, World.GetComponentData<OrbiterPoint>(ship));
            World.AddComponentData(other, World.GetComponentData<Collector>(ship));
            World.AddComponentData(other, new ShipFuel(0.15));
            World.AddComponentData(other, new ShipCargo { Capacity = 9 });
            World.AddComponentData(other, new ShipEnergy(180, 2, 1));
            World.AddComponentData(other, new ShipName { Value = new FixedString64Bytes("Bare") });
            return other;
        }

        private static IEnumerator Follow(Entity ship, Camera view)
        {
            using var query = World.CreateEntityQuery(typeof(ShipSelection));
            query.SetSingleton(new ShipSelection { Ship = ship });
            var tracker = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<CameraTrackerSystem>();
            yield return Within(10, () => tracker.TrackedEntity == ship);
            yield return Steady(view);
        }

        // Holds a key for a number of frames, or until the view stops if none are given. Without a view, only waits.
        private static IEnumerator HoldKey(Keyboard keys, InputKey key, Camera view, int frames)
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(key));
            yield return null;
            for (var frame = 1; frame < frames; frame++)
            {
                yield return null;
            }
            if (frames == 0)
            {
                yield return Steady(view);
            }
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return null;
            if (view != null)
            {
                yield return Steady(view);
            }
        }

        private static IEnumerator Steady(Camera view)
        {
            var last = float.NaN;
            var still = 0;
            yield return Within(20, () =>
            {
                var now = Distance(view);
                still = Mathf.Abs(now - last) < 1e-4f ? still + 1 : 0;
                last = now;
                return still >= 3;
            });
        }
    }
}
