using System;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.World.Spacing
{
    /// <summary>
    /// Spacing configuration for creation of orbitable patches
    /// </summary>
    [Serializable]
    public struct PatchedOrbitAreaConfigurationEntry : IBufferElementData
    {
        [SerializeField] private OrbitableAreaType _orbitableAreaType;
        
        /// <summary>
        /// Controls the amount of patches to be instanced
        /// </summary>
        [SerializeField] private int _patchCount;
        
        /// <summary>
        /// Controls the orbit height from the center of gravity to create this patched orbit
        /// </summary>
        [SerializeField] private float _centerHeight;
        
        /// <summary>
        /// Controls the occupation of neighbouring patches once this patch is considered "active", useful for spacing between patches
        /// </summary>
        [SerializeField] private int _perPatchOccupation;
        [SerializeField, Min(1)] private int _stationCount;
        private Entity _container;

        public OrbitableAreaType OrbitableAreaType { get => _orbitableAreaType; set => _orbitableAreaType = value; }
        public int PatchCount { get => _patchCount; }
        public float CenterHeight { get => _centerHeight; }
        public Entity Container { get => _container; set => _container = value; }

        public int PerPatchOccupation => _perPatchOccupation;
        public int StationCount => _stationCount;

        public PatchedOrbitAreaConfigurationEntry(Entity container, OrbitableAreaType orbitableAreaType,
            int patchCount, float centerHeight, int patchOccupation, int stationCount = 1)
        {
            _container = container;
            _orbitableAreaType = orbitableAreaType;
            _patchCount = patchCount;
            _centerHeight = centerHeight;
            _perPatchOccupation = patchOccupation;
            _stationCount = stationCount;
        }
    }
}
