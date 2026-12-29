#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using Shared.Persistence;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Saves;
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

        internal readonly GarbagePatchesSpawnerConfiguration Pocket(int slot, ref GarbageSpawnControl control)
        {
            var ordinal = (slot * Stations + Slots - 1) / Slots;
            var count = Pieces / Stations + (ordinal < Pieces % Stations ? 1 : 0);
            if (control.NextSpawnTime == 0)
            {
                control.Random = new Unity.Mathematics.Random(math.hash(new int2(Seed, slot)) | 1);
            }
            return new GarbagePatchesSpawnerConfiguration(count, new Vector2(3600, 3600), default, count, 0.1f, 0);
        }
    }

    internal static class CrowdFlight
    {
        private const string Argument = "crowd-flight";
        private static readonly MemoryBackend Memory = new();
        internal static readonly AutoSlot Auto = new(Memory);
        internal static readonly OwnSaves Own = new(Memory);
        internal static readonly IPreferences Settings = new SessionPreferences();
        internal static CrowdSpec? Run { get; set; } = Read();
        internal static bool Active => Run.HasValue;
        internal static string DraftPath(string usual) => Active
            ? Path.Combine(Application.temporaryCachePath, $"Crowd-{Guid.NewGuid():N}", "draft.json") : usual;

        internal static bool Open()
        {
            if (Run is not { } run)
            {
                return false;
            }
            Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager.CreateSingleton(run);
            SceneManager.LoadSceneAsync("SampleScene");
            return true;
        }

        internal static (Vector3, Quaternion, float) Frame(FlightLook look, Camera camera, SalvageHudSystem bridge, Vector3 home)
        {
            var framing = Quaternion.Euler(Run.Value.View == 2 ? 90 : 60, 0, 0);
            var distance = Run.Value.View switch
            {
                0 => Mathf.Max(8, FlightView.Near(bridge.ShipRadius, camera.fieldOfView, camera.aspect)),
                1 => look.Usual,
                _ => 96 / Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2) / Mathf.Min(1, camera.aspect)
            };
            return ((Run.Value.View == 2 ? home : Vector3.zero) - framing * Vector3.forward * distance, framing, distance / look.Usual);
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
            if (json == null)
            {
                return null;
            }
            var run = JsonUtility.FromJson<CrowdSpec>(json);
            if (run.Ships is < 1 or > 200 || run.Stations is < 1 or > 36 ||
                run.Pieces is < 1 or > 5000 || run.View is < 0 or > 2)
            {
                throw new ArgumentException($"Invalid {Argument}: {json}");
            }
            return run;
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
}
#endif
