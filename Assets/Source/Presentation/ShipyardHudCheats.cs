#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class ShipyardHud
    {
        private Func<string> _caution = () => "";

        internal bool Cautioned => _notice?.Words == _caution;

        // The next look at the design shows it.
        internal void ChangeBudget(in YardBudget budget)
        {
            _budget = budget;
        }

        // In English, as the whole cheat menu is. It stands until the next edit, like any other notice.
        internal void Caution(string words)
        {
            _caution = () => words;
            _notice = (_caution, MessageLevel.Warning);
            ShowMessages();
            RevealVerdict();
        }
    }
}
#endif
