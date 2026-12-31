using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard
{
    // Lets a part in hand be seen on its way where its place leaps, as over an edge. The place itself is exact at once.
    internal struct HandGlide
    {
        // Longer steps than this are a leap, in points.
        internal const float Leap = 12;
        // A tenth of a second leaves a twentieth of the way.
        private const float Pace = 30;
        // About from the middle of a part to its end, which a turn moves the most.
        private const float Arm = 0.7f;
        private const float Rest = 0.001f;

        // From the place to where the part is seen.
        private float3 _way;
        private float3 _turn;

        internal bool Moving => math.any(_way != 0) || math.any(_turn != 0);

        // The finger went this far along the screen, which is seen this way.
        internal void Follow(Pose from, Pose to, float3 finger, float3 sight, float perPoint)
        {
            var step = (float3)(to.position - from.position) - finger;
            // What goes away from the eye cannot be seen.
            step -= math.dot(step, sight) * sight;
            var turn = Turn(math.mul(from.rotation, math.conjugate(to.rotation)));
            if (math.max(math.length(step), Arm * math.length(turn)) <= Leap * perPoint)
            {
                return;
            }
            _way -= step;
            _turn = Turn(math.mul(math.mul(Turned(_turn), from.rotation), math.conjugate(to.rotation)));
        }

        internal void Pass(float seconds)
        {
            var left = math.exp(-Pace * seconds);
            _way *= left;
            _turn *= left;
            if (math.length(_way) + math.length(_turn) < Rest)
            {
                _way = _turn = 0;
            }
        }

        internal readonly Pose Seen(Pose place)
        {
            return Moving
                ? new Pose(place.position + (Vector3)_way, math.normalize(math.mul(Turned(_turn), place.rotation))) : place;
        }

        // Around the axis, as long as the angle.
        private static float3 Turn(quaternion turn)
        {
            var value = turn.value.w < 0 ? -turn.value : turn.value;
            return 2 * math.atan2(math.length(value.xyz), value.w) * math.normalizesafe(value.xyz);
        }

        private static quaternion Turned(float3 turn)
        {
            var angle = math.length(turn);
            return angle > 0 ? quaternion.AxisAngle(turn / angle, angle) : quaternion.identity;
        }
    }
}
