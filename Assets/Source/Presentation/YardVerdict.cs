using System.Collections.Generic;
using Shared.Localization;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation
{
    // What is known about a design, as Launch and the messages show it.
    internal struct YardVerdict
    {
        internal ShipInspection Inspection;
        // The names of its misplaced parts by what is wrong with them, each once.
        internal List<string> Loose;
        internal List<string> TooDeep;
        internal List<string> Burning;
        // Only the hull.
        internal bool Bare;
        // Not the ship that came for a refit any more.
        internal bool Changed;

        internal void Note(ShipBlueprint blueprint, in ShipInspection inspection)
        {
            Inspection = inspection;
            Loose = Names(blueprint, inspection.Loose | inspection.Places.Apart);
            TooDeep = Names(blueprint, inspection.Places.TooDeep);
            Burning = Names(blueprint, inspection.Places.Burning);
        }

        // Everything between this design and a launch, errors first.
        internal readonly List<YardMessage> Problems(ILocalizer text, ShipCatalog catalog, bool refit)
        {
            var messages = new List<YardMessage>();
            foreach (var (key, parts) in new[] { ("yard.loose", Loose), ("yard.deep", TooDeep), ("yard.burns", Burning) })
            {
                if (parts.Count > 0)
                {
                    Add(MessageLevel.Error, text.Format(key, "parts", string.Join(", ", parts.ConvertAll(id => ModuleName(text, id)))));
                }
            }
            if (Inspection.WingsBlocked)
            {
                Add(MessageLevel.Error, text.Get("yard.blocked"));
            }
            if (Inspection.Unbalanced)
            {
                Add(MessageLevel.Error, text.Get("yard.unbalanced"));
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

        private static List<string> Names(ShipBlueprint blueprint, in PartSet parts)
        {
            var names = new List<string>();
            for (var i = parts.Next(-1); i < blueprint.Parts.Count; i = parts.Next(i))
            {
                if (!names.Contains(blueprint.Parts[i].Id))
                {
                    names.Add(blueprint.Parts[i].Id);
                }
            }
            return names;
        }

        // A part that only came as data has no translation. Its ID is better than an error.
        internal static string ModuleName(ILocalizer text, string id)
        {
            return text.TryGet("module." + id, out var name) ? name : id;
        }
    }
}
