using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Tools.Camera;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace SpaceJunkyard.Tests
{
    public class SpaceJunkyardTests
    {
        [Test]
        public void MobileRotation_OnlyAllowsBothLandscapeOrientations()
        {
            Assert.AreEqual(UnityEditor.UIOrientation.AutoRotation, UnityEditor.PlayerSettings.defaultInterfaceOrientation);
            Assert.IsTrue(UnityEditor.PlayerSettings.allowedAutorotateToLandscapeLeft);
            Assert.IsTrue(UnityEditor.PlayerSettings.allowedAutorotateToLandscapeRight);
            Assert.IsFalse(UnityEditor.PlayerSettings.allowedAutorotateToPortrait);
            Assert.IsFalse(UnityEditor.PlayerSettings.allowedAutorotateToPortraitUpsideDown);
        }

        [UnityTest]
        public IEnumerator MobileProjection_PinchAndDragUseSmallAtlas()
        {
            yield return new EnterPlayMode();
            var previous = QualitySettings.GetQualityLevel();
            var screen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                var mobile = System.Array.IndexOf(QualitySettings.names, "Mobile");
                Assert.GreaterOrEqual(mobile, 0);
                QualitySettings.SetQualityLevel(mobile);
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/ClayProjection.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return WithInput(CheckTouch);
            }
            finally
            {
                InputSystem.RemoveDevice(screen);
                QualitySettings.SetQualityLevel(previous);
            }
        }

        [UnityTest]
        public IEnumerator ClayStudy_SpaceTwice_ReassemblesShip()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/ClayStudy.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return WithInput(CheckStudy);
        }

        [UnityTest]
        public IEnumerator ClayWorkshop_RebuildsOneSurfaceAtNewContact()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/ClayWorkshop.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return WithInput(CheckWorkshop);
        }

        [UnityTest]
        public IEnumerator ClayProjection_ZoomsAndRebakesAfterEdit()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/ClayProjection.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return WithInput(CheckProjection);
        }

        [UnityTest]
        public IEnumerator SampleSceneOrbitsAndSpawnsDebris()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SampleScene.unity");

            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            var manager = world.EntityManager;
            using var patches = manager.CreateEntityQuery(typeof(GarbagePatch), typeof(Orbiter),
                typeof(GarbageInstanceEntry));
            var tracker = world.GetExistingSystemManaged<CameraTrackerSystem>();
            var deadline = Time.realtimeSinceStartup + 60;
            while (patches.IsEmpty || tracker.TrackedEntity == Entity.Null)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for WorldSubScene and camera target");
                yield return null;
            }

            Assert.AreEqual(42, patches.CalculateEntityCount());
            var target = tracker.TrackedEntity;
            var start = manager.GetComponentData<LocalToWorld>(target).Position;
            // Earth's longest spawn interval is 20 seconds.
            Time.timeScale = 10;
            var end = world.Time.ElapsedTime + 21;
            while (world.Time.ElapsedTime < end)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for ECS simulation time");
                yield return null;
            }
            Time.timeScale = 1;

            var position = manager.GetComponentData<LocalToWorld>(target).Position;
            Assert.IsTrue(math.all(math.isfinite(position)));
            Assert.Greater(math.distance(position, start), 0);
            using var entities = patches.ToEntityArray(Allocator.Temp);
            var reserved = new bool[entities.Length];
            var active = 0;
            var debris = 0;
            foreach (var entity in entities)
            {
                var patch = manager.GetComponentData<GarbagePatch>(entity);
                var instances = manager.GetBuffer<GarbageInstanceEntry>(entity, true);
                if (!patch.IsActive)
                {
                    Assert.AreEqual(0, instances.Length);
                    continue;
                }

                active++;
                var width = patch.PatchedOrbitConfiguration.PerPatchOccupation;
                Assert.AreEqual(5, width);
                for (var i = patch.PatchIndex; i < patch.PatchIndex + width; i++)
                {
                    Assert.IsFalse(reserved[i], $"Overlapping patches at slot {i}");
                    reserved[i] = true;
                }
                var timer = manager.GetComponentData<GarbageSpawnControl>(entity);
                Assert.That(instances.Length, Is.InRange(1, patch.SpawnConfiguration.SpawnLimit),
                    $"Patch {patch.PatchIndex} at {world.Time.ElapsedTime}, next spawn {timer.NextSpawnTime}, " +
                    $"interval {timer.Interval}, count range {patch.SpawnConfiguration.SpawnCountValues}");
                foreach (var instance in instances)
                {
                    Assert.AreEqual(entity, manager.GetComponentData<Parent>(instance.Entity).Value);
                    debris++;
                }
            }
            foreach (var entity in entities)
            {
                var patch = manager.GetComponentData<GarbagePatch>(entity);
                Assert.AreEqual(reserved[patch.PatchIndex], patch.IsOccupied);
            }
            Assert.That(active, Is.InRange(1, 8));
            Debug.Log($"SampleScene: {active} active patches, {debris} debris entities.");
        }

        [UnityTearDown]
        public IEnumerator ExitSimulation()
        {
            if (Application.isPlaying)
            {
                Time.timeScale = 1;
                yield return new ExitPlayMode();
            }
        }

        private static IEnumerator WithInput(System.Func<Keyboard, Mouse, IEnumerator> check)
        {
            // Batch mode has no focused Game view to receive simulated keyboard and mouse events.
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var routing = settings.editorInputBehaviorInPlayMode;
            Keyboard keyboard = null;
            Mouse mouse = null;
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return check(keyboard, mouse);
            }
            finally
            {
                if (mouse != null)
                {
                    InputSystem.RemoveDevice(mouse);
                }
                if (keyboard != null)
                {
                    InputSystem.RemoveDevice(keyboard);
                }
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = routing;
            }
        }

        private static IEnumerator CheckStudy(Keyboard keyboard, Mouse mouse)
        {
            var ship = GameObject.Find("Mochi").transform;
            var cabin = ship.Find("Flight deck");
            var engine = ship.Find("Port motor");
            var exhaust = ship.Find("Exhaust").gameObject;
            var material = cabin.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreEqual("SpaceJunkyard/Pressed Clay", material.shader.name);
            Assert.IsTrue(material.shader.isSupported);
            Assert.IsNotNull(material.GetTexture("_Impressions"));
            yield return CheckTurntable(ship, keyboard, mouse);
            yield return PressKey(keyboard, Key.Space, () => cabin.localPosition.magnitude > 1.8f);
            Assert.Greater(engine.localPosition.magnitude, 1);
            Assert.IsFalse(exhaust.activeSelf);
            yield return PressKey(keyboard, Key.Space, () => cabin.localPosition.Equals(Vector3.zero));
            Assert.AreEqual(Vector3.zero, engine.localPosition);
            Assert.IsTrue(exhaust.activeSelf);
        }

        private static IEnumerator CheckWorkshop(Keyboard keyboard, Mouse mouse)
        {
            var mesh = GameObject.Find("SDF shell").GetComponent<MeshFilter>().sharedMesh;
            yield return AwaitChange(() => mesh.vertexCount > 0);
            Assert.AreEqual(1, CountSurfaces(mesh));
            var start = new Vector3(0.55f, -0.13f, -1.84f);
            var away = new Vector3(-0.5f, -0.13f, -2.6f);
            yield return Drag(mouse, start, away);
            yield return AwaitChange(() => mesh.bounds.min.z < -3.1f);
            Assert.AreEqual(2, CountSurfaces(mesh));

            // Leave a small gap. Only the smooth union can bridge it at this new location.
            yield return Drag(mouse, away, new Vector3(-0.75f, -0.13f, -2.04f));
            yield return AwaitChange(() => mesh.bounds.min.z > -2.8f);
            Assert.AreEqual(1, CountSurfaces(mesh));
            var smoothCount = mesh.vertexCount;
            yield return PressKey(keyboard, Key.Space, () => mesh.vertexCount != smoothCount);
            Assert.AreEqual(2, CountSurfaces(mesh));

            var tank = new MouseState { position = Camera.main.WorldToScreenPoint(Vector3.right * 2.7f) };
            InputSystem.QueueStateEvent(mouse, tank);
            yield return PressKey(keyboard, Key.Digit2, () => mesh.bounds.max.x > 3.4f);
            Assert.AreEqual(2, CountSurfaces(mesh));
            InputSystem.QueueStateEvent(mouse, tank.WithButton(MouseButton.Right));
            yield return null;
            InputSystem.QueueStateEvent(mouse, tank.WithButton(MouseButton.Right, false));
            yield return AwaitChange(() => mesh.bounds.max.x < 2.1f);
            Assert.AreEqual(2, CountSurfaces(mesh));
        }

        private static IEnumerator CheckTouch(Keyboard keyboard, Mouse mouse)
        {
            var camera = Camera.main;
            var material = GameObject.Find("Projected ship").GetComponent<MeshRenderer>().sharedMaterial;
            yield return AwaitChange(() => material.GetFloat("_Fade") == 1);
            Assert.AreEqual(864, material.GetTexture("_PaintAtlas").width);
            Assert.AreEqual(25.98f, camera.orthographicSize, 0.01f);
            var root = camera.GetComponent<UIDocument>().rootVisualElement;
            Assert.AreEqual(6, root.Q("touch-controls").childCount);
            var screen = Touchscreen.current;
            var center = new Vector2(camera.pixelWidth, camera.pixelHeight) * 0.5f;
            var step = Vector2.right * camera.pixelWidth * 0.05f;
            Touch(screen, 1, TouchPhase.Began, center - step);
            Touch(screen, 2, TouchPhase.Began, center + step);
            yield return null;
            Touch(screen, 1, TouchPhase.Moved, center - step * 6);
            Touch(screen, 2, TouchPhase.Moved, center + step * 6);
            yield return AwaitChange(() => camera.orthographicSize < 5);
            Touch(screen, 1, TouchPhase.Ended, center - step * 6);
            yield return null;
            Touch(screen, 2, TouchPhase.Ended, center + step * 6);
            yield return null;
            var start = camera.WorldToScreenPoint(new Vector3(0.55f, -0.13f, 1.84f));
            var end = camera.WorldToScreenPoint(new Vector3(-1, -0.13f, 1.84f));
            Touch(screen, 3, TouchPhase.Began, start);
            yield return null;
            Touch(screen, 3, TouchPhase.Moved, end);
            yield return null;
            Touch(screen, 3, TouchPhase.Ended, end);
            yield return null;
            Assert.AreEqual(-1, material.GetVectorArray("_Pieces")[0].x, 0.05f);
        }

        private static void Touch(Touchscreen screen, int id, TouchPhase phase, Vector2 position)
        {
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = position });
        }

        private static IEnumerator CheckProjection(Keyboard keyboard, Mouse mouse)
        {
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(1280, 800, 24);
            camera.targetTexture = target;
            try
            {
                var ship = GameObject.Find("Projected ship");
                var material = ship.GetComponent<MeshRenderer>().sharedMaterial;
                Assert.IsTrue(material.shader.isSupported);
                Assert.AreEqual(4, ship.GetComponent<MeshFilter>().sharedMesh.vertexCount);
                yield return AwaitChange(() => material.GetFloat("_Count") == 2);
                Assert.AreEqual(0, material.GetFloat("_Fade"));
                Assert.Greater(RenderPixel(camera, Vector3.zero).r, 0.4f, "Missing direct ship");
                for (var i = 0; i < 7; i++)
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState { scroll = Vector2.down * 120 });
                    yield return null;
                    if (i == 3)
                    {
                        yield return AwaitChange(() => material.GetFloat("_Fade") > 0);
                        Assert.Less(material.GetFloat("_Fade"), 1);
                    }
                }
                yield return AwaitChange(() => material.GetFloat("_Fade") == 1);
                Assert.Greater(RenderPixel(camera, Vector3.zero).r, 0.4f, "Missing angled impostor");
                yield return PressKey(keyboard, Key.G, () => camera.transform.forward.y < -0.99f);
                Assert.AreEqual(25.98f, camera.orthographicSize, 0.01f);
                Assert.AreEqual(1, material.GetFloat("_Fade"));
                var tank = Vector3.right * 2.7f;
                Assert.Less(RenderPixel(camera, tank).r, 0.3f);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = camera.WorldToScreenPoint(tank) });
                yield return PressKey(keyboard, Key.Digit2, () => material.GetFloat("_Count") == 3);
                Assert.AreEqual(0, material.GetFloat("_Fade"), "Stale atlas visible after edit");
                yield return AwaitChange(() => material.GetFloat("_Fade") == 1);
                Assert.Greater(RenderPixel(camera, tank).r, 0.5f, "Missing tank in rebaked overhead view");
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private static Color RenderPixel(Camera camera, Vector3 point)
        {
            // Read the final frame: a valid bake can still fail to display on the quad.
            var screen = camera.WorldToScreenPoint(point);
            var previous = RenderTexture.active;
            var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            try
            {
                camera.Render();
                RenderTexture.active = camera.targetTexture;
                pixel.ReadPixels(new Rect(Mathf.Floor(screen.x), Mathf.Floor(screen.y), 1, 1), 0, 0);
                return pixel.GetPixel(0, 0);
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(pixel);
            }
        }

        private static IEnumerator Drag(Mouse mouse, Vector3 start, Vector3 end)
        {
            var camera = Camera.main;
            var state = new MouseState { position = camera.WorldToScreenPoint(start) };
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
            yield return null;
            state.position = camera.WorldToScreenPoint(end);
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
            yield return null;
        }

        private static int CountSurfaces(Mesh mesh)
        {
            // Count connected components from triangle indices, independent of renderer count.
            var roots = new int[mesh.vertexCount];
            for (var i = 0; i < roots.Length; i++)
            {
                roots[i] = i;
            }

            var indices = mesh.triangles;
            for (var i = 0; i < indices.Length; i += 3)
            {
                var root = Root(roots, indices[i]);
                roots[Root(roots, indices[i + 1])] = root;
                roots[Root(roots, indices[i + 2])] = root;
            }
            var count = 0;
            for (var i = 0; i < roots.Length; i++)
            {
                if (roots[i] == i)
                {
                    count++;
                }
            }
            return count;
        }

        private static int Root(int[] roots, int index)
        {
            while (roots[index] != index)
            {
                roots[index] = roots[roots[index]];
                index = roots[index];
            }
            return index;
        }

        private static IEnumerator CheckTurntable(Transform ship, Keyboard keyboard, Mouse mouse)
        {
            yield return null;
            var camera = Camera.main;
            var size = camera.orthographicSize;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.RightArrow));
            InputSystem.QueueStateEvent(mouse, new MouseState { scroll = Vector2.up * 120 });
            yield return null;
            yield return null;
            Assert.AreNotEqual(Quaternion.identity, ship.localRotation);
            Assert.Less(camera.orthographicSize, size);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
            yield return null;
            yield return null;
            Assert.AreEqual(Quaternion.identity, ship.localRotation);
            Assert.AreEqual(size, camera.orthographicSize);
        }

        private static IEnumerator PressKey(Keyboard keyboard, Key key, System.Func<bool> done)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return AwaitChange(done);
        }

        private static IEnumerator AwaitChange(System.Func<bool> done)
        {
            var deadline = Time.realtimeSinceStartup + 15;
            while (!done())
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "Clay preview stalled");
                yield return null;
            }
        }
    }
}
