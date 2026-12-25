using System.Collections.Generic;
using Shared.Localization;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation
{
    // What is known about a design, as Launch and the messages show it.
    internal struct YardVerdict
    {
        private static readonly Dictionary<ShipNeeds, string> Essentials = new()
        {
            [ShipNeeds.Drive] = "drive.booster", [ShipNeeds.Fuel] = "tank.standard", [ShipNeeds.Power] = ShipClay.Wings,
            [ShipNeeds.Collector] = "collector.scoop", [ShipNeeds.Hold] = "hold.standard"
        };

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
        internal readonly List<YardMessage> Problems(ILocalizer text, bool refit)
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
            if ((Inspection.Missing & ~ShipNeeds.Balance) != ShipNeeds.None)
            {
                Add(MessageLevel.Warning, text.Format("yard.missing", "parts", Missing(text)));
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

        private readonly string Missing(ILocalizer text)
        {
            var names = new List<string>();
            foreach (var (need, module) in Essentials)
            {
                if ((Inspection.Missing & need) != 0)
                {
                    names.Add(ModuleName(text, module));
                }
            }
            return string.Join(", ", names);
        }

        private static string ModuleName(ILocalizer text, string id)
        {
            return text.Get("module." + id);
        }
    }
}
