using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.Tools.Camera;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace SpaceJunkyard.Tests
{
    // Fingers, the wheel and keys go through the Input System and the flight's event system, as in a player.
    public class FlightZoomTests
    {
        private InputSettings.BackgroundBehavior _background;
        private InputSettings.EditorInputBehaviorInPlayMode _routing;
        private Touchscreen _screen;
        private Mouse _mouse;
        private Keyboard _keys;
        private VisualElement _hud;
        private Camera _camera;
        private CameraTrackerSystem _tracker;
        private int _sounds;

        private static EntityManager Manager => Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
        private float Distance => _camera.transform.localPosition.magnitude;

        [UnityTearDown]
        public IEnumerator Leave()
        {
            GameSound.Played -= Count;
            if (_screen != null)
            {
                InputSystem.RemoveDevice(_screen);
                InputSystem.RemoveDevice(_mouse);
                InputSystem.RemoveDevice(_keys);
                InputSystem.settings.backgroundBehavior = _background;
                InputSystem.settings.editorInputBehaviorInPlayMode = _routing;
                _screen = null;
            }
            if (Application.isPlaying)
            {
                Time.timeScale = 1;
                yield return new ExitPlayMode();
            }
        }

        [TestCase(1600, 900)]
        [TestCase(1600, 720)]
        public void LimitsFrameTheWholeShipAndItsWholeOrbit(int width, int height)
        {
            var host = new GameObject("Limits");
            try
            {
                var camera = host.AddComponent<Camera>();
                camera.fieldOfView = 60;
                camera.nearClipPlane = 0.3f;
                camera.aspect = (float)width / height;
                var tilt = Quaternion.Euler(60, 0, 0);
                var random = new Unity.Mathematics.Random(7);
                foreach (var radius in new[] { 0.4f, 1.7f, 4, 9 })
                {
                    camera.transform.SetPositionAndRotation(tilt * Vector3.back * FlightView.Near(radius, 60, camera.aspect), tilt);
                    var low = 1f;
                    var high = 0f;
                    for (var i = 0; i < 500; i++)
                    {
                        var view = camera.WorldToViewportPoint(random.NextFloat3Direction() * radius);
                        Assert.Greater(view.z, camera.nearClipPlane + 0.5f, $"Radius {radius} reaches the near plane");
                        Assert.That(view.x, Is.InRange(0f, 1f), $"Radius {radius} is cut off at the side");
                        Assert.That(view.y, Is.InRange(0f, 1f), $"Radius {radius} is cut off at the top or bottom");
                        low = math.min(low, view.y);
                        high = math.max(high, view.y);
                    }
                    if (radius > 1)
                    {
                        Assert.Greater(high - low, 0.8f, $"Radius {radius} does not fill the view");
                    }
                }

                // The ship at the centre, its parking orbit wherever the ship is on it, and the planet inside.
                camera.transform.SetPositionAndRotation(tilt * Vector3.back * FlightView.Far, tilt);
                for (var phase = 0; phase < 16; phase++)
                {
                    var earth = -26 * new float3(math.cos(phase * math.PI / 8), 0, math.sin(phase * math.PI / 8));
                    for (var i = 0; i < 64; i++)
                    {
                        var angle = i * math.PI / 32;
                        var view = camera.WorldToViewportPoint(earth + 26 * new float3(math.cos(angle), 0, math.sin(angle)));
                        Assert.That(view.x, Is.InRange(0.02f, 0.98f), $"Orbit at phase {phase} leaves the side");
                        Assert.That(view.y, Is.InRange(0.02f, 0.98f), $"Orbit at phase {phase} leaves the top or bottom");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void TodaysShipsStartInTheUsualViewAndBiggerOnesFurther()
        {
            // Open wings at the far corner of the build area are as far as a ship of today reaches. In orbit every design
            // is drawn at a quarter of its size in the yard.
            var widest = FlightView.Near(0.245f * (ShipBlueprintReach() + 7), 60, 16f / 9);
            Assert.AreEqual(34, FlightView.Start(widest, 34));
            Assert.Greater(FlightView.Start(2.5f * widest, 34), 34);
            Assert.GreaterOrEqual(FlightView.Farthest(10 * widest, 34), FlightView.Start(10 * widest, 34));
            Assert.AreEqual(FlightView.Far, FlightView.Farthest(widest, 34));
        }

        [UnityTest]
        public IEnumerator WheelAndPinchMoveOnlyTheCameraAtSixteenByNine()
        {
            yield return new EnterPlayMode();
            yield return Zoom(1600f / 900);
        }

        [UnityTest]
        public IEnumerator WheelAndPinchMoveOnlyTheCameraOnAWidePhone()
        {
            yield return new EnterPlayMode();
            yield return Zoom(1600f / 720);
        }

        private static float ShipBlueprintReach()
        {
            return math.length(World.Ships.ShipBlueprint.Reach);
        }

        private IEnumerator Zoom(float aspect)
        {
            yield return Fly();
            _camera.aspect = aspect;
            var ship = _tracker.TrackedEntity;
            var usual = Distance;
            Assert.AreEqual(34, usual, 0.01f, "Today's view is where every flight starts");
            var tilt = _camera.transform.localRotation;
            var heading = _camera.transform.localPosition.normalized;

            // The wheel in open space draws back. Over a panel it belongs to the panel.
            var heard = 0;
            EventCallback<WheelEvent> listen = _ => heard++;
            _hud.panel.visualTree.RegisterCallback(listen, TrickleDown.TrickleDown);
            yield return Wheel(Middle(_hud.Q("selection-panel")), -1);
            _hud.panel.visualTree.UnregisterCallback(listen, TrickleDown.TrickleDown);
            Assert.Greater(heard, 0, "The Input System did not reach the flight panel");
            Assert.AreEqual(usual, Distance, 0.001f, "The wheel over a panel moved the view");
            yield return Wheel(Free(), -1);
            yield return Settled();
            Assert.Greater(Distance, usual * 1.05f, "The wheel did not zoom out");
            var wheeled = Distance;
            yield return Wheel(Middle(_hud.Q("selection-panel")), -1);
            yield return Wheel(Middle(_hud.Q("simulation-panel")), 1);
            yield return Settled();
            Assert.AreEqual(wheeled, Distance, 0.001f, "The wheel over a panel moved the view");

            // Two fingers apart come closer, as far as the whole ship still fits.
            yield return Pinch(Free(), 0.08f, 0.4f, 12);
            yield return Settled();
            Assert.Less(Distance, usual, "Spreading two fingers did not zoom in");
            yield return Pinch(Free(), 0.05f, 0.45f, 12);
            yield return Pinch(Free(), 0.05f, 0.45f, 12);
            yield return Settled();
            var nearest = Distance;
            AssertShipFits(_camera, ship, 0.45f);
            Assert.AreEqual(tilt, _camera.transform.localRotation, "Zoom never tilts the view");
            Assert.Less(Vector3.Angle(heading, _camera.transform.localPosition), 0.1f, "Zoom stays on the line of sight");
            Assert.Less(math.distance(_camera.transform.parent.position, Manager.GetComponentData<LocalToWorld>(ship).Position), 0.001f,
                "The view stays centred on the ship");

            // Out again, and as far as the whole parking orbit is in view.
            for (var notch = 0; notch < 80; notch++)
            {
                yield return Wheel(Free(), -1);
            }
            yield return Settled();
            Assert.Greater(Distance, nearest * 10);
            AssertOrbitInView(_camera, ship);
            Assert.AreEqual(FlightView.Far, Distance, 0.01f);
            Debug.Log($"Flight zoom for the authored Mochi: {nearest:F2} to {Distance:F1}, starting at {usual:F1}.");
        }

        [UnityTest]
        public IEnumerator APinchNeverPressesAButtonNorChangesTheSimulation()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            var ship = _tracker.TrackedEntity;
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("collect").enabledInHierarchy);
            GameSound.Played += Count;

            // Paused: nothing moves in the world, but the view still does.
            Time.timeScale = 0;
            yield return null;
            var orbit = Manager.GetComponentData<Orbiter>(ship);
            var clock = Clock().ElapsedTime;
            var start = Distance;
            var collect = Middle(_hud.Q("collect"));
            Touch(1, collect, TouchPhase.Began);
            yield return null;
            Touch(2, Free(), TouchPhase.Began);
            yield return null;
            for (var step = 1; step <= 8; step++)
            {
                Touch(2, Free() + new Vector2(0, -40 * step), TouchPhase.Moved);
                yield return null;
            }
            Touch(2, Free() + new Vector2(0, -320), TouchPhase.Ended);
            yield return null;
            Touch(1, collect, TouchPhase.Ended);
            yield return Settled();
            Assert.AreNotEqual(start, Distance, "A finger on Collect and one in space make a pinch");
            Assert.IsFalse(Manager.GetComponentData<CollectRequest>(ship).Pending, "The pinch pressed Collect");
            Assert.AreEqual(0, _sounds, "A pinch makes no sound");
            Assert.AreEqual(clock, Clock().ElapsedTime, "Paused time moved");
            Assert.AreEqual(orbit.CurrentAngle, Manager.GetComponentData<Orbiter>(ship).CurrentAngle);

            // The controls still answer a plain tap afterwards, and the view keeps its distance.
            Time.timeScale = 1;
            var zoomed = Distance;
            yield return Tap(3, Middle(_hud.Q("speed-120")));
            yield return SpaceJunkyardTests.AwaitChange(() => Clock().Speed == 120);
            yield return Wheel(Free(), 1);
            yield return Settled();
            Assert.Less(Distance, zoomed, "The wheel at 120x");
            yield return Tap(4, collect);
            yield return SpaceJunkyardTests.AwaitChange(() => Manager.GetComponentData<Collector>(ship).Target != Entity.Null);
            Assert.Greater(_sounds, 0, "Collect answers as before");

            // A held key moves the view every frame, without leaving anything for the garbage collector.
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var zoom = typeof(SalvageHud).GetField("_zoom", hidden).GetValue(Object.FindAnyObjectByType<SalvageHud>());
            var update = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), zoom,
                zoom.GetType().GetMethod("Update", hidden));
            InputSystem.QueueStateEvent(_keys, new KeyboardState(Key.Minus));
            yield return null;
            update();
            var before = System.GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < 200; frame++)
            {
                update();
            }
            Assert.AreEqual(before, System.GC.GetAllocatedBytesForCurrentThread(), "The zoom allocates as it moves");
            InputSystem.QueueStateEvent(_keys, new KeyboardState());
            yield return null;
        }

        private IEnumerator Fly()
        {
            _background = InputSystem.settings.backgroundBehavior;
            _routing = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _screen = InputSystem.AddDevice<Touchscreen>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keys = InputSystem.AddDevice<Keyboard>();
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SampleScene.unity");
            _tracker = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<CameraTrackerSystem>();
            yield return SpaceJunkyardTests.AwaitChange(() => _tracker.TrackedEntity != Entity.Null);
            _camera = Camera.main;
            _hud = GameObject.Find("Commands").GetComponent<UIDocument>().rootVisualElement;
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("selection-panel").worldBound.width > 0);
            yield return null;
            yield return null;
        }

        private void Count(Shared.Sound.Sound sound)
        {
            _sounds++;
        }

        private static GameDynamics Clock()
        {
            using var query = Manager.CreateEntityQuery(typeof(GameDynamics));
            return query.GetSingleton<GameDynamics>();
        }

        // Open space above the ship, clear of every panel.
        private static Vector2 Free()
        {
            return new Vector2(Screen.width * 0.42f, Screen.height * 0.62f);
        }

        // From the panel's own coordinates to the screen's, where the Input System counts from the bottom.
        private Vector2 Middle(VisualElement element)
        {
            var panel = _hud.panel.visualTree.layout.size;
            var center = element.worldBound.center;
            return new Vector2(center.x * Screen.width / panel.x, Screen.height * (1 - center.y / panel.y));
        }

        private IEnumerator Wheel(Vector2 position, float notches)
        {
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position });
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position, scroll = new Vector2(0, 120 * notches) });
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position });
            yield return null;
        }

        private IEnumerator Pinch(Vector2 center, float from, float to, int steps)
        {
            var half = new Vector2(Screen.height, 0);
            Touch(5, center - half * from, TouchPhase.Began);
            Touch(6, center + half * from, TouchPhase.Began);
            yield return null;
            for (var step = 1; step <= steps; step++)
            {
                var spread = math.lerp(from, to, (float)step / steps);
                Touch(5, center - half * spread, TouchPhase.Moved);
                Touch(6, center + half * spread, TouchPhase.Moved);
                yield return null;
            }
            Touch(5, center - half * to, TouchPhase.Ended);
            Touch(6, center + half * to, TouchPhase.Ended);
            yield return null;
        }

        private IEnumerator Tap(int finger, Vector2 position)
        {
            Touch(finger, position, TouchPhase.Began);
            yield return null;
            Touch(finger, position, TouchPhase.Ended);
            yield return null;
        }

        private void Touch(int finger, Vector2 position, TouchPhase phase)
        {
            InputSystem.QueueStateEvent(_screen, new TouchState { touchId = finger, phase = phase, position = position });
        }

        private IEnumerator Settled()
        {
            var last = float.NaN;
            var deadline = Time.realtimeSinceStartup + 10;
            while (!last.Equals(Distance))
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "The view kept moving");
                last = Distance;
                yield return null;
                yield return null;
            }
        }

        // Every rendered part of the ship except its flames lies inside the view and beyond the near plane, and the
        // ship fills a good share of it.
        internal static void AssertShipFits(Camera camera, Entity ship, float share)
        {
            var low = new Vector2(float.MaxValue, float.MaxValue);
            var high = new Vector2(float.MinValue, float.MinValue);
            foreach (var corner in Corners(ship))
            {
                var view = camera.WorldToViewportPoint(corner);
                Assert.Greater(view.z, camera.nearClipPlane, "Part of the ship is behind the near plane");
                low = Vector2.Min(low, view);
                high = Vector2.Max(high, view);
            }
            Assert.GreaterOrEqual(low.x, 0, $"Cut off on the left: {low} to {high}");
            Assert.GreaterOrEqual(low.y, 0, $"Cut off below: {low} to {high}");
            Assert.LessOrEqual(high.x, 1, $"Cut off on the right: {low} to {high}");
            Assert.LessOrEqual(high.y, 1, $"Cut off above: {low} to {high}");
            Assert.Greater(math.max(high.x - low.x, high.y - low.y), share, $"The ship does not fill the view: {low} to {high}");
        }

        private static List<Vector3> Corners(Entity ship)
        {
            var flames = new HashSet<Entity>();
            if (Manager.HasBuffer<ExhaustPlume>(ship))
            {
                foreach (var plume in Manager.GetBuffer<ExhaustPlume>(ship, true))
                {
                    flames.Add(plume.Flame);
                }
            }
            var corners = new List<Vector3>();
            var open = new Stack<Entity>();
            open.Push(ship);
            while (open.Count > 0)
            {
                var entity = open.Pop();
                if (flames.Contains(entity))
                {
                    continue;
                }
                if (Manager.HasComponent<RenderBounds>(entity) && !Manager.HasComponent<Disabled>(entity))
                {
                    var box = Manager.GetComponentData<RenderBounds>(entity).Value;
                    Matrix4x4 world = Manager.GetComponentData<LocalToWorld>(entity).Value;
                    for (var i = 0; i < 8; i++)
                    {
                        var sign = new float3(i & 1, (i >> 1) & 1, (i >> 2) & 1) * 2 - 1;
                        corners.Add(world.MultiplyPoint3x4(box.Center + sign * box.Extents));
                    }
                }
                if (Manager.HasBuffer<Child>(entity))
                {
                    foreach (var child in Manager.GetBuffer<Child>(entity, true))
                    {
                        open.Push(child.Value);
                    }
                }
            }
            Assert.Greater(corners.Count, 0, "The ship has nothing to show");
            return corners;
        }

        // The whole of the ship's orbit, and the planet it circles, from the farthest view.
        internal static void AssertOrbitInView(Camera camera, Entity ship)
        {
            var orbit = Manager.GetComponentData<Orbiter>(ship);
            var position = (float3)Manager.GetComponentData<LocalToWorld>(ship).Position;
            var center = position - orbit.CalculateCurrentEllipticalPosition(default);
            for (var i = 0; i < 64; i++)
            {
                var angle = 2 * math.PI * i / 64;
                var point = center + (float)orbit.Radius * new float3(math.cos(angle), 0, math.sin(angle));
                var view = camera.WorldToViewportPoint(point);
                Assert.That(view.x, Is.InRange(0f, 1f), $"Orbit leaves the view at {angle:F2}: {view}");
                Assert.That(view.y, Is.InRange(0f, 1f), $"Orbit leaves the view at {angle:F2}: {view}");
            }
        }
    }
}
