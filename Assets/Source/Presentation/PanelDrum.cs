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
