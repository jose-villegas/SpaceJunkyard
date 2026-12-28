using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // How a part meets its neighbours. A seam is soft only if both sides are. The numbers are in player saves.
    internal enum ClayJoin
    {
        Soft = 0,
        Hard = 1
    }

    // Positions and rotations are relative to the command hull.
    [Serializable]
    internal sealed class ShipPart
    {
        public string Id;
        // A pose missing from a damaged save must not pass for the origin.
        public Vector3 Position = Vector3.positiveInfinity;
        public Quaternion Rotation;
        public ClayJoin Join;
        // The copies of one part share a number and are edited together, in the order they stand around the ship. 0 is alone.
        public int Group;
        // Once a copy is removed its place stays free: how many places the ring has, and which one this part has. Both are 0
        // before that.
        public int Ring;
        public int Slot;

        internal ShipPart Copy()
        {
            return new ShipPart { Id = Id, Position = Position, Rotation = Rotation, Join = Join, Group = Group, Ring = Ring, Slot = Slot };
        }

        // A part of its own from now on.
        internal void Free()
        {
            Group = Ring = Slot = 0;
        }

        // The same kind of part in the very same place.
        internal bool StandsLike(ShipPart other)
        {
            return Id == other.Id && Position.Equals(other.Position) && Rotation.Equals(other.Rotation);
        }

        internal bool Placed(bool root)
        {
            float3 position = Position;
            var rotation = ((quaternion)Rotation).value;
            // Negated comparisons also reject NaN.
            if (!math.all(math.abs(position) <= ShipBlueprint.Reach) || !(math.abs(math.lengthsq(rotation) - 1) < 0.001f))
            {
                return false;
            }
            return !root || (math.all(position == 0) && math.abs(rotation.w) > 0.99999f);
        }
    }

    // The saved design. Price, clay and flight capabilities are always derived, never stored.
    [Serializable]
    internal sealed class ShipBlueprint
    {
        // Raise it with every new join or higher limit too, or older builds call such a ship damaged instead of newer.
        // Version 1 had one join for the whole ship. Builds from then refuse this version rather than flatten it.
        internal const int CurrentVersion = 2;
        // The command hull and 127 more, the most that the clay lists and the ship check hold: 127 pieces of 32 bytes fill
        // a FixedList4096Bytes.
        internal const int MaxParts = 128;
        // Places in a ring of copies.
        internal const int MaxRing = 32;
        internal const float SoftBlend = 0.48f;
        internal const float MaxBlend = 0.5f;
        // How far a part may be from the hull: in length, height and width.
        internal static readonly float3 Reach = new(5.6f, 2, 5.5f);

        public int Version;
        public string Name;
        // How far soft neighbours flow together. Saves from before this field keep the soft joins.
        public float Blend = SoftBlend;
        // What new parts start with.
        public ClayJoin Join;
        public List<ShipPart> Parts = new();

        // The part and its copies, as places in the list and in its order.
        internal List<int> Copies(int index)
        {
            var part = Parts[index];
            if (part.Group == 0)
            {
                return new List<int> { index };
            }
            var copies = new List<int>();
            for (var i = 0; i < Parts.Count; i++)
            {
                if (Parts[i].Group == part.Group && Parts[i].Id == part.Id)
                {
                    copies.Add(i);
                }
            }
            return copies;
        }

        // Which of the places in their ring these copies have. They have all of them if none was removed, or if a damaged save makes
        // no sense.
        internal int[] Slots(IReadOnlyList<int> copies, out int ring)
        {
            var slots = new int[copies.Count];
            ring = Parts[copies[0]].Ring;
            var known = ring > copies.Count && ring <= MaxRing;
            for (var i = 0; i < slots.Length; i++)
            {
                var part = Parts[copies[i]];
                slots[i] = part.Slot;
                known &= part.Ring == ring && part.Slot < ring && part.Slot > (i > 0 ? slots[i - 1] : -1);
            }
            for (var i = 0; i < slots.Length && !known; i++)
            {
                slots[i] = i;
            }
            ring = known ? ring : slots.Length;
            return slots;
        }

        internal bool HasGap(int index)
        {
            var copies = Copies(index);
            Slots(copies, out var ring);
            return ring > copies.Count;
        }

        // Expects a blueprint straight from a file. In version 1 a blend of zero made every join hard.
        internal void Upgrade(ShipCatalog catalog)
        {
            var old = Version == 1;
            if (old)
            {
                Version = CurrentVersion;
                Join = Blend == 0 ? ClayJoin.Hard : ClayJoin.Soft;
                Blend = Blend == 0 ? SoftBlend : Blend;
            }
            foreach (var part in Parts)
            {
                part.Join = old ? Join : part.Join;
                if (part.Join == ClayJoin.Hard && catalog.TryFind(part.Id, out var module) && !module.HasJoin)
                {
                    // Nobody could see it or change it back, but it would count as a change to the ship.
                    part.Join = ClayJoin.Soft;
                }
            }
        }

        internal bool TryDerive(ShipCatalog catalog, out ShipSpecs specs, out string error)
        {
            specs = new ShipSpecs { Weight = catalog.Weight, IgnitionEnergy = catalog.IgnitionEnergy };
            error = CheckHeader();
            var roots = 0;
            for (var i = 0; error == null && i < Parts.Count; i++)
            {
                error = CheckPart(catalog, Parts[i], out var module);
                specs.Add(module);
                roots += module.Root ? 1 : 0;
            }
            if (error == null && roots != 1)
            {
                error = $"Expected one command hull, found {roots}.";
            }
            if (error != null)
            {
                specs = default;
            }
            return error == null;
        }

        private static string CheckPart(ShipCatalog catalog, ShipPart part, out ShipModule module)
        {
            module = default;
            if (part == null || !catalog.TryFind(part.Id, out module))
            {
                return $"Unknown module '{part?.Id}'.";
            }
            if (!IsKnown(part.Join))
            {
                return $"Invalid join {part.Join} for '{part.Id}'.";
            }
            return part.Placed(module.Root) ? null : $"Invalid position or rotation for '{part.Id}'.";
        }

        private string CheckHeader()
        {
            if (Version != CurrentVersion)
            {
                return $"Unsupported blueprint version {Version}.";
            }
            // The flight HUD reads the name from a fixed string. Reject what it would cut short.
            if (string.IsNullOrWhiteSpace(Name) ||
                Encoding.UTF8.GetByteCount(Name) > FixedString64Bytes.UTF8MaxLengthInBytes)
            {
                return "The ship name is empty or too long.";
            }
            // The negated comparison also rejects NaN.
            if (!(Blend > 0 && Blend <= MaxBlend))
            {
                return $"Invalid blend {Blend}.";
            }
            if (!IsKnown(Join))
            {
                return $"Invalid join {Join} for new parts.";
            }
            return Parts == null || Parts.Count > MaxParts ? $"A ship holds up to {MaxParts} modules." : null;
        }

        private static bool IsKnown(ClayJoin join)
        {
            return join is ClayJoin.Soft or ClayJoin.Hard;
        }
    }
}
