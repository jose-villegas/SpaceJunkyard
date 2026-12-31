using System;
using System.Diagnostics;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Clay
{
    // A set of up to 256 parts or pieces by their place in a list. A value, so jobs and inspections can carry it.
    internal struct PartSet : IEquatable<PartSet>
    {
        internal const int Capacity = 256;

        private ulong _a;
        private ulong _b;
        private ulong _c;
        private ulong _d;

        internal bool IsEmpty
        {
            get { return (_a | _b | _c | _d) == 0; }
        }

        internal int Count
        {
            get { return math.countbits(_a) + math.countbits(_b) + math.countbits(_c) + math.countbits(_d); }
        }

        // The first 32 places as bits, for designs that never have more.
        internal uint Mask
        {
            get
            {
                if ((_a >> 32 | _b | _c | _d) != 0)
                {
                    throw new InvalidOperationException("The set holds places past 31");
                }
                return (uint)_a;
            }
        }

        internal static PartSet Of(uint mask)
        {
            return new PartSet { _a = mask };
        }

        // A place outside the set is never in it, in any build.
        internal readonly bool Contains(int index)
        {
            CheckPlace(index);
            return (uint)index < Capacity && (Word(index >> 6) >> (index & 63) & 1) != 0;
        }

        // A place outside the set is refused, never folded onto another one: checked builds throw, others ignore it.
        internal void Add(int index)
        {
            CheckPlace(index);
            if ((uint)index >= Capacity)
            {
                return;
            }
            var bit = 1ul << (index & 63);
            switch (index >> 6)
            {
                case 0:
                    _a |= bit;
                    break;
                case 1:
                    _b |= bit;
                    break;
                case 2:
                    _c |= bit;
                    break;
                default:
                    _d |= bit;
                    break;
            }
        }

        // The first place after this one, or Capacity if there is none.
        internal readonly int Next(int after)
        {
            for (var index = after + 1; index < Capacity; index = (index | 63) + 1)
            {
                var word = Word(index >> 6) >> (index & 63);
                if (word != 0)
                {
                    return index + math.tzcnt(word);
                }
            }
            return Capacity;
        }

        // The places of this set that the other picks by their order in it: the first place here for 0, and so on.
        internal readonly PartSet Pick(in PartSet order)
        {
            var picked = new PartSet();
            var at = 0;
            for (var i = Next(-1); i < Capacity; i = Next(i))
            {
                if (order.Contains(at++))
                {
                    picked.Add(i);
                }
            }
            return picked;
        }

        public static PartSet operator |(PartSet a, PartSet b)
        {
            return new PartSet { _a = a._a | b._a, _b = a._b | b._b, _c = a._c | b._c, _d = a._d | b._d };
        }

        public static PartSet operator &(PartSet a, PartSet b)
        {
            return new PartSet { _a = a._a & b._a, _b = a._b & b._b, _c = a._c & b._c, _d = a._d & b._d };
        }

        public static PartSet operator ~(PartSet a)
        {
            return new PartSet { _a = ~a._a, _b = ~a._b, _c = ~a._c, _d = ~a._d };
        }

        public static bool operator ==(PartSet a, PartSet b)
        {
            return a.Equals(b);
        }

        public static bool operator !=(PartSet a, PartSet b)
        {
            return !a.Equals(b);
        }

        public readonly bool Equals(PartSet other)
        {
            return _a == other._a && _b == other._b && _c == other._c && _d == other._d;
        }

        public override readonly bool Equals(object other)
        {
            return other is PartSet set && Equals(set);
        }

        public override readonly int GetHashCode()
        {
            return HashCode.Combine(_a, _b, _c, _d);
        }

        public override readonly string ToString()
        {
            var text = new System.Text.StringBuilder("{");
            for (var i = Next(-1); i < Capacity; i = Next(i))
            {
                text.Append(text.Length > 1 ? ", " : "").Append(i);
            }
            return text.Append('}').ToString();
        }

        // The same conditions as the checks of Unity's own collections, so it costs nothing where they are off.
        [Conditional("ENABLE_UNITY_COLLECTIONS_CHECKS"), Conditional("UNITY_DOTS_DEBUG")]
        private static void CheckPlace(int index)
        {
            if ((uint)index >= Capacity)
            {
                throw new ArgumentOutOfRangeException(nameof(index), "A part set holds places 0 to 255");
            }
        }

        private readonly ulong Word(int word)
        {
            return word switch
            {
                0 => _a,
                1 => _b,
                2 => _c,
                _ => _d
            };
        }
    }
}
