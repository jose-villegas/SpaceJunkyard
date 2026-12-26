using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.Tools.Camera
{
    public class CameraTracker : MonoBehaviour
    {
        // The ease keeps the pace it has at this many frames a second.
        private const float TunedRate = 60;
        // After a longer frame the camera arrives a little later instead of jumping ahead.
        private const float LongestFrame = 2 / TunedRate;
        // In radii of the planet, below the lowest orbit.
        private const float Lowest = 1.3f;

        [SerializeField] private bool _useLerp;
        [SerializeField] private float _lerpSpeed = 1f;
        private CameraTrackerSystem _trackerSystem;
        private float _currentLerpValue;
        private float _pace;
        // The planet and where it was a frame ago.
        private Entity _home;
        private Vector3 _homePosition;

        public bool UseLerp { get => _useLerp; }
        public float LerpSpeed { get => _lerpSpeed; }
        public Vector3 TrackedPosition { get; set; }
        internal Vector3 FromHome => transform.position - _homePosition;
        // Still on its way to the ship.
        internal bool Gliding => _useLerp && _currentLerpValue < 1;

        private void Start()
        {
            _trackerSystem = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<CameraTrackerSystem>();
            _trackerSystem.OnTrackedEntityChanged += OnTrackedEntityChanged;
        }

        private void LateUpdate()
        {
            // Entities publishes this frame's transforms after MonoBehaviour.Update.
            var home = _trackerSystem.HomePosition;
            // The planet moves too, and takes the camera along, also when there is no ship to follow.
            var from = Outside(_trackerSystem.Home == _home ? FromHome : transform.position - home, _trackerSystem.HomeRadius);
            (_home, _homePosition) = (_trackerSystem.Home, home);
            if (_trackerSystem.TrackedEntity == Entity.Null)
            {
                transform.position = home + from;
                return;
            }
            Vector3 target = _trackerSystem.TrackedTransform.Position;
            if (Gliding && _home == Entity.Null)
            {
                target = Vector3.Lerp(transform.position, target, Glide(ref _currentLerpValue, Time.deltaTime, _lerpSpeed));
            }
            else if (Gliding)
            {
                if (_currentLerpValue == 0)
                {
                    _pace = _lerpSpeed * Pace(from, target - home);
                }
                target = home + Round(from, target - home, ref _currentLerpValue, Time.deltaTime, _pace);
            }
            transform.position = target;
        }

        private void OnDestroy()
        {
            if (_trackerSystem != null)
            {
                _trackerSystem.OnTrackedEntityChanged -= OnTrackedEntityChanged;
            }
        }

        // A camera that finds itself in the planet, as after loading, starts from above it.
        internal static Vector3 Outside(Vector3 from, float radius)
        {
            return from.magnitude < Lowest * radius ? Lowest * radius * (from == Vector3.zero ? Vector3.right : from.normalized) : from;
        }

        // The way to another ship goes round the planet, not through. Both are seen from the planet's centre.
        internal static Vector3 Round(Vector3 from, Vector3 to, ref float ease, float seconds, float speed)
        {
            return Vector3.Slerp(from, to, Glide(ref ease, seconds, speed));
        }

        // That way is up to half as long again as the straight one. With this share of its speed, the camera is never faster
        // than it would be on the straight one. The glide speeds up from rest, so the share counts twice.
        internal static float Pace(Vector3 from, Vector3 to)
        {
            var half = Vector3.Angle(from, to) * Mathf.Deg2Rad / 2;
            return half > 0 ? Mathf.Pow(Mathf.Sin(half) / half, 2) : 1;
        }

        // How much of the way left to go this frame, so that the camera arrives as fast at any rate from 30 frames a second up.
        // Below that, every frame is longer than counts and it takes longer.
        internal static float Glide(ref float ease, float seconds, float speed)
        {
            seconds = Mathf.Min(seconds, LongestFrame);
            ease += seconds * speed;
            return 1 - Mathf.Pow(1 - Mathf.Clamp01(ease), TunedRate * seconds);
        }

        private void OnTrackedEntityChanged(object sender, Entity entity)
        {
            _currentLerpValue = 0f;
        }
    }
}
