using SpaceJunkyard.Presentation.Clay;
using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // Whether anything gets in the way of the solar wings: the mast and the drum of each against the ship, and then the drum
    // against those of the wings after it, unless both turn alike and need less. A piece of the drum is done once its middle is
    // farther from everything than its corners are. Otherwise it is split. Each wing is a task of its own that may run on
    // any thread.
    internal struct WingClearance
    {
        // Pieces smaller than this are not split again, so a part may reach this far into the drum unseen.
        private const float Finest = 0.05f;

        // A point of the wing that is inside the ship. Means something only once Hits found one.
        internal float3 Contact;
        // The wing that Meets found, always a later one and so never zero.
        internal int Other;
        internal ClayField Field;
        internal FixedList4096Bytes<SolarMast> Wings;
        // Distance calculations so far. Unlike time, this is the same on every device.
        internal int Work;

        internal readonly int Tasks => Wings.Length;

        internal bool Blocked()
        {
            for (var task = 0; task < Tasks; task++)
            {
                if (Blocks(task))
                {
                    return true;
                }
            }
            return false;
        }

        // Whether this task finds panels that hit something. Adds what it took to the work.
        internal bool Blocks(int task)
        {
            return Hits(task) || Meets(task);
        }

        // Whether the wing hits the ship or the masts of other wings. The first half of Blocks.
        internal bool Hits(int wing)
        {
            var drum = new PanelDrum(Wings[wing]);
            return MastHits(wing) || Finds(drum, wing, drum);
        }

        // Whether the panels hit those of the wings after this one. The other half of Blocks.
        internal bool Meets(int wing)
        {
            for (Other = wing + 1; Other < Tasks; Other++)
            {
                if (Meets(wing, Other))
                {
                    return true;
                }
            }
            return false;
        }

        // Whether the panels of these two wings hit each other. The earlier one comes first, or rounding could differ.
        internal bool Meets(int wing, int later)
        {
            var (drum, other) = (new PanelDrum(Wings[wing]), new PanelDrum(Wings[later]));
            return Finds(drum, -1, other) && (!drum.TurnsWith(other) || drum.Meets(other));
        }

        // Follows the mast from its foot to the hinge and then the bar across it, each step as long as nothing can be nearer.
        // It may stand on the deck or the fin, so the roomy boxes around them do not count.
        private bool MastHits(int wing)
        {
            var mast = Wings[wing];
            var (along, free) = (0f, 0f);
            while (mast.Next(ref along, free))
            {
                Work++;
                var point = mast.At(along);
                var ship = math.min(ShipSolid.Deck.Distance(point), ShipSolid.Fin.Distance(point));
                free = math.min(ship, Distance(point, wing)) - SolarMast.Radius;
                if (free < 0)
                {
                    Contact = point;
                    return true;
                }
            }
            return false;
        }

        // Looks for a point of the drum in everything around this wing, or in the other drum if there is none.
        private bool Finds(in PanelDrum drum, int wing, in PanelDrum other)
        {
            var open = new FixedList512Bytes<Piece>();
            open.Add(new Piece { Middle = PanelDrum.Middle, Half = PanelDrum.Half });
            while (open.Length > 0)
            {
                var piece = open[^1];
                open.Length--;
                var radius = math.length(piece.Half);
                // Seen from anywhere in the drum, the nearest place in it is no farther than the middle itself.
                var place = PanelDrum.Clamp(piece.Middle);
                if (math.distance(place, piece.Middle) > radius)
                {
                    continue;
                }
                Work++;
                var point = math.transform(drum.Hinge, place);
                var gap = wing < 0 ? other.Distance(point) : math.min(Distance(point, wing),
                    math.min(ShipSolid.DeckBounds.Distance(point), ShipSolid.FinBounds.Distance(point)));
                if (gap < 0)
                {
                    Contact = point;
                    return true;
                }
                if (gap < radius && radius > Finest)
                {
                    piece.Split(ref open);
                }
            }
            return false;
        }

        // From a point to the clay, the antenna and the masts of the other wings.
        private readonly float Distance(float3 point, int wing)
        {
            var distance = math.min(Field.Distance(point), ShipSolid.AntennaBounds.Distance(point));
            for (var i = 0; i < Wings.Length; i++)
            {
                distance = i == wing ? distance : math.min(distance, Wings[i].Distance(point));
            }
            return distance;
        }

        // A box seen from the hinge, of which only what lies in the drum counts.
        private struct Piece
        {
            internal float3 Middle;
            internal float3 Half;

            // In two across its longest side. The half nearer to the hinge comes first.
            internal readonly void Split(ref FixedList512Bytes<Piece> open)
            {
                var step = Half / 2 * (Half.z >= math.max(Half.x, Half.y) ? new float3(0, 0, 1)
                    : Half.x >= Half.y ? new float3(1, 0, 0) : new float3(0, 1, 0));
                open.Add(new Piece { Middle = Middle + step, Half = Half - step });
                open.Add(new Piece { Middle = Middle - step, Half = Half - step });
            }
        }
    }
}
