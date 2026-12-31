using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.World.Garbage.Spawning
{
    /// <summary>
    /// Describes the garbage spawning behaviour for this entity
    /// </summary>
    public struct GarbagePatchesSpawnerConfiguration : IComponentData
    {
        public const float DefaultDriftSeconds = 6;
        public const float DefaultReleaseSpacing = 0.55f;
        private readonly int2 _spawnCount;

        /// <summary>
        /// Determines the maximum amount of garbage instances
        /// </summary>
        /// <value></value>
        public int SpawnLimit { get; }

        /// <summary>
        /// Controls the frequency in which garbage is generated
        /// </summary>
        /// <value></value>
        public float2 SpawnRate { get; }

        public readonly int2 SpawnCountValues => _spawnCount;
        public int InitialCount { get; }
        public float DriftSeconds { get; }
        public float ReleaseSpacing { get; }

        public GarbagePatchesSpawnerConfiguration(int spawnLimit, Vector2 spawnRate, Vector2Int spawnCount,
            int initialCount = 0, float driftSeconds = DefaultDriftSeconds, float releaseSpacing = DefaultReleaseSpacing)
        {
            DriftSeconds = math.max(0.1f, driftSeconds);
            ReleaseSpacing = math.max(0, releaseSpacing);
            InitialCount = initialCount;
            SpawnLimit = spawnLimit;
            SpawnRate = new float2(spawnRate.x, spawnRate.y);
            _spawnCount = new int2(spawnCount.x, spawnCount.y);
        }
    }
}
