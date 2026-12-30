using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // A part in hand and all that hangs on it, which move as one. Always worked out from where they were picked up, so many
    // small steps never add up to an error.
    internal sealed class ShipLoad
    {
        private const float SamePlace = 1e-5f;
        private const float SameTurn = 1e-6f;

        // The part in hand comes first.
        private readonly List<int> _parts = new();
        private readonly List<Pose> _from = new();

        internal int Part => _parts[0];
        internal IReadOnlyList<int> Parts => _parts;
        // Where the part in hand was picked up.
        internal Pose From => _from[0];

        internal ShipLoad(ShipBlueprint blueprint, int part, IEnumerable<int> carried = null)
        {
            _parts.Add(part);
            _parts.AddRange(carried ?? Array.Empty<int>());
            foreach (var index in _parts)
            {
                _from.Add(new Pose(blueprint.Parts[index].Position, blueprint.Parts[index].Rotation));
            }
        }

        // The nearest place to this one where nothing leaves the build area. False if there is none for this turn.
        internal bool TryKeep(float3 position, quaternion rotation, out float3 place)
        {
            var swing = Swing(rotation);
            var (low, high) = (float3.zero, float3.zero);
            foreach (var pose in _from)
            {
                var arm = Arm(pose, swing);
                (low, high) = (math.min(low, arm), math.max(high, arm));
            }
            (low, high) = (-ShipBlueprint.Reach - low, ShipBlueprint.Reach - high);
            place = math.clamp(position, low, high);
            return math.all(low <= high + SamePlace);
        }

        internal void Move(ShipBlueprint blueprint, float3 position, quaternion rotation)
        {
            var swing = Swing(rotation);
            var home = IsSame(position, (float3)From.position) && IsSame(swing, quaternion.identity);
            for (var i = 0; i < _parts.Count; i++)
            {
                var part = blueprint.Parts[_parts[i]];
                if (home)
                {
                    // Exactly, so that a part put back is no edit.
                    (part.Position, part.Rotation) = (_from[i].position, _from[i].rotation);
                    continue;
                }
                part.Position = math.clamp(position + Arm(_from[i], swing), -ShipBlueprint.Reach, ShipBlueprint.Reach);
                part.Rotation = i == 0 ? rotation : math.normalize(math.mul(swing, _from[i].rotation));
            }
        }

        internal static bool IsSame(float3 from, float3 to)
        {
            return math.cmax(math.abs(to - from)) < SamePlace;
        }

        // Either sign is the same turn.
        internal static bool IsSame(quaternion from, quaternion to)
        {
            var sign = math.dot(from.value, to.value) < 0 ? -1 : 1;
            return math.cmax(math.abs(from.value - sign * to.value)) < SameTurn;
        }

        // How far all have turned since they were picked up.
        private quaternion Swing(quaternion rotation)
        {
            return math.normalize(math.mul(rotation, math.inverse(From.rotation)));
        }

        // From the part in hand to another one.
        private float3 Arm(Pose pose, quaternion swing)
        {
            return math.rotate(swing, (float3)(pose.position - From.position));
        }
    }
}
