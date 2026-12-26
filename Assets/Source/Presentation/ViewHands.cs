using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // What one finger does to a view, the same in the yard and in flight.
    internal static class ViewHands
    {
        // A finger that stays within this many points only tapped.
        internal const float TapSlop = 4;
        internal const float DegreesPerPoint = 0.5f;

        internal static void Turn(ref float yaw, ref float pitch, Vector2 by)
        {
            yaw += by.x * DegreesPerPoint;
            pitch = Mathf.Clamp(pitch + by.y * DegreesPerPoint, -YardView.Steepest, YardView.Steepest);
        }
    }

    // Two taps this close in time and place bring the usual view back.
    internal struct DoubleTap
    {
        private const float Seconds = 0.4f;
        private const float Points = 40;

        private Vector2 _position;
        private float _until;

        // Returns true for the second one.
        internal bool Tap(Vector2 position)
        {
            var now = Time.unscaledTime;
            var second = now < _until && Vector2.Distance(position, _position) < Points;
            _until = second ? 0 : now + Seconds;
            _position = position;
            return second;
        }
    }
}
