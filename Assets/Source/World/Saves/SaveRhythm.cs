namespace SpaceJunkyard.World.Saves
{
    // When the game saves itself, in real time: soon after a deal or an order, now and then while time passes.
    internal struct SaveRhythm
    {
        internal const double Soon = 5;
        internal const double Usual = 30;
        // Looking for news goes through all ships.
        internal const double Pause = 0.5;

        private double _tried;
        private double _looked;
        private int _mark;
        private double _elapsed;

        // Whether to look for news at all. If so, the next look is a moment away.
        internal bool Looks(double now)
        {
            if (now - _tried < Soon || now - _looked < Pause)
            {
                return false;
            }
            _looked = now;
            return true;
        }

        // The mark is that of the snapshot, elapsed is the time in the game.
        internal readonly bool IsDue(double now, int mark, double elapsed)
        {
            var waited = now - _tried;
            return mark != _mark ? waited >= Soon : waited >= Usual && elapsed != _elapsed;
        }

        internal readonly bool HasNews(int mark, double elapsed)
        {
            return mark != _mark || elapsed != _elapsed;
        }

        internal void Saved(double now, int mark, double elapsed)
        {
            (_tried, _mark, _elapsed) = (now, mark, elapsed);
        }

        // It did not work, so everything is news again.
        internal void Failed(double now)
        {
            this = new SaveRhythm { _tried = now };
        }
    }
}
