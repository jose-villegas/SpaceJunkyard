using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Local authoring preview. Only this bridge owns the camera, input and transient Unity mesh.
    [RequireComponent(typeof(Camera), typeof(UIDocument))]
    internal sealed partial class ClayWorkshop : MonoBehaviour
    {
        [SerializeField] private MeshFilter _shell;
        [SerializeField] private ClayProjection _projection;
        [SerializeField] private Transform _sky;
        [SerializeField] private Vector3 _booster = new(0.55f, -0.13f, 1.84f);
        [SerializeField, Range(0.05f, ClaySurface.MaxBlend)] private float _blend = 0.48f;

        private Camera _camera;
        private VisualElement _hud;
        private Label _status;
        private Label _lod;
        private Mesh _mesh;
        private ClaySurface _surface;
        private ClayField _field;
        private Quaternion _oblique;
        private float _size;
        private float _zoom;
        private float _yaw;
        private bool _overhead;
        private bool _dirty;
        private int _held;
        private int _displayCount = -1;
        private float _displayBlend;
        private Vector3 _grabOffset;

        private float Blend => Mathf.Clamp(_blend, 0.05f, ClaySurface.MaxBlend);

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _size = _camera.orthographicSize;
            _oblique = transform.rotation;
            if (_projection != null)
            {
                return;
            }
            _surface = new ClaySurface();
            _mesh = new Mesh { name = "Clay surface", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _shell.sharedMesh = _mesh;
        }

        private void Start()
        {
            _hud = GetComponent<UIDocument>().rootVisualElement;
            _status = _hud.Q<Label>("status");
            if (_projection != null)
            {
                _lod = _hud.Q<Label>("projection");
                _lod.style.display = DisplayStyle.Flex;
                _hud.Q<Label>("navigation").style.display = DisplayStyle.Flex;
            }
            if (ClayProjection.Mobile)
            {
                var data = _camera.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = false;
                data.antialiasing = AntialiasingMode.None;
                if (Application.isMobilePlatform || Touchscreen.current != null)
                {
                    ShowTouchControls();
                }
            }
            ResetLayout();
        }

        private void Update()
        {
            if (Keyboard.current != null)
            {
                ReadKeys(Keyboard.current);
            }
            FrameShip();
            if (_toolbar != null)
            {
                ReadTouches(Touchscreen.current);
            }
            else if (Mouse.current != null)
            {
                Edit(Mouse.current, Keyboard.current);
            }
            if (_displayCount != _field.Pieces.Length || _displayBlend != _field.Blend)
            {
                _displayCount = _field.Pieces.Length;
                _displayBlend = _field.Blend;
                var mode = _field.Blend > 0 ? "Soft blend" : "Hard union";
                _status.text = $"{mode}    /    {_field.Pieces.Length} of {ClayField.MaxPieces} pieces";
            }
            if (_projection != null)
            {
                _projection.Render(_camera, _field, _dirty, _held >= 0, _lod);
                _dirty = false;
            }
            else
            {
                _dirty = _surface.Update(_mesh, _field, _dirty);
            }
        }

        private void OnDestroy()
        {
            _toolbar?.RemoveFromHierarchy();
            _surface?.Dispose();
            Destroy(_mesh);
        }

        private void ResetLayout()
        {
            _field = new ClayField { Blend = Blend };
            Add(ClayShape.Booster, _booster);
            Add(ClayShape.Booster, Vector3.Scale(_booster, new Vector3(1, 1, -1)));
            _held = -1;
            _overhead = false;
            _zoom = 1;
            _yaw = 0;
            if (_projection != null)
            {
                _projection.ResetPanels();
            }
            if (_toolbar != null)
            {
                ArmTool(TouchTool.Move);
                if (_projection != null)
                {
                    // Start close enough to select parts with a thumb.
                    FrameOverhead(26);
                }
            }
        }

        private void ReadKeys(Keyboard keys)
        {
            if (_projection != null)
            {
                _yaw += (keys.rightArrowKey.ReadValue() - keys.leftArrowKey.ReadValue()) * 75 * Time.unscaledDeltaTime;
                if (keys.pKey.wasPressedThisFrame)
                {
                    _projection.TogglePanels();
                }
                if (keys.gKey.wasPressedThisFrame)
                {
                    // Convert SampleScene's 60° field of view to unscaled ship coordinates.
                    FrameOverhead(34 * Mathf.Tan(30 * Mathf.Deg2Rad) / 0.245f);
                }
            }
            if (keys.rKey.wasPressedThisFrame)
            {
                ResetLayout();
            }
            if (keys.spaceKey.wasPressedThisFrame)
            {
                ToggleBlend();
            }
            if (keys.tKey.wasPressedThisFrame)
            {
                ToggleView();
            }
            if (keys.hKey.wasPressedThisFrame)
            {
                _hud.visible = !_hud.visible;
            }
        }

        private void FrameOverhead(float halfHeight)
        {
            _zoom = halfHeight / (_size * AspectCorrection());
            _yaw = 0;
            _overhead = true;
            _held = -1;
        }

        private void ToggleBlend()
        {
            _field.Blend = _field.Blend > 0 ? 0 : Blend;
            _dirty = true;
        }

        private void ToggleView()
        {
            _overhead = !_overhead;
            _held = -1;
        }

        private void FrameShip()
        {
            var rotation = Quaternion.Euler(0, _yaw, 0) * (_overhead ? Quaternion.Euler(90, 0, 0) : _oblique);
            var center = _overhead ? Vector3.zero : Vector3.up * 0.26f;
            transform.SetPositionAndRotation(center - rotation * Vector3.forward * 20, rotation);
            var size = _size * _zoom * AspectCorrection();
            _camera.orthographicSize = size;
            _sky.localScale = new Vector3(_camera.aspect, 1, 1) * (2.01f * size);
        }

        private float AspectCorrection()
        {
            return Mathf.Max(1, 1.55f / _camera.aspect);
        }

        private void Edit(Mouse mouse, Keyboard keys)
        {
            var ray = _camera.ScreenPointToRay(mouse.position.ReadValue());
            var wheel = Mathf.Clamp(mouse.scroll.ReadValue().y, -1, 1);
            if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)
            {
                Select(ray, mouse.rightButton.wasPressedThisFrame);
            }
            if (_held >= 0)
            {
                Move(ray, wheel);
                if (!mouse.leftButton.isPressed)
                {
                    _held = -1;
                }
                return;
            }

            _zoom = _projection != null
                ? Mathf.Clamp(_zoom * Mathf.Pow(0.8f, wheel), 0.52f, 24)
                : Mathf.Clamp(_zoom - wheel * 0.08f, 0.52f, 1.35f);
            if (keys != null && keys.digit1Key.wasPressedThisFrame)
            {
                Add(ClayShape.Booster, Project(ray));
            }
            if (keys != null && keys.digit2Key.wasPressedThisFrame)
            {
                Add(ClayShape.Tank, Project(ray));
            }
        }

        private static Vector3 Project(Ray ray)
        {
            return ray.GetPoint(-ray.origin.y / ray.direction.y);
        }

        private void Add(ClayShape shape, float3 position)
        {
            if (_field.Pieces.Length < ClayField.MaxPieces)
            {
                _field.Pieces.Add(new ClayPiece
                {
                    Center = Constrain(position), Shape = shape, Rotation = quaternion.identity
                });
                _dirty = true;
            }
        }

        private void Select(Ray ray, bool remove)
        {
            _held = -1;
            var nearest = _camera.farClipPlane;
            for (var i = 0; i < _field.Pieces.Length; i++)
            {
                var piece = _field.Pieces[i];
                var depth = Hit(ray, piece, nearest);
                if (depth < nearest)
                {
                    nearest = depth;
                    _held = i;
                }
            }
            if (_held < 0)
            {
                return;
            }
            if (remove)
            {
                _field.Pieces.RemoveAt(_held);
                _held = -1;
                _dirty = true;
                return;
            }
            _grabOffset = (Vector3)_field.Pieces[_held].Center - Project(ray);
        }

        private static float Hit(Ray ray, ClayPiece piece, float limit)
        {
            var depth = 0f;
            for (var step = 0; step < 48 && depth < limit; step++)
            {
                var distance = piece.Distance(ray.GetPoint(depth));
                if (distance < 0.003f)
                {
                    return depth;
                }
                depth += distance;
            }
            return limit;
        }

        private void Move(Ray ray, float wheel)
        {
            var piece = _field.Pieces[_held];
            var position = Project(ray) + _grabOffset;
            position.y = piece.Center.y + wheel * 0.1f;
            var center = Constrain(position);
            if (math.distancesq(center, piece.Center) > 0.000001f)
            {
                piece.Center = center;
                _field.Pieces[_held] = piece;
                _dirty = true;
            }
        }

        private static float3 Constrain(float3 point)
        {
            return math.clamp(point, -ClaySurface.Travel, ClaySurface.Travel);
        }
    }
}
