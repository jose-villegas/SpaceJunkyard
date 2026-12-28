using System.Collections.Generic;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation
{
    // Judges the places in the design on the bench after each edit. It remembers how the last one stood: of two parts that are too
    // deep in each other, the one that came there is misplaced, and stays so until it holds.
    internal sealed class YardPlaces
    {
        private readonly List<ShipPart> _stood = new();

        internal ShipPlaces Now { get; private set; }
        internal PartSet Off => Now.Off;

        internal void Judge(ShipBlueprint ship)
        {
            var suspects = new PartSet();
            for (var i = 0; i < ship.Parts.Count; i++)
            {
                var before = Find(ship.Parts[i], i);
                if (before < 0 || Now.TooDeep.Contains(before))
                {
                    suspects.Add(i);
                }
            }
            Now = ShipPlaces.Of(ship, suspects);
            _stood.Clear();
            foreach (var part in ship.Parts)
            {
                _stood.Add(part.Copy());
            }
        }

        // Most parts keep their place in the list too.
        private int Find(ShipPart part, int index)
        {
            return index < _stood.Count && _stood[index].StandsLike(part) ? index : _stood.FindIndex(other => other.StandsLike(part));
        }
    }
}
