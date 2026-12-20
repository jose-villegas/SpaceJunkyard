using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.Tools.Camera
{
    public class CameraTracker : MonoBehaviour
    {
        [SerializeField] private bool _useLerp;
        [SerializeField] private float _lerpSpeed = 1f;
        private CameraTrackerSystem _trackerSystem;
        private float _currentLerpValue;

        public bool UseLerp { get => _useLerp; }
        public float LerpSpeed { get => _lerpSpeed; }
        public Vector3 TrackedPosition { get; set; }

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
                _currentLerpValue += Time.deltaTime * _lerpSpeed;
                target = Vector3.Lerp(transform.position, target, _currentLerpValue);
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

        private void OnTrackedEntityChanged(object sender, Entity entity)
        {
            _currentLerpValue = 0f;
        }
    }
}
