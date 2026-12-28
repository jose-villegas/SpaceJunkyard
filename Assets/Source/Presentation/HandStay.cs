namespace SpaceJunkyard.Presentation
{
    // Where a part in hand shows. Beside the ship that is under the finger, whether it holds there or not. Too deep in other
    // clay it waits where it last fitted in this stroke, until it fits under the finger again.
    internal struct HandStay
    {
        private Held _last;
        // A new part that has not fitted yet waits wherever it last was free.
        private bool _anywhere;

        internal Held Shown { get; private set; }
        internal bool Waits { get; private set; }
        // There is a place to wait at. A new part may have come in over clay that it is too deep in.
        internal bool Known { get; private set; }

        internal static HandStay From(in Held held)
        {
            return new HandStay { Shown = held, _last = held, Known = true };
        }

        internal static HandStay New(in Held held)
        {
            return new HandStay { Shown = held, _last = held, Known = !held.Blocked, _anywhere = true };
        }

        internal void Follow(in Held held)
        {
            Waits = held.Blocked && Known;
            Shown = Waits ? _last : held;
            if (held.Fits || _anywhere && !held.Blocked)
            {
                (_last, Known) = (held, true);
                _anywhere &= !held.Fits;
            }
        }
    }
}
