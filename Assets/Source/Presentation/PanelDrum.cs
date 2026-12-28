using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // The space that one stack of solar panels ever passes through. It opens out along its arm and only rolls about that
    // line, so this is a drum around the line with flat ends, whatever the Sun does. Round ends would reach back to
    // the ship. Beside the hinge and the arm, these measures are all that the checks know about the panels.
    internal readonly struct PanelDrum
    {
        // The folded pleats, which stand up on one side of the line, are what comes farthest from it.
        internal const float Radius = 1.15f;
        // From the hinge towards the ship and away from it.
        internal const float Behind = 0.08f;
        internal const float Length = 3.45f;

        // The hinge, with z along the line.
        internal readonly RigidTransform Hinge;

        // Half the size of the box around it, and the middle of both seen from the hinge.
        internal static float3 Half => new(Radius, Radius, (Length + Behind) / 2);
        internal static float3 Middle => new(0, 0, (Length - Behind) / 2);

        // Every set of wings has two sides.
        internal PanelDrum(in ClayPiece wing, int side)
        {
            var turn = math.mul(wing.Rotation, quaternion.RotateY((side & 1) == 0 ? 0 : math.PI));
            Hinge = new RigidTransform(turn, wing.Center + math.rotate(turn, new float3(0, 0, ShipClay.HingeDistance)));
        }

        // Whether the other stack is turned the same way, but for rounding. Then both always open and roll alike.
        internal bool TurnsWith(in PanelDrum other)
        {
            return math.length(math.mul(math.conjugate(Hinge.rot), other.Hinge.rot).value.xyz) < 0.0003f;
        }

        // Whether two stacks that open and roll alike ever touch. Seen along the line each is a box: as wide as a pleat, and
        // as high as the pleats stand. At most the arms' distance turns against that box as far as the panels roll.
        internal bool Meets(in PanelDrum other)
        {
            const int steps = 64;
            var apart = math.abs(math.rotate(math.conjugate(Hinge.rot), other.Hinge.pos - Hinge.pos));
            var far = math.max(math.length(apart.xy), 1e-6f);
            var angle = math.atan2(apart.y, apart.x);
            var least = math.acos(math.min(2 * SolarLeaf.Size.x / far, 1));
            for (var i = 1; i <= steps; i++)
            {
                math.sincos(SolarLeaf.FoldAngle((i - 1f) / steps), out var rise, out var run);
                // As long as the stack gets in this step, with the lean of its first and last pleat.
                var end = math.cos(SolarLeaf.FoldAngle((float)i / steps));
                if (apart.z > SolarLeaf.Count * SolarLeaf.DefaultPitch * end + 2 * SolarLeaf.Size.y * rise)
                {
                    continue;
                }
                // Beside each other the same pleats lean the same way. Shifted along the arm they meet sooner.
                var high = math.min(SolarLeaf.DefaultPitch * rise + 2 * SolarLeaf.Size.y * run, (2 * SolarLeaf.Size.y + apart.z * rise) / run);
                var most = math.asin(math.min(high / far, 1));
                if (least <= most && math.max(least - angle, angle - most) <= math.PI * SolarAim.RollShare((float)i / steps))
                {
                    return true;
                }
            }
            return false;
        }

        // The nearest place inside, both seen from the hinge.
        internal static float3 Clamp(float3 place)
        {
            var away = math.length(place.xy);
            return new float3(place.xy * (away > Radius ? Radius / away : 1), math.clamp(place.z, -Behind, Length));
        }

        // How far it reaches from the hinge in this direction.
        internal static float Reach(float3 direction)
        {
            var end = direction.z < 0 ? Behind : Length;
            return math.min(Radius / math.max(math.length(direction.xy), 1e-6f), end / math.max(math.abs(direction.z), 1e-6f));
        }

        // From a point anywhere on the ship.
        internal float Distance(float3 point)
        {
            var place = math.transform(math.inverse(Hinge), point) - Middle;
            var past = new float2(math.length(place.xy) - Radius, math.abs(place.z) - Half.z);
            return math.length(math.max(past, 0)) + math.min(math.cmax(past), 0);
        }
    }
}
