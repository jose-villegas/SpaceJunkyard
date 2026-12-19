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

        public GarbagePatchesSpawnerConfiguration(int spawnLimit, Vector2 spawnRate, Vector2Int spawnCount,
            int initialCount = 0)
        {
            InitialCount = initialCount;
            SpawnLimit = spawnLimit;
            SpawnRate = new float2(spawnRate.x, spawnRate.y);
            _spawnCount = new int2(spawnCount.x, spawnCount.y);
        }
    }
}
