using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SpaceJunkyard.Presentation
{
    // A standalone material turntable. The simulation owns the player in SampleScene.
    [RequireComponent(typeof(Camera))]
    internal sealed class ClayStudy : MonoBehaviour
    {
        [Serializable]
        private struct Module
        {
            public Transform Part;
            public Vector3 Offset;
        }

        [SerializeField] private Transform _ship;
        [SerializeField] private Transform _sky;
        [SerializeField] private GameObject _scenery;
        [SerializeField] private GameObject _exhaust;
        [SerializeField] private Module[] _modules;
        [SerializeField, Min(0.1f)] private float _duration = 0.8f;
        [SerializeField, Min(1)] private float _turnSpeed = 85;
        [SerializeField] private float _separatedSize = 4.65f;
        [SerializeField] private Vector2 _separatedOffset = new(-0.35f, 0.43f);

        private Camera _camera;
        private Vector3 _home;
        private float _size;
        private float _separation;
        private bool _separated;
        private float _zoom = 1;
        private float _yaw;
        private float _pitch;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _home = transform.position;
            _size = _camera.orthographicSize;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                ReadControls(keyboard);
            }

            var goal = _separated ? 1f : 0f;
            if (_separation != goal)
            {
                _separation = Mathf.MoveTowards(_separation, goal, Time.unscaledDeltaTime / _duration);
                ArrangeModules(Mathf.SmoothStep(0, 1, _separation));
            }

            FrameShip();
        }

        private void ReadControls(Keyboard keyboard)
        {
            var reset = keyboard.rKey.wasPressedThisFrame;
            if (keyboard.spaceKey.wasPressedThisFrame || reset)
            {
                _separated = !reset && !_separated;
                _zoom = 1;
                _yaw = _pitch = 0;
            }

            var step = _turnSpeed * Time.unscaledDeltaTime;
            _yaw += step * (keyboard.rightArrowKey.ReadValue() - keyboard.leftArrowKey.ReadValue());
            _pitch += step * (keyboard.upArrowKey.ReadValue() - keyboard.downArrowKey.ReadValue());
            _ship.localRotation = Quaternion.AngleAxis(_pitch, transform.right) * Quaternion.Euler(0, _yaw, 0);
            if (Mouse.current != null)
            {
                var wheel = Mouse.current.scroll.ReadValue().y;
                _zoom = Mathf.Clamp(_zoom - Mathf.Clamp(wheel, -1, 1) * 0.08f, 0.35f, 1.3f);
            }
        }

        private void ArrangeModules(float t)
        {
            foreach (var module in _modules)
            {
                module.Part.localPosition = module.Offset * t;
            }

            _exhaust.SetActive(t < 0.01f);
            _scenery.SetActive(t < 0.01f);
            transform.position = _home + transform.TransformDirection(_separatedOffset) * t;
        }

        private void FrameShip()
        {
            var size = Mathf.Lerp(_size, _separatedSize, Mathf.SmoothStep(0, 1, _separation));
            _camera.orthographicSize = size * _zoom * Mathf.Max(1f, 1.6f / _camera.aspect);
            var height = 2.01f * _camera.orthographicSize;
            _sky.localScale = new Vector3(height * _camera.aspect, height, 1);
        }
    }
}
