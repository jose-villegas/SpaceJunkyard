using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Tests.Clay;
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
using UnityEngine.UIElements;
using InputKey = UnityEngine.InputSystem.Key;
using TouchPhase = UnityEngine.TouchPhase;

namespace SpaceJunkyard.Tests.Screens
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
                yield return TestClock.Trip(30, () => World.GetComponentData<ShipEnergy>(ship).Deployment == 1 &&
                    World.GetComponentData<SolarAim>(ship).Deployment == 1);
                PressFlight("speed-1");
                yield return HoldKey(keys, InputKey.NumpadPlus, view, 0);
                FlightViewTests.AssertShipFits(view, ship, 0.4f);
                var close = Distance(view);
                yield return HoldKey(keys, InputKey.NumpadMinus, view, 0);
                var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
                Assert.AreEqual(FlightView.Far(bridge.Reach, 60, view.aspect, 60), Distance(view), 0.01f);
                FlightViewTests.AssertOrbitInView(view, ship);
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
                FlightViewTests.AssertShipFits(view, ship, 0.4f);

                // Back out to somewhere in between, where a key that leaked through the yard would show either way.
                yield return HoldKey(keys, InputKey.Minus, view, 0.6f);
                var between = Distance(view);
                Assert.Greater(between, close * 1.5f);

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
                _root.Q<TextField>("ship-name").Focus();
                yield return HoldKey(keys, InputKey.Minus, null, 0.3f);
                yield return HoldKey(keys, InputKey.Equals, null, 0.3f);
                Assert.Greater(_camera.orthographicSize, yardView, "The yard zooms with its own pinch");
                Assert.AreEqual(between, Distance(view), 0.001f, "The flight moved under the yard");

                // Nobody sees the ship in orbit while the yard is open, so nothing measures it.
                using var extents = World.CreateEntityQuery(typeof(ShipExtent));
                extents.SetSingleton(new ShipExtent { Radius = -1 });
                for (var frame = 0; frame < 5; frame++)
                {
                    yield return null;
                }
                Assert.AreEqual(-1, extents.GetSingleton<ShipExtent>().Radius, "The hidden ship was measured");

                // The first frame back in orbit measures the refitted ship. The view keeps its distance unless the new
                // ship needs more room.
                var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
                var measured = -1f;
                var reach = -1f;
                System.Action first = () =>
                {
                    if (measured < 0)
                    {
                        measured = bridge.ShipRadius;
                        reach = FlightViewTests.Reach(ship);
                    }
                };
                bridge.Updated += first;
                try
                {
                    SwapHold();
                    yield return Settle();
                    Press("launch");
                    yield return LeaveBay();
                }
                finally
                {
                    bridge.Updated -= first;
                }
                Assert.AreEqual(reach, measured, 0.01f * reach, "The first frame after the refit measured the old ship");
                yield return Steady(view);
                var near = FlightView.Near(FlightViewTests.Reach(ship), view.fieldOfView, view.aspect);
                Assert.AreEqual(Mathf.Max(between, near), Distance(view), 0.01f, "The refit changed the chosen distance");
                FlightViewTests.AssertShipFits(view, ship, 0);

                // Open wings need more room. The view backs off just enough to keep them.
                PressFlight("speed-120");
                yield return TestClock.Trip(30, () => World.GetComponentData<ShipEnergy>(ship).Deployment == 1 &&
                    World.GetComponentData<SolarAim>(ship).Deployment == 1);
                PressFlight("speed-1");
                yield return Steady(view);
                FlightViewTests.AssertShipFits(view, ship, 0);

                // Back out a little. Another ship and back again keep that distance.
                yield return HoldKey(keys, InputKey.Minus, view, 0.3f);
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
            World.AddComponentData(other, World.GetComponentData<ShipWeight>(ship));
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

        // Holds a key for some real seconds, or until the view stops if none are given. Without a view, only waits.
        private static IEnumerator HoldKey(Keyboard keys, InputKey key, Camera view, float seconds)
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(key));
            yield return null;
            if (seconds > 0)
            {
                yield return new WaitForSecondsRealtime(seconds);
            }
            else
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
