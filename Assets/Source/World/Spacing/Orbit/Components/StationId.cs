using System;
using Unity.Collections;
using Unity.Entities;

namespace SpaceJunkyard.World.Spacing
{
    // Names a station and its pocket the same way in every flight, unlike their entities.
    internal struct StationId : IComponentData, IEquatable<StationId>
    {
        public FixedString32Bytes Body;
        public int Ring;
        public int Slot;

        public readonly bool Equals(StationId other)
        {
            return Slot == other.Slot && Ring == other.Ring && Body == other.Body;
        }

        // Such as Earth/0/16.
        public override readonly string ToString()
        {
            return $"{Body}/{Ring}/{Slot}";
        }
    }
}
