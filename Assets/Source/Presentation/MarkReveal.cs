namespace SpaceJunkyard.Presentation
{
    // The target corners return to full light in real time, even while the trip is paused.
    internal struct MarkReveal
    {
        private double? _since;
        private float _from;

        internal bool Behind { get; private set; }
        internal float Full { get; private set; }
        internal bool Moving => _since.HasValue && Full != (Behind ? 0 : 1);

        internal void Show(bool behind, double now)
        {
            var to = behind ? 0 : 1;
            if (!_since.HasValue || UiMotion.Reduced)
            {
                Full = to;
                _since = now;
            }
            if (Behind != behind)
            {
                Behind = behind;
                _from = Full;
                _since = now;
            }
            if (Moving)
            {
                var t = (float)((now - _since.Value) / UiMotion.Middle);
                Full = t >= 1 ? to : _from + (to - _from) * (t * t * (3 - 2 * t));
            }
        }
    }
}
