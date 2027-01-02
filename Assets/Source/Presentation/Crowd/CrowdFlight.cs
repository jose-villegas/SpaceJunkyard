#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using Shared.Persistence;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Menu;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpaceJunkyard.Presentation.Crowd
{
    [Serializable]
    internal struct CrowdSpec : IComponentData
    {
        public int Ships, Stations, Pieces, Seed, View;
        public bool Heavy;

        internal readonly PatchedOrbitAreaConfigurationEntry Ring(PatchedOrbitAreaConfigurationEntry ring) =>
            new(ring.Container, ring.OrbitableAreaType, math.max(ring.PatchCount, ring.PerPatchOccupation * Stations),
                ring.CenterHeight, ring.PerPatchOccupation, Stations);

        internal readonly GarbagePatch Pocket(GarbagePatch patch, ref GarbageSpawnControl control)
        {
            var slot = patch.PatchIndex;
            var slots = patch.PatchedOrbitConfiguration.PatchCount;
            var ordinal = (slot * Stations + slots - 1) / slots;
            var count = Pieces / Stations + (ordinal < Pieces % Stations ? 1 : 0);
            control.Random = new Unity.Mathematics.Random(math.hash(new int2(Seed, slot)) | 1);
            var spawn = new GarbagePatchesSpawnerConfiguration(count, new Vector2(3600, 3600), default, count, 0.1f, 0);
            return new GarbagePatch(patch.Body, spawn, patch.PatchedOrbitConfiguration, patch.PatchSize, slot)
                { IsActive = patch.IsActive, IsOccupied = patch.IsOccupied };
        }
    }

    internal static class CrowdFlight
    {
        private const string Argument = "crowd-flight";
        private static CrowdSpec? _run;
        private static bool _requested;
#if UNITY_EDITOR
        internal static string EditorStartupArgument { get; set; }
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void ReadStartup()
        {
            _run = null;
            _requested = false;
            SceneManager.sceneLoaded -= SceneLoaded;
#if UNITY_EDITOR
            if (EditorStartupArgument != null)
            {
                Request(() => EditorStartupArgument);
            }
#elif UNITY_ANDROID
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var intent = activity.Call<AndroidJavaObject>("getIntent");
            if (intent.Call<bool>("hasExtra", Argument))
            {
                Request(() => intent.Call<string>("getStringExtra", Argument));
            }
#else
            var prefix = $"--{Argument}=";
            var argument = Array.Find(Environment.GetCommandLineArgs(), arg =>
                arg == $"--{Argument}" || arg.StartsWith(prefix, StringComparison.Ordinal));
            if (argument != null)
            {
                Request(() => argument.Length < prefix.Length ? null : argument[prefix.Length..]);
            }
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void SkipFirstScene()
        {
            if (_requested && SceneManager.GetActiveScene() is { } first && (!_run.HasValue || first.name != SceneNames.SampleScene))
            {
                foreach (var root in first.GetRootGameObjects())
                {
                    root.SetActive(false);
                }
            }
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == SceneNames.Shipyard && UnityEngine.Object.FindFirstObjectByType<Shipyard>() is { } yard)
            {
                yard.DraftPath = Path.Combine(Application.temporaryCachePath, $"{Guid.NewGuid():N}", Path.GetFileName(yard.DraftPath));
            }
            if (!_requested)
            {
                return;
            }
            _requested = false;
            if (_run is not { } run)
            {
                Application.Quit(2);
                return;
            }
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            HoldClock(world.EntityManager);
            world.EntityManager.CreateSingleton(run);
            var simulation = world.GetExistingSystemManaged<SimulationSystemGroup>();
            simulation.AddSystemToUpdateList(world.GetOrCreateSystemManaged<CrowdRing>());
            simulation.AddSystemToUpdateList(world.GetOrCreateSystemManaged<CrowdSpawn>());
            simulation.SortSystems();
            GameStore.Catalog = Resources.Load<ShipCatalog>("Modules");
            if (scene.name != SceneNames.SampleScene)
            {
                SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            }
        }

        internal static void HoldClock(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(GameDynamics));
            query.GetSingletonRW<GameDynamics>().ValueRW.Paused = true;
        }

        internal static void Finish(EntityManager manager)
        {
            var clock = GameWorld.Get<GameDynamics>(manager);
            clock.Paused = false;
            GameWorld.Set(manager, clock);
            if (GameWorld.Has<CrowdSpec>(manager))
            {
                manager.DestroyEntity(GameWorld.Find<CrowdSpec>(manager));
            }
        }

        internal static void IsolateStores()
        {
            Preferences.Store = new SessionPreferences();
            GameStore.Use(new MemoryBackend());
        }

        internal static void Frame(Camera camera, int view, float radius, Vector3 focus)
        {
            var look = UnityEngine.Object.FindFirstObjectByType<SalvageHud>().Look;
            var distance = view switch
            {
                0 => Mathf.Max(8, FlightView.Near(radius, camera.fieldOfView, camera.aspect)),
                1 => look.Usual,
                _ => 96 / Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2) / Mathf.Min(1, camera.aspect)
            };
            look.Frame(distance, view == 2 ? 90 : 60, view == 2 ? focus : Vector3.zero);
        }

        private static void Request(Func<string> read)
        {
            _requested = true;
            GameOpening.SkipStudio();
            IsolateStores();
            SceneManager.sceneLoaded += SceneLoaded;
            try
            {
                var json = read();
                var run = string.IsNullOrWhiteSpace(json) ? default : JsonUtility.FromJson<CrowdSpec>(json);
                if (run.Ships is < 1 or > 200 || run.Stations is < 1 or > 36 ||
                    run.Pieces is < 1 or > 5000 || run.View is < 0 or > 2)
                {
                    throw new ArgumentException("Expected Ships 1–200, Stations 1–36, Pieces 1–5000 and View 0–2.");
                }
                _run = run;
            }
            catch (Exception problem)
            {
                Debug.LogError($"SJ_CROWD_ERROR Invalid {Argument}: {problem.Message}");
            }
        }

        private sealed class SessionPreferences : IPreferences
        {
            public bool Has(string key) => false;
            public int GetInt(string key, int fallback) => key.StartsWith("SpaceJunkyard.Panel.Fleet.", StringComparison.Ordinal)
                ? (int)PanelSize.Icon : fallback;
            public float GetFloat(string key, float fallback) => fallback;
            public string GetString(string key, string fallback) => fallback;
            public void SetInt(string key, int value) { }
            public void SetFloat(string key, float value) { }
            public void SetString(string key, string value) { }
            public void Delete(string key) { }
            public void Save() { }
        }
    }

    [DisableAutoCreation]
    [UpdateBefore(typeof(OrbitalPatchInstancingSystem))]
    internal partial class CrowdRing : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<CrowdSpec>();
            RequireForUpdate<PatchedOrbitAreaConfigurationEntry>();
        }

        protected override void OnUpdate()
        {
            Enabled = false;
            try
            {
                var run = SystemAPI.GetSingleton<CrowdSpec>();
                var entries = SystemAPI.GetSingletonBuffer<PatchedOrbitAreaConfigurationEntry>();
                for (var i = 0; i < entries.Length; i++)
                {
                    entries[i] = run.Ring(entries[i]);
                }
            }
            catch (Exception problem)
            {
                Debug.LogError($"SJ_CROWD_ERROR Ring setup failed: {problem.Message}");
                CrowdFlight.Finish(EntityManager);
            }
        }
    }
}
#endif
