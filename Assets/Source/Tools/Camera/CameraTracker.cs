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

        [SerializeField] private bool _useLerp;
        [SerializeField] private float _lerpSpeed = 1f;
        private CameraTrackerSystem _trackerSystem;
        private float _currentLerpValue;

        public bool UseLerp { get => _useLerp; }
        public float LerpSpeed { get => _lerpSpeed; }
        public Vector3 TrackedPosition { get; set; }
        // The planet's centre. The way to another ship goes round it, not through.
        internal Vector3? Around { get; set; }
        // Still on its way to the ship.
        internal bool Gliding => _useLerp && _currentLerpValue < 1;

        private void Start()
        {
            _trackerSystem = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<CameraTrackerSystem>();
            _trackerSystem.OnTrackedEntityChanged += OnTrackedEntityChanged;
        }

        private void LateUpdate()
        {
            // Entities publishes this frame's ship transform after MonoBehaviour.Update.
            if (_trackerSystem.TrackedEntity == Entity.Null)
            {
                return;
            }
            Vector3 target = _trackerSystem.TrackedTransform.Position;
            if (_useLerp && _currentLerpValue < 1f)
            {
                var share = Glide(ref _currentLerpValue, Time.deltaTime, _lerpSpeed);
                target = Around is { } centre
                    ? centre + Vector3.Slerp(transform.position - centre, target - centre, share)
                    : Vector3.Lerp(transform.position, target, share);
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
