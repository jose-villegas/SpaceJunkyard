using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Workshop
{
    // Local authoring preview. Only this bridge owns the camera, input and transient Unity mesh.
    [RequireComponent(typeof(Camera), typeof(UIDocument))]
    internal sealed partial class ClayWorkshop : MonoBehaviour
    {
        private const int MostPieces = 15;

        [SerializeField] private MeshFilter _shell;
        [SerializeField] private Transform _sky;
        [SerializeField] private Vector3 _booster = new(0.55f, -0.13f, 1.84f);
        [SerializeField, Range(0.05f, ClaySurface.MaxBlend)] private float _blend = 0.48f;

        private Camera _camera;
        private VisualElement _hud;
        private Label _status;
        private Mesh _mesh;
        private ClaySurface _surface;
        private ClayField _field;
        private Quaternion _oblique;
        private float _size;
        private float _zoom;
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
            _surface = new ClaySurface(_shell.GetComponent<MeshRenderer>());
            _mesh = new Mesh { name = "Clay surface", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _shell.sharedMesh = _mesh;
        }

        private void Start()
        {
            _hud = GetComponent<UIDocument>().rootVisualElement;
            _status = _hud.Q<Label>("status");
            if (!Quality.YardEdges.Value)
            {
                _camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.None;
            }
            if (Quality.Phone && (Application.isMobilePlatform || Touchscreen.current != null))
            {
                ShowTouchControls();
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
                _status.text = $"{mode}    /    {_field.Pieces.Length} of {MostPieces} pieces";
            }
            _dirty = _surface.Update(_mesh, _field, _dirty, _held >= 0 ? float.PositiveInfinity : ClaySurface.Rest);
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
            Add(ShipClay.Booster, _booster);
            Add(ShipClay.Booster, Vector3.Scale(_booster, new Vector3(1, 1, -1)));
            _held = -1;
            _overhead = false;
            _zoom = 1;
            if (_toolbar != null)
            {
                ArmTool(TouchTool.Move);
            }
        }

        private void ReadKeys(Keyboard keys)
        {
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
            var rotation = _overhead ? Quaternion.Euler(90, 0, 0) : _oblique;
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

            _zoom = Mathf.Clamp(_zoom - wheel * 0.08f, 0.52f, 1.35f);
            if (keys != null && keys.digit1Key.wasPressedThisFrame)
            {
                Add(ShipClay.Booster, Project(ray));
            }
            if (keys != null && keys.digit2Key.wasPressedThisFrame)
            {
                Add(ShipClay.Tank, Project(ray));
            }
        }

        private static Vector3 Project(Ray ray)
        {
            return ray.GetPoint(-ray.origin.y / ray.direction.y);
        }

        private void Add(string id, float3 position)
        {
            if (_field.Pieces.Length < MostPieces && PartLibrary.TryFind(id, out var part))
            {
                _field.Pieces.Add(new ClayPiece
                {
                    Center = Constrain(position), Part = part, Rotation = quaternion.identity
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
                var depth = ShipClay.March(ray, piece.Distance, nearest);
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
