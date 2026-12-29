#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using Shared.Persistence;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpaceJunkyard.Crowd
{
    [Serializable]
    internal struct CrowdSpec : IComponentData
    {
        private const int Slots = 180;
        public int Ships, Stations, Pieces, Seed, View;
        public bool Heavy;

        internal readonly PatchedOrbitAreaConfigurationEntry Ring(PatchedOrbitAreaConfigurationEntry ring) =>
            new(ring.Container, ring.OrbitableAreaType, Slots, ring.CenterHeight, 5, Stations);

        internal readonly GarbagePatch Pocket(GarbagePatch patch, ref GarbageSpawnControl control)
        {
            var slot = patch.PatchIndex;
            var ordinal = (slot * Stations + Slots - 1) / Slots;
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void ReadStartup()
        {
            _run = Application.isEditor ? null : Read();
            if (_run.HasValue)
            {
                IsolateStores();
                SceneManager.sceneLoaded += SceneLoaded;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void SkipLauncher()
        {
            if (_run.HasValue && SceneManager.GetActiveScene() is { name: not "SampleScene" } first)
            {
                foreach (var root in first.GetRootGameObjects())
                {
                    root.SetActive(false);
                }
            }
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "Shipyard" && UnityEngine.Object.FindFirstObjectByType<Shipyard>() is { } yard)
            {
                yard.DraftPath = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"), "draft.json");
            }
            if (_run is { } run)
            {
                _run = null;
                Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager.CreateSingleton(run);
                GameStore.Catalog = Resources.Load<ShipCatalog>("Modules");
                if (scene.name != "SampleScene")
                {
                    SceneManager.LoadSceneAsync("SampleScene");
                }
            }
        }

        internal static void IsolateStores()
        {
            Preferences.Store = new SessionPreferences();
            GameStore.Use(new MemoryBackend());
        }

        internal static void Frame(int view, float radius, Vector3 focus)
        {
            var look = UnityEngine.Object.FindFirstObjectByType<SalvageHud>().Look;
            var camera = Camera.main;
            var distance = view switch
            {
                0 => Mathf.Max(8, FlightView.Near(radius, camera.fieldOfView, camera.aspect)),
                1 => look.Usual,
                _ => 96 / Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2) / Mathf.Min(1, camera.aspect)
            };
            look.Frame(distance, view == 2 ? 90 : 60, view == 2 ? focus : Vector3.zero);
        }

        private static CrowdSpec? Read()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var intent = activity.Call<AndroidJavaObject>("getIntent");
            var json = intent.Call<string>("getStringExtra", Argument);
#else
            var prefix = $"--{Argument}=";
            var json = Array.Find(Environment.GetCommandLineArgs(), arg => arg.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
#endif
            var parsed = json == null ? (CrowdSpec?)null : JsonUtility.FromJson<CrowdSpec>(json);
            if (parsed is { } run && (run.Ships is < 1 or > 200 || run.Stations is < 1 or > 36 ||
                run.Pieces is < 1 or > 5000 || run.View is < 0 or > 2))
            {
                throw new ArgumentException($"Invalid {Argument}: {json}");
            }
            return parsed;
        }

        private sealed class SessionPreferences : IPreferences
        {
            public bool Has(string key) => false;
            public int GetInt(string key, int fallback) => fallback;
            public float GetFloat(string key, float fallback) => fallback;
            public string GetString(string key, string fallback) => fallback;
            public void SetInt(string key, int value) { }
            public void SetFloat(string key, float value) { }
            public void SetString(string key, string value) { }
            public void Delete(string key) { }
            public void Save() { }
        }
    }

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
            var run = SystemAPI.GetSingleton<CrowdSpec>();
            var entries = SystemAPI.GetSingletonBuffer<PatchedOrbitAreaConfigurationEntry>();
            for (var i = 0; i < entries.Length; i++)
            {
                entries[i] = run.Ring(entries[i]);
            }
        }
    }
}
#endif
