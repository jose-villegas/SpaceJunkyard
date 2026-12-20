using System.Collections.Generic;
using System.IO;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Bridges one draft to the clay surface, the camera and the panels. It never spends money or starts a flight.
    [RequireComponent(typeof(Camera), typeof(UIDocument))]
    internal sealed partial class Shipyard : MonoBehaviour
    {
        // Where extra modules land when tapped. Each spot touches the bare hull.
        private static readonly Vector3[] SpareSpots =
        {
            new(-1.25f, -0.2f, 1.55f), new(-1.25f, -0.2f, -1.55f), new(0.55f, -0.13f, 1.84f), new(0.55f, -0.13f, -1.84f)
        };

        [SerializeField] private MeshFilter _shell;
        [SerializeField] private Transform _sky;
        [SerializeField] private ShipCatalog _catalog;
        [SerializeField] private TextAsset _reference;
        [SerializeField] private GameObject _wingsPrefab;
        [SerializeField, Min(0)] private int _funds = 1000;

        private readonly List<Transform> _wings = new();
        private Camera _camera;
        private Mesh _mesh;
        private ClaySurface _surface;
        private ClayField _field;
        private ShipDraft _draft;
        private ShipBlueprint _example;
        private ShipyardHud _hud;
        private float _size;
        private float _zoom = 1;
        private float _yaw;
        private float _pitch;
        private bool _dirty = true;

        internal ShipDraft Draft => _draft;
        internal string DraftPath { get; set; }

        private void Awake()
        {
            DraftPath = Path.Combine(Application.persistentDataPath, "Ships", "draft.json");
            _camera = GetComponent<Camera>();
            _size = _camera.orthographicSize;
            _pitch = transform.eulerAngles.x;
            _yaw = transform.eulerAngles.y;
            if (!ShipBlueprintFile.TryParse(_reference.text, _catalog, out _example, out var error))
            {
                Debug.LogError($"{_reference.name}: {error}", this);
            }
            _surface = new ClaySurface();
            _mesh = new Mesh { name = "Yard clay", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _shell.sharedMesh = _mesh;
            if (ClayProjection.Mobile)
            {
                var data = _camera.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = false;
                data.antialiasing = AntialiasingMode.None;
            }
        }

        private void Start()
        {
            _hud = new ShipyardHud(GetComponent<UIDocument>().rootVisualElement, _catalog, _funds);
            _draft = new ShipDraft(_catalog, _hud.DefaultName);
            _hud.Tapped += AddAtFreeSpot;
            _hud.DraggedOut += TakeFromTray;
            _hud.Renamed += Rename;
            _hud.On("remove", RemoveSelected);
            _hud.On("blend", ToggleBlend);
            _hud.On("undo", Undo);
            _hud.On("reset", ResetDraft);
            _hud.On("example", LoadExample);
            _hud.On("save", Save);
            _hud.On("open", Open);
            ListenForHands();
            Refresh();
        }

        private void Update()
        {
            FrameShip();
            _dirty = _surface.Update(_mesh, _field, _dirty);
            ShowTag();
        }

        private void OnDestroy()
        {
            _hud?.Dispose();
            _surface?.Dispose();
            Destroy(_mesh);
        }

        private void FrameShip()
        {
            var rotation = Quaternion.Euler(_pitch, _yaw, 0);
            transform.SetPositionAndRotation(Vector3.up * 0.26f - rotation * Vector3.forward * 20, rotation);
            // Narrow screens zoom out to keep the ship between the side panels.
            var size = _zoom * Mathf.Max(_size, 7 / _camera.aspect);
            _camera.orthographicSize = size;
            _sky.localScale = new Vector3(_camera.aspect, 1, 1) * (2.01f * size);
        }

        private void Refresh()
        {
            if (_selected >= _draft.Blueprint.Parts.Count)
            {
                _selected = -1;
            }
            Reshape();
            _hud.Show(_draft, _selected >= 0);
        }

        // Dragging changes only the shape. Prices and capabilities follow the module list.
        private void Reshape()
        {
            var field = ShipClay.Build(_draft.Blueprint);
            // A rebuild already waiting for the workers must still happen.
            _dirty |= field.Blend != _field.Blend || field.Pieces != _field.Pieces;
            _field = field;
            var count = 0;
            foreach (var part in _draft.Blueprint.Parts)
            {
                if (part.Id != ShipClay.Wings)
                {
                    continue;
                }
                if (count == _wings.Count)
                {
                    // The prefab is authored around the hull. Hang it from the point where the module attaches.
                    var mount = new GameObject("Wing mount").transform;
                    mount.SetParent(_shell.transform.parent, false);
                    Instantiate(_wingsPrefab, mount).transform.localPosition = -WingRoot();
                    _wings.Add(mount);
                }
                _wings[count].gameObject.SetActive(true);
                _wings[count].SetLocalPositionAndRotation(part.Position, part.Rotation);
                count++;
            }
            for (; count < _wings.Count; count++)
            {
                _wings[count].gameObject.SetActive(false);
            }
        }

        private Vector3 WingRoot()
        {
            var root = _wingsPrefab.transform.GetChild(0).localPosition;
            return new Vector3(root.x, root.y, 0);
        }

        // Another finger may still hold a part. Every edit finishes that drag first, as its own undo step.
        private void AddAtFreeSpot(string id)
        {
            LetGo();
            if (!_draft.TryAdd(id, FreeSpot(id)))
            {
                _hud.NotifyFull();
                return;
            }
            _selected = _draft.Blueprint.Parts.Count - 1;
            Refresh();
        }

        // Prefer where Mochi carries the same kind of module.
        private Vector3 FreeSpot(string id)
        {
            var kind = id[..(id.IndexOf('.') + 1)];
            if (_example != null)
            {
                foreach (var part in _example.Parts)
                {
                    if (part.Id.StartsWith(kind) && IsFree(part.Position))
                    {
                        return part.Position;
                    }
                }
            }
            foreach (var spot in SpareSpots)
            {
                if (IsFree(spot))
                {
                    return spot;
                }
            }
            return SpareSpots[0];
        }

        private bool IsFree(Vector3 spot)
        {
            foreach (var part in _draft.Blueprint.Parts)
            {
                if (Vector3.Distance(part.Position, spot) < 0.5f)
                {
                    return false;
                }
            }
            return true;
        }

        private void Rename(string name)
        {
            LetGo();
            _draft.Rename(name);
            Refresh();
        }

        private void RemoveSelected()
        {
            LetGo();
            if (_selected >= 0)
            {
                _draft.Remove(_selected);
                _selected = -1;
                Refresh();
            }
        }

        private void ToggleBlend()
        {
            LetGo();
            _draft.ToggleBlend();
            Refresh();
        }

        private void Undo()
        {
            LetGo();
            _draft.Undo();
            _selected = -1;
            Refresh();
        }

        private void ResetDraft()
        {
            LetGo();
            _draft.Reset();
            _selected = -1;
            Refresh();
        }

        private void LoadExample()
        {
            if (_example != null)
            {
                // The draft edits its blueprint in place, so never hand out the shared example.
                Replace(JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_example)));
            }
        }

        private void Replace(ShipBlueprint blueprint)
        {
            LetGo();
            _draft.Load(blueprint);
            _selected = -1;
            Refresh();
        }

        private void Save()
        {
            LetGo();
            if (ShipBlueprintFile.TrySave(DraftPath, _draft.Blueprint, _catalog, out var error))
            {
                _hud.Notify("yard.saved", false);
                return;
            }
            Debug.LogWarning($"Could not save the draft: {error}", this);
            _hud.Notify("yard.saveFailed", true);
        }

        private void Open()
        {
            LetGo();
            if (!File.Exists(DraftPath))
            {
                _hud.Notify("yard.noDraft", true);
                return;
            }
            if (ShipBlueprintFile.TryLoad(DraftPath, _catalog, out var blueprint, out var error))
            {
                Replace(blueprint);
                return;
            }
            // The design on the bench stays as it was.
            Debug.LogWarning($"Could not open the draft: {error}", this);
            _hud.Notify("yard.openFailed", true);
        }
    }
}
