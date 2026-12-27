using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // Whether anything gets in the way of the solar panels: the drum of each stack against the ship, and then against the
    // drums of the wings after it, unless both turn alike and need less. A piece of the drum is done once its middle is
    // farther from everything than its corners are. Otherwise it is split. Each stack is a task of its own that may run on
    // any thread.
    internal struct WingClearance
    {
        // Pieces smaller than this are not split again, so a part may reach this far into the drum unseen.
        private const float Finest = 0.05f;

        // A point in the drum that is inside the ship. Means something only once Hits found one.
        internal float3 Contact;
        // The stack that Meets found, always one of later wings and so never zero.
        internal int Other;
        internal ClayField Field;
        internal FixedList4096Bytes<ClayPiece> Wings;
        // Distance calculations so far. Unlike time, this is the same on every device.
        internal int Work;

        internal readonly int Tasks => 2 * Wings.Length;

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

        // Whether the panels on one side hit the ship or the arms of other wings. The first half of Blocks.
        internal bool Hits(int side)
        {
            var drum = new PanelDrum(Wings[side / 2], side);
            return Finds(drum, side / 2, drum);
        }

        // Whether the panels on one side hit those of the wings after them. The other half of Blocks.
        internal bool Meets(int side)
        {
            var drum = new PanelDrum(Wings[side / 2], side);
            for (Other = 2 * (side / 2 + 1); Other < Tasks; Other++)
            {
                var other = new PanelDrum(Wings[Other / 2], Other);
                if (Finds(drum, -1, other) && (!drum.TurnsWith(other) || drum.Meets(other)))
                {
                    return true;
                }
            }
            return false;
        }

        // Looks for a point of the drum in everything around this set of wings, or in the other drum if there is none.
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
                var gap = wing < 0 ? other.Distance(point) : Distance(point, wing);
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

        // From a point to everything that stays put, except the wing's own arms.
        private readonly float Distance(float3 point, int wing)
        {
            var distance = math.min(Field.Distance(point), math.min(ShipSolid.DeckBounds.Distance(point),
                math.min(ShipSolid.FinBounds.Distance(point), ShipSolid.AntennaBounds.Distance(point))));
            for (var i = 0; i < Wings.Length; i++)
            {
                if (i != wing)
                {
                    distance = math.min(distance, ShipSolid.Spar(Wings[i], 1).Distance(point));
                    distance = math.min(distance, ShipSolid.Spar(Wings[i], -1).Distance(point));
                }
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
