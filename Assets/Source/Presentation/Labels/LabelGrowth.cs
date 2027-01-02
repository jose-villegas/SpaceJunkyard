using System;

namespace SpaceJunkyard.Presentation.Labels
{
    // A label that points at something waits a moment and then grows out of its point: the dot, the line, the bead at its end and
    // last the words. One amount stands for all of it, so it can turn back anywhere. The label of another subject waits until the
    // last one is gone.
    internal struct LabelGrowth
    {
        internal const int Nothing = -1;
        // A label that only leaves, whatever comes next.
        private const int Past = -2;
        internal const float Delay = 0.25f;
        internal const float Duration = 0.3f;
        private const float Leaving = 0.15f;
        // When each piece begins and is whole, as shares of the amount.
        private const float DotWhole = 0.2f;
        private const float LineStart = 0.15f;
        private const float LineWhole = 0.6f;
        private const float BeadStart = 0.5f;
        private const float BeadWhole = 0.8f;
        private const float WordsStart = 0.7f;

        private bool _ready;
        private int _subject;
        private float _waited;

        // Whose label there is, also on its way out.
        internal int Shown { get; private set; }
        internal float Amount { get; private set; }
        // Something has a label, or will have one in a moment.
        internal bool Coming => _ready && _subject != Nothing;
        internal bool Moving => Shown != _subject || Shown != Nothing && Amount < 1;

        internal static float Dot(float amount) => Share(amount, 0, DotWhole);
        internal static float Line(float amount) => Share(amount, LineStart, LineWhole);
        internal static float Bead(float amount) => Share(amount, BeadStart, BeadWhole);
        internal static float Words(float amount) => Share(amount, WordsStart, 1);

        internal void Follow(int subject, float seconds)
        {
            seconds = LabelPresence.Frame(seconds);
            if (!_ready)
            {
                // What is there as a screen opens has its label at once.
                _ready = true;
                _subject = Shown = subject;
                Amount = subject == Nothing ? 0 : 1;
                return;
            }
            if (_subject != subject)
            {
                _subject = subject;
                _waited = 0;
            }
            _waited = Math.Min(Delay, _waited + seconds);
            if (Shown == _subject)
            {
                Amount = Shown == Nothing ? 0 : Math.Min(1, Amount + seconds / Duration);
                return;
            }
            Amount = Math.Max(0, Amount - seconds / Leaving);
            if (Amount == 0)
            {
                // It is laid out in its first frame, and grows from the next one on.
                Shown = _waited >= Delay ? _subject : Nothing;
            }
        }

        // What has a label is gone. Even if the same one comes back, it begins anew.
        internal void Retire()
        {
            Shown = Shown == Nothing ? Nothing : Past;
        }

        // The same subject under another number.
        internal void Renumber(int from, int to)
        {
            _subject = _subject == from ? to : _subject;
            Shown = Shown == from ? to : Shown;
        }

        // Each piece starts and ends softly.
        private static float Share(float amount, float from, float to)
        {
            var share = Math.Clamp((amount - from) / (to - from), 0, 1);
            return share * share * (3 - 2 * share);
        }
    }
}
