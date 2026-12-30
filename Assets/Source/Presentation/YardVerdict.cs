using System;
using System.Collections.Generic;
using Shared.Localization;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation
{
    // What is known about a design, as Launch and the messages show it.
    internal struct YardVerdict
    {
        private const string English = "en";
        private const string Misses = "Push misses the centre of mass";
        private const string Opposed = "Engines push against each other";
        internal ShipInspection Inspection;
        // The names of its loose parts, each once.
        internal List<string> Loose;
        // Only the hull.
        internal bool Bare;
        // Not the ship that came for a refit any more.
        internal bool Changed;

        internal void Note(ShipBlueprint blueprint, in ShipInspection inspection)
        {
            Inspection = inspection;
            Loose = new List<string>();
            for (var i = 0; i < blueprint.Parts.Count; i++)
            {
                var id = blueprint.Parts[i].Id;
                if (inspection.Loose.Contains(i) && !Loose.Contains(id))
                {
                    Loose.Add(id);
                }
            }
        }

        // Everything between this design and a launch, errors first.
        internal readonly List<YardMessage> Problems(ILocalizer text, ShipCatalog catalog, bool refit, Action focusBalance)
        {
            var messages = new List<YardMessage>();
            if (Loose.Count > 0)
            {
                Add(MessageLevel.Error, text.Format("yard.loose", "parts", string.Join(", ", Loose.ConvertAll(id => ModuleName(text, id)))));
            }
            if (Inspection.WingsBlocked)
            {
                Add(MessageLevel.Error, text.Get("yard.blocked"));
            }
            if (Inspection.Unbalanced)
            {
                messages.Add(new YardMessage(MessageLevel.Error, BalanceReason(text), focusBalance));
            }
            if (Inspection.Over > 0)
            {
                Add(MessageLevel.Warning, text.Format("yard.over", "amount", ShipyardHud.Dollars(Inspection.Over)));
            }
            if (Bare)
            {
                // A ship here for a refit is changed where it is: Open, and Mochi with it, is hidden.
                Add(MessageLevel.Info, text.Get(refit ? "yard.hintBare" : "yard.hint"));
            }
            var missing = Inspection.Missing & ~ShipNeeds.Balance;
            if (missing != ShipNeeds.None)
            {
                Add(MessageLevel.Warning, text.Format("yard.missing", "parts",
                    string.Join(", ", catalog.Fillers(missing).ConvertAll(id => ModuleName(text, id)))));
            }
            if (Inspection.Stranded)
            {
                Add(MessageLevel.Warning, text.Get("yard.stranded"));
            }
            if (Inspection.Dry)
            {
                Add(MessageLevel.Warning, text.Get("yard.reserve"));
            }
            return messages;

            void Add(MessageLevel level, string words)
            {
                messages.Add(new YardMessage(level, words));
            }
        }

        private readonly string BalanceReason(ILocalizer text)
        {
            if (text.Language.Code == English)
            {
                switch (Inspection.BalanceFault)
                {
                    case YardThrustFault.Reason.Miss:
                        return Misses;
                    case YardThrustFault.Reason.Opposed:
                        return Opposed;
                }
            }
            return text.Get("yard.unbalanced");
        }

        // A part that only came as data has no translation. Its ID is better than an error.
        internal static string ModuleName(ILocalizer text, string id)
        {
            return text.TryGet("module." + id, out var name) ? name : id;
        }
    }
}
