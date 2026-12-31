using System;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // Where a part in hand and its copies show. Beside the ship that is under the finger, whether they hold there or not. Where
    // one is too deep in other clay, all wait where they last fitted in this stroke, until all fit under the finger again. It
    // keeps places of its own, so that a move of the finger needs no new memory.
    internal sealed class HandStay
    {
        private Held[] _now = Array.Empty<Held>();
        private Held[] _last = Array.Empty<Held>();
        // A new part that has not fitted yet waits wherever it last was free.
        private bool _anywhere;

        internal Held Shown => All[0];
        // Only until the next move.
        internal Held[] All => Waits ? _last : _now;
        // One is too deep under the finger, whether they can wait elsewhere or not.
        internal bool Blocked { get; private set; }
        internal bool Waits { get; private set; }
        // There is a place to wait at. A new part may have come in over clay that it is too deep in.
        internal bool Known { get; private set; }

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

        // Where they begin, or where a handle has put them.
        internal void Take(params Held[] held)
        {
            Begin(held);
            Known = true;
        }

        // From the list.
        internal void TakeNew(params Held[] held)
        {
            Begin(held);
            (Known, _anywhere) = (!Blocked, true);
        }

        internal void Follow(params Held[] held)
        {
            Keep(held, ref _now);
            Blocked = IsBlocked(held);
            Waits = Blocked && Known;
            var fits = Array.TrueForAll(held, each => each.Fits);
            if (fits || _anywhere && !Blocked)
            {
                Keep(held, ref _last);
                Known = true;
                _anywhere &= !fits;
            }
        }

        private void Begin(Held[] held)
        {
            Keep(held, ref _now);
            Keep(held, ref _last);
            (Blocked, Waits, _anywhere) = (IsBlocked(held), false, false);
        }

        private static void Keep(Held[] held, ref Held[] places)
        {
            if (places.Length != held.Length)
            {
                places = new Held[held.Length];
            }
            Array.Copy(held, places, held.Length);
        }
    }
}
