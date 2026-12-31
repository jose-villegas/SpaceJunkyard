using System;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.World.Astronomical
{
    /// <summary>
    /// Used to identify objects with mass in space
    /// </summary>
    [Serializable]
    public struct AstronomicalBody : IComponentData
    {
        [SerializeField] private readonly FixedString32Bytes _name;

        public readonly FixedString32Bytes Name => _name;

        public float Mass { get; }

        public AstronomicalBody(FixedString32Bytes name, float mass)
        {
            _name = name;
            Mass = mass;
        }
    }
}

