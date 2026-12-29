using System;

namespace SpaceJunkyard.Presentation
{
    // Where a part in hand and its copies show. Beside the ship that is under the finger, whether they hold there or not. Where
    // one is too deep in other clay, all wait where they last fitted in this stroke, until all fit under the finger again.
    internal struct HandStay
    {
        private Held[] _last;
        // A new part that has not fitted yet waits wherever it last was free.
        private bool _anywhere;

        internal Held Shown => All[0];
        internal Held[] All { get; private set; }
        // One is too deep under the finger, whether they can wait elsewhere or not.
        internal bool Blocked { get; private set; }
        internal bool Waits { get; private set; }
        // There is a place to wait at. A new part may have come in over clay that it is too deep in.
        internal bool Known { get; private set; }

        internal static HandStay From(params Held[] held)
        {
            return new HandStay { All = held, _last = held, Blocked = IsBlocked(held), Known = true };
        }

        internal static HandStay New(params Held[] held)
        {
            var blocked = IsBlocked(held);
            return new HandStay { All = held, _last = held, Blocked = blocked, Known = !blocked, _anywhere = true };
        }

        internal static bool IsBlocked(Held[] held)
        {
            return Array.Exists(held, each => each.Blocked);
        }

        // Whether a handle has to stop all of them short of here, as one gets worse than it was there.
        internal static bool Stops(Held[] held, Held[] before)
        {
            for (var i = 0; i < held.Length; i++)
            {
                if (held[i].Stops(before[i]))
                {
                    return true;
                }
            }
            return false;
        }

        internal void Follow(params Held[] held)
        {
            Blocked = IsBlocked(held);
            Waits = Blocked && Known;
            All = Waits ? _last : held;
            var fits = Array.TrueForAll(held, each => each.Fits);
            if (fits || _anywhere && !Blocked)
            {
                (_last, Known) = (held, true);
                _anywhere &= !fits;
            }
        }
    }
}
