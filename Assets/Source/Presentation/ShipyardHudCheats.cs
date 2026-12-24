#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System.Collections.Generic;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class ShipyardHud
    {
        // The next look at the design shows it.
        internal void ChangeBudget(in YardBudget budget)
        {
            _budget = budget;
        }

        // In English, as the whole cheat menu is, until the next edit.
        internal void Caution(string words)
        {
            _messages.Show(new List<YardMessage> { new(MessageLevel.Warning, words) }, 0);
            RevealVerdict();
        }
    }
}
#endif
