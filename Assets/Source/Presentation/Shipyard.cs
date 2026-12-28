using System.Collections.Generic;
using System.IO;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Bridges one draft to the clay surface, the camera and the panels, then sends the finished ship to orbit.
    [RequireComponent(typeof(Camera), typeof(UIDocument))]
    internal sealed partial class Shipyard : MonoBehaviour
    {
        // How far the camera is from the middle of the ship.
        private const float Away = 20;
        // The height of parts that sit under the middle of the hull.
        private const float Underneath = -1.15f;

        // The ship turns around this point.
        internal static readonly Vector3 Middle = Vector3.up * 0.26f;

        // Where extra modules land when tapped. Each spot touches the bare hull.
        private static readonly Vector3[] SpareSpots =
        {
            new(-1.25f, -0.2f, 1.55f), new(-1.25f, -0.2f, -1.55f), new(0.55f, -0.13f, 1.84f), new(0.55f, -0.13f, -1.84f),
            new(0.55f, Underneath, 0), new(-1.2f, Underneath, 0), new(1.3f, -1.1f, 0), new(-0.3f, -0.95f, 0.95f),
            new(-0.3f, -0.95f, -0.95f), new(0.95f, -0.95f, 0.95f), new(0.95f, -0.95f, -0.95f)
        };

        [SerializeField] private MeshFilter _shell;
        [SerializeField] private Transform _sky;
        [SerializeField] private MeshRenderer _dockPicture;
        [SerializeField] private ShipCatalog _catalog;
        [SerializeField] private TextAsset _reference;
        [SerializeField] private GameObject _wingPrefab;
        [SerializeField] private Material _handleClay;
        [SerializeField] private Economy _economy;

        private readonly List<Transform> _wings = new();
        private Camera _camera;
        private Mesh _mesh;
        private ClaySurface _surface;
        private ClayField _field;
        private ShipDraft _draft;
        private ShipBlueprint _example;
        private ShipyardHud _hud;
        private ClayTouch _touch;
        private ShipInspection _inspection;
        private ShipCheck _check;
        // Revision of the draft that the inspection is about.
        private int _inspected = -1;
        // Revision that the running check started with. Later edits wait for it to end and then share one new check.
        private int _checked = -1;
        private YardBudget _budget;
        private float _size;
        // Half the height of the view before zooming.
        private float _view;
        private float _zoom = 1;
        // The camera stands still and the ship turns, so the light stays with the room. Everything about the ship is worked
        // out as if it was the other way around: how far around and above it the eye is, and where.
        private float _yaw;
        private float _pitch;
        private Pose _eye = Pose.identity;
        // The view that the yard opens with, from how far above and around: the dock's own, so that the ship stands level.
        // And the way the camera always looks.
        private Vector2 _opening;
        private Quaternion _usual;
        // On the way back to it.
        private bool _returning;
        private Transform _ship;
        private YardDock _dock;
        // Handles and the like, which hang on the ship and are no part of it.
        private Transform[] _guides;
        // What the eye looks at and turns around. The middle of the hull, until the player looks elsewhere.
        private Vector3 _pivot = Middle;
        // Where on the screen the pivot shows: the middle of the bench, in halves of the screen's height from the middle of
        // the screen, with up as positive.
        private Vector2 _aim;
        // The views that show the ship and the whole build area, and the design, angle and layout they were made for.
        private float _room;
        private float _farthest;
        private (int Revision, float Pitch, float Yaw, int Layout) _roomFor = (-1, 0, 0, -1);
        private bool _dirty = true;
        // Launch was pressed, but the design is still being checked.
        private bool _launching;
        // The design passed, and leaves as soon as its clay is built, whole or lighter.
        private bool _departing;
        // The design as a key press left it. While it stays so, another press may follow as the key repeats.
        private int _nudged = -1;
        // The saved design did not open. The player has not seen the ship that the next save would replace.
        private bool _unseen;
        private bool _launched;
        private bool _leaving;

        // Nothing can be bought any more, or not until the habitat answers.
        private bool Closed => _launched || _leaving || _request != Entity.Null;
        // The player looks elsewhere than the hull, and frames the ship by hand.
        private bool Panned => _pivot != Middle;
        internal ShipDraft Draft => _draft;
        internal bool Checking => _check.Running;
        // Nothing left to check, and the yard shows the lighter clay of the latest edit, or the ship left: its lighter clay
        // follows it.
        internal bool Settled => !_check.Running && !_dirty && (_surface.Light || _launched);
        internal string DraftPath { get; set; }

        private void Awake()
        {
            DraftPath = Path.Combine(Application.persistentDataPath, "Ships", "draft.json");
            GameStore.Catalog = _catalog;
            _camera = GetComponent<Camera>();
            _size = _view = _camera.orthographicSize;
            _usual = Quaternion.Euler(transform.eulerAngles.x, transform.eulerAngles.y, 0);
            _opening = new Vector2(YardDock.Pitch, YardDock.Yaw);
            (_pitch, _yaw) = (_opening.x, _opening.y);
            _dock = new YardDock(_dockPicture, _usual);
            _ship = _shell.transform.parent;
            if (!ShipBlueprintFile.TryParse(_reference.text, _catalog, out _example, out var error))
            {
                Debug.LogError($"{_reference.name}: {error}", this);
            }
            _surface = new ClaySurface(_shell.GetComponent<MeshRenderer>());
            _mesh = new Mesh { name = "Yard clay", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _shell.sharedMesh = _mesh;
            if (!Quality.YardEdges.Value)
            {
                _camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.None;
            }
        }

        private void Start()
        {
            FindDock();
            _budget = ReadBudget();
            _hud = new ShipyardHud(GetComponent<UIDocument>().rootVisualElement, _catalog, _budget);
            _draft = StartDraft();
            if (Refitting)
            {
                _hud.ShowRefit(_draft.Specs);
            }
            _hud.Tapped += AddAtFreeSpot;
            _hud.DraggedOut += TakeFromTray;
            _hud.Renamed += Rename;
            _hud.On("remove", RemoveSelected);
            _hud.On("blend", ToggleJoin);
            _hud.On("undo", Undo);
            // Reset asks first, with nothing left in hand.
            _hud.On("reset", AskReset);
            _hud.On("save", Save);
            _hud.On("open", ListDesigns);
            _hud.On("design-mochi", LoadExample);
            _hud.Opened += Open;
            _hud.Deleting += AskDelete;
            _hud.On("launch", Launch);
            _hud.On("cancel", Leave);
            _gizmo = new YardGizmo(_handleClay, _ship);
            MoveToYard(_gizmo.Root);
            _ghost = new PanelGhost(_ghostClay, _shell);
            MoveToYard(_ghost.Root);
            _guides = new[] { _ghost.Root.transform, _gizmo.Root.transform };
            ListenForHands();
            Refresh();
            _touch = new ClayTouch(GetComponent<UIDocument>().rootVisualElement, gameObject.scene);
            GameSound.StartAmbience();
            EnterCheats();
        }

        private void Update()
        {
            FinishCheck();
            FollowTwo(Time.unscaledDeltaTime);
            TurnBack();
            MakeRoom();
            FrameShip();
            Slide();
            AimGizmo();
            // A part in hand may move again any moment, and so may one nudged with a key. Anything else is done.
            var rest = _holding ? float.PositiveInfinity : _nudged == _draft.Revision && !_departing ? ClaySurface.Rest : 0;
            _dirty = _surface.Update(_mesh, _field, _dirty, rest);
            Depart();
            ShowPanelSpace(Time.unscaledTime, Time.unscaledDeltaTime);
            ShowTag(Time.unscaledDeltaTime);
            AwaitRefit();
        }

        // A finger may have turned the ship since the update.
        private void LateUpdate()
        {
            _ghost.Place();
            _dock.Follow(_field, _draft.Blueprint, _draft.Revision, _pitch, _holding, Time.unscaledDeltaTime);
            _dock.Cast(_ship, _guides, _draft.Blueprint, new Vector2(_pitch, _yaw), _draft.Revision, _surface.Drawings);
        }

        private void OnDestroy()
        {
            try
            {
                CleanUp();
            }
            finally
            {
                // It may have changed the project's settings, whatever else goes wrong.
                _dock?.Dispose();
            }
        }

        private void CleanUp()
        {
            LeaveCheats();
            var sold = Undock();
            _check.Dispose();
            _carry.Dispose();
            _hud?.Dispose();
            _touch?.Dispose();
            if (sold)
            {
                _surface?.HandOff(_mesh);
            }
            _surface?.Dispose();
            _gizmo?.Dispose();
            _ghost?.Dispose();
            if (!sold)
            {
                Destroy(_mesh);
            }
        }

        // Draws back until every part is clear of the controls. Never while a part is held, or it would slide out from
        // under the finger. Looking elsewhere, the player frames the ship: the view still comes closer, but only draws
        // back once it looks at the hull again.
        private void MakeRoom()
        {
            if (_holding)
            {
                return;
            }
            // A folded panel in the compact layout leaves the bench to one side of the screen. The ship goes with it.
            var free = _hud.FreeSpace();
            var aim = _hud.Compact && free.width > 0 && free.height > 0 ? free.center : Vector2.zero;
            _aim = Vector2.MoveTowards(_aim, aim, 4 * Time.unscaledDeltaTime);
            var key = (_draft.Revision, _pitch, _yaw, _hud.Layout);
            if (key != _roomFor)
            {
                _roomFor = key;
                var rotation = Quaternion.Euler(_pitch, _yaw, 0);
                // Measured from the middle of the bench.
                free.position -= aim;
                var parts = PartsInView(_draft.Blueprint, rotation);
                var area = AreaInView(rotation);
                var bounds = Rect.MinMaxRect(Mathf.Min(parts.xMin, area.xMin), Mathf.Min(parts.yMin, area.yMin),
                    Mathf.Max(parts.xMax, area.xMax), Mathf.Max(parts.yMax, area.yMax));
                _room = ViewFor(parts, free);
                // A part can reach a little beyond the area.
                _farthest = ViewFor(bounds, free);
            }
            var usual = UsualView();
            var view = Mathf.Max(usual, _room);
            var goal = Panned ? Mathf.Min(view, _view) : view;
            // A view twice as large travels twice as fast, so drawing back takes as long at any size.
            _view = Mathf.MoveTowards(Mathf.Max(_view, usual), goal, 4 * Mathf.Max(1, goal / usual) * Time.unscaledDeltaTime);
        }

        // Half the height of a view that shows the ship within the free space. The ship is measured in units of the yard,
        // the free space in halves of the screen's height, and both from the middle of the screen.
        internal static float ViewFor(Rect ship, Rect free)
        {
            // Before the first layout nothing is known about the space, not even that it has a middle.
            if (!(free.xMin < 0 && free.xMax > 0 && free.yMin < 0 && free.yMax > 0))
            {
                return 0;
            }
            return Mathf.Max(Mathf.Max(ship.xMin / free.xMin, ship.xMax / free.xMax),
                Mathf.Max(ship.yMin / free.yMin, ship.yMax / free.yMax));
        }

        // The box around all parts as an eye turned this way sees them, from the middle. Of the hull only the
        // antenna can come close to the edge of a view, seen from the side, so the rest counts only if asked for. Soft parts melt
        // into seams that swell past them.
        internal static Rect PartsInView(ShipBlueprint blueprint, Quaternion rotation, bool hull = false)
        {
            var (right, up) = (rotation * Vector3.right, rotation * Vector3.up);
            var soft = 0;
            foreach (var part in blueprint.Parts)
            {
                soft += Melts(part) ? 1 : 0;
            }
            // The hull melts first.
            var seam = Swell(soft + 1, blueprint.Blend);
            var antenna = ShipSolid.AntennaBounds;
            var tip = (Vector3)antenna.Piece.Center - Middle;
            var thick = (Vector3)antenna.Block.xyz + Vector3.one * antenna.Block.w;
            var top = new float2(Vector3.Dot(tip, right), Vector3.Dot(tip, up));
            var around = new float2(Vector3.Dot(thick, Abs(right)), Vector3.Dot(thick, Abs(up)));
            var low = math.min(float2.zero, top - around);
            var high = math.max(float2.zero, top + around);
            foreach (var part in blueprint.Parts)
            {
                if (hull || part.Id != ShipClay.Hull)
                {
                    var swell = Melts(part) || part.Id == ShipClay.Hull ? seam : 0;
                    var across = ShipClay.Span(part, right) - Vector3.Dot(Middle, right);
                    var along = ShipClay.Span(part, up) - Vector3.Dot(Middle, up);
                    low = math.min(low, new float2(across.x, along.x) - swell);
                    high = math.max(high, new float2(across.y, along.y) + swell);
                }
            }
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        private static bool Melts(ShipPart part)
        {
            return part.Id != ShipClay.Hull && part.Join == ClayJoin.Soft;
        }

        // How far this many soft pieces, melted one after another, swell past the nearest of them at most. That is when
        // they all lie in one place, each melt adding less than the one before, and it never reaches the blend.
        internal static float Swell(int soft, float blend)
        {
            var swell = 0f;
            for (var i = 1; i < soft && blend > 0; i++)
            {
                var left = 1 - swell / blend;
                swell += left * left * blend / 4;
            }
            return swell;
        }

        // The box around the build area, as far as a part can reach beyond it, as an eye turned this way sees it.
        private static Rect AreaInView(Quaternion rotation)
        {
            var (right, up) = (rotation * Vector3.right, rotation * Vector3.up);
            Vector3 corner = (float3)ShipBlueprint.Reach + ClaySurface.Farthest;
            var across = Vector3.Dot(Abs(right), corner);
            var along = Vector3.Dot(Abs(up), corner);
            var middle = new Vector2(Vector3.Dot(Middle, right), Vector3.Dot(Middle, up));
            return Rect.MinMaxRect(-across - middle.x, -along - middle.y, across - middle.x, along - middle.y);
        }

        private static Vector3 Abs(Vector3 v)
        {
            return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        }

        // Narrow screens need more to keep the ship between the side panels.
        private float UsualView()
        {
            return Mathf.Max(_size, 7 / _camera.aspect);
        }

        // Half the height of the view before zooming.
        private float Unzoomed()
        {
            return Mathf.Max(_view, UsualView());
        }

        // How far the view may look. Zoomed out beyond half the farthest view, the part of the area it may look at closes in
        // on the middle, smoothly and the same way along both sides, until the farthest view looks at the middle and shows
        // the whole area and every part.
        private Vector3 Roam()
        {
            return ShipBlueprint.Reach * YardView.Roam(_zoom / FarthestZoom());
        }

        // Zoomed out as far as it goes, the whole build area is in sight.
        private float FarthestZoom()
        {
            return Mathf.Max(1, _farthest / Unzoomed());
        }

        // A held part stays under the finger, so the view keeps its size until it is dropped, whatever the screen does.
        private void FrameShip()
        {
            if (!_holding)
            {
                _zoom = Mathf.Clamp(_zoom, ClosestZoom, FarthestZoom());
                var size = _zoom * Unzoomed();
                _camera.orthographicSize = size;
                _sky.localScale = new Vector3(_camera.aspect, 1, 1) * (2.01f * size);
            }
            var view = Quaternion.Euler(_pitch, _yaw, 0);
            _pivot = YardView.Keep(_pivot, view, Middle, Roam());
            // The camera only shifts, and the ship turns around its middle, which stands where it was built.
            var from = Quaternion.Inverse(view) * (_pivot - Middle) - (Vector3)(_aim * _camera.orthographicSize);
            from.z = -Away;
            _eye = new Pose(Middle + view * from, view);
            var camera = new Pose(Middle + _usual * from, _usual);
            transform.SetPositionAndRotation(camera.position, camera.rotation);
            var ship = YardView.Ship(camera, _eye);
            _ship.SetPositionAndRotation(ship.position, ship.rotation);
        }

        private void Refresh()
        {
            if (_selected >= _draft.Blueprint.Parts.Count)
            {
                _selected = -1;
            }
            Reshape();
            Inspect();
        }

        private void Inspect()
        {
            // Camera moves and selection end up here too. Only a changed design needs another look.
            if (_draft.Revision != _inspected)
            {
                _inspected = _draft.Revision;
                _inspection = ShipInspection.Of(_draft.Specs, _budget);
                // A launch that waits is about another design.
                _launching = _departing = false;
                StartCheck();
            }
            _hud.Show(_draft, _inspection, _selected, _holding);
        }

        // Never lets more than one run. One about an older design gives up early, and the next starts once it has ended.
        private void StartCheck()
        {
            if (!_check.Running || _check.Done)
            {
                _check.Dispose();
                _check = new ShipCheck(_draft.Blueprint, _catalog);
                _checked = _draft.Revision;
            }
            else if (_checked != _draft.Revision)
            {
                _check.Stop();
            }
        }

        private void FinishCheck()
        {
            // A held part changes the design without a new check until it is dropped.
            if (_holding || !_check.Done)
            {
                return;
            }
            if (_draft.Revision != _inspected)
            {
                // Never judge a design by the check of another.
                Inspect();
                return;
            }
            if (_checked != _inspected)
            {
                StartCheck();
                return;
            }
            _check.Finish(_draft.Blueprint, ref _inspection);
            _draft.Balance(_inspection.Balance);
            _inspection.Judge(_draft.Specs, Refitting ? _tank : null, _cells, ShipClay.FlightReach(_field));
            _hud.Judge(_draft, _inspection);
            if (_launching)
            {
                _launching = false;
                TakeOff();
            }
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
                if (!ShipClay.TryMount(part, out var mast))
                {
                    continue;
                }
                if (count == _wings.Count)
                {
                    var wing = Instantiate(_wingPrefab, _ship).transform;
                    MoveToYard(wing.gameObject);
                    _wings.Add(wing);
                }
                _wings[count].gameObject.SetActive(true);
                ShipClay.Hang(_wings[count], mast);
                count++;
            }
            for (; count < _wings.Count; count++)
            {
                _wings[count].gameObject.SetActive(false);
            }
        }

        // Another finger may still hold a part. Every edit finishes that drag first, as its own undo step.
        private void AddAtFreeSpot(string id)
        {
            LetGo();
            var pose = FreeSpot(id);
            if (!_draft.TryAdd(id, pose.position, pose.rotation))
            {
                _hud.NotifyFull();
                return;
            }
            _selected = _draft.Blueprint.Parts.Count - 1;
            GameSound.Act(GameSound.Book.Place);
            Refresh();
        }

        private Pose FreeSpot(string id)
        {
            return FreeSpot(_catalog, id, _draft.Blueprint, _example, out _, true);
        }

        // Prefer where Mochi carries the same kind of module. Tried counts the spots that were looked at. With open wings, the
        // part keeps out of the way of all solar wings, unless something is in their way already.
        internal static Pose FreeSpot(ShipCatalog catalog, string id, ShipBlueprint ship, ShipBlueprint example, out int tried,
            bool openWings = false)
        {
            tried = 0;
            if (ship.Parts.Count >= ShipBlueprint.MaxParts)
            {
                // Nothing more fits, so it does not matter where.
                return Pose.identity;
            }
            var search = new SpotSearch(ship, id, openWings);
            if (example != null && catalog.TryFind(id, out var module))
            {
                foreach (var part in example.Parts)
                {
                    tried++;
                    if (catalog.TryFind(part.Id, out var other) && other.Kind == module.Kind && search.Fits(part.Position, out var pose))
                    {
                        return pose;
                    }
                }
            }
            foreach (var spot in SpareSpots)
            {
                tried++;
                if (search.Fits(spot, out var pose))
                {
                    return pose;
                }
            }
            var best = SpotOnHull(search, out var searched);
            tried += searched;
            return best;
        }

        // For the few ships that run out of good spots. The other parts cannot cover the hull, so there always is one. Only
        // the hull and a little around it are searched, however large the build area.
        private static Pose SpotOnHull(in SpotSearch search, out int tried)
        {
            tried = 0;
            var best = Pose.identity;
            var least = float.MaxValue;
            // The hull's outer half size, with room for a part half sunk into it. On the same grid as always.
            var half = ClayField.HullBlock.xyz + ClayField.HullBlock.w + 0.4f;
            var low = math.max(-(float3)ShipBlueprint.Reach, math.floor((ClayField.HullCenter - half) / 0.25f) * 0.25f);
            var high = math.min(ShipBlueprint.Reach, ClayField.HullCenter + half);
            for (var y = low.y; y <= high.y; y += 0.25f)
            {
                for (var x = low.x; x <= high.x; x += 0.25f)
                {
                    for (var z = low.z; z <= high.z; z += 0.25f)
                    {
                        var spot = new Vector3(x, y, z);
                        tried++;
                        // Half sunk into the clay, and not inside the flight deck.
                        var miss = math.abs(ShipSolid.Hull.Distance(spot)) + math.max(0, 0.5f - ShipSolid.Deck.Distance(spot));
                        if (miss >= least || !search.IsFree(spot, out var pose))
                        {
                            continue;
                        }
                        // In the way of a wing only if there is nowhere else.
                        miss += search.Crowds(spot, pose) ? 10 : 0;
                        if (miss < least)
                        {
                            (best, least) = (pose, miss);
                        }
                    }
                }
            }
            return best;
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
                GameSound.Act(GameSound.Book.Remove);
                Refresh();
            }
        }

        private void ToggleJoin()
        {
            LetGo();
            _draft.ToggleJoin(_selected);
            Refresh();
        }

        private void Undo()
        {
            LetGo();
            if (_draft.Undo())
            {
                _hud.ForgetVerdict();
            }
            _selected = -1;
            Refresh();
        }

        private void AskReset()
        {
            LetGo();
            _hud.Ask(new YardQuestion
            {
                Ask = "yard.resetAsk", Note = "yard.resetNote", Yes = "yard.reset", Agreed = ResetDraft
            });
        }

        private void ResetDraft()
        {
            LetGo();
            _draft.Reset();
            _hud.ForgetVerdict();
            _selected = -1;
            Refresh();
        }

        private void LoadExample()
        {
            if (_example != null)
            {
                // The draft edits its blueprint in place, so never hand out the shared example.
                var example = JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_example));
                // It has no opinion on parts that are still to come.
                example.Join = _draft.Blueprint.Join;
                Replace(example);
            }
        }

        private void Replace(ShipBlueprint blueprint)
        {
            LetGo();
            _draft.Load(blueprint);
            _hud.ForgetVerdict();
            _selected = -1;
            Refresh();
        }

        private void Launch()
        {
            if (Closed)
            {
                return;
            }
            _hud.CommitName();
            _hud.ShowVerdict();
            LetGo();
            Refresh();
            if (_check.Running)
            {
                // The last verdict is no answer to this press.
                _hud.ShowLatest();
                // The verdict speaks for the press that waits for it. Pressing again is only a tap.
                if (!_launching)
                {
                    GameSound.Await();
                }
                _launching = true;
                return;
            }
            TakeOff();
        }

        // The only place that spends money. A rejected design stays on the bench with the reasons next to it.
        private void TakeOff()
        {
            if (Closed)
            {
                return;
            }
            if (!_inspection.Ready)
            {
                _hud.ShowReasons();
                if (_inspection.WingsBlocked)
                {
                    ShowBlockedPanels();
                }
                GameSound.Act(GameSound.Book.Refuse);
                return;
            }
            // The yard keeps running while the whole clay of the last edit is put together. Nothing is paid until then, and
            // the leaving speaks for the press that waits for it.
            if (!_departing)
            {
                GameSound.Await();
            }
            _departing = true;
            Depart();
        }

        // Only the design that was judged leaves: nothing in hand, no check under way, no change since, and its clay built.
        // A change cancels the departure when it is looked at; a part picked up and put back unchanged does not. The
        // lighter clay follows the ship once made.
        private void Depart()
        {
            if (!_departing || _dirty || !_surface.Built || Closed || _holding || _check.Running ||
                _draft.Revision != _inspected)
            {
                return;
            }
            _departing = false;
            _surface.ShowBuilt(_mesh);
            if (Refitting)
            {
                SendRefit();
                return;
            }
            _launched = true;
            GameSound.Act(GameSound.Book.Launch);
            _hud.Lock(true);
            var specs = _draft.Specs;
            var launch = new ShipLaunch
            {
                Name = ShipName.From(_draft.Blueprint.Name), Specs = specs, Funds = _budget.Left(0)
            };
            ClayShipSystem.Send(Manager, launch, _draft.Blueprint, _mesh, Photograph());
            SceneManager.LoadSceneAsync("SampleScene");
        }

        // Whatever the player last looked at, every design is seen the same way.
        private Texture2D Photograph()
        {
            return ShipPicture.Take(_camera, _ship, _guides, _usual, Middle, PartsInView(_draft.Blueprint, _usual, true));
        }

        private void Save()
        {
            LetGo();
            var ask = false;
            AskBeforeSaving(ref ask);
            if (ask)
            {
                return;
            }
            if (ShipBlueprintFile.TrySave(DraftPath, _draft.Blueprint, _catalog, out var kept, out var error, _unseen))
            {
                _unseen = false;
                if (kept == null)
                {
                    _hud.Notify("yard.saved", MessageLevel.Info);
                }
                else
                {
                    Debug.LogWarning($"The last save could not be read and was kept as {kept}", this);
                    _hud.Notify("yard.savedKept", MessageLevel.Warning);
                    _hud.RevealVerdict();
                }
                return;
            }
            Debug.LogWarning($"Could not save the draft: {error}", this);
            _hud.Notify("yard.saveFailed", MessageLevel.Error);
        }

        // Mochi first, built in from the game and never written over, then the player's files: the design saved last and those
        // that saves kept. Save only ever writes the first of them.
        private void ListDesigns()
        {
            LetGo();
            FinishSave();
            var files = ShipFile.List(DraftPath, _catalog);
            _unseen |= files.Exists(file => !file.Kept && file.Fault == ShipFault.Busy);
            _hud.ShowDesigns(_example?.Name ?? "Mochi", files);
        }

        // A kept file opens like an example: saving still writes the player's own.
        private void Open(ShipFile file)
        {
            LetGo();
            if (ShipBlueprintFile.TryLoad(file.Path, _catalog, out var blueprint, out var error))
            {
                _unseen &= file.Kept;
                Replace(blueprint);
                return;
            }
            // The design on the bench stays as it was.
            _unseen |= !file.Kept;
            Debug.LogWarning($"Could not open the draft: {error}", this);
            _hud.Notify("yard.openFailed", MessageLevel.Error);
        }

        private void AskDelete(ShipFile file, string name, string time)
        {
            LetGo();
            // This version cannot open it, but the ship may be whole.
            var hope = file.Fault is ShipFault.Newer or ShipFault.UnknownPart;
            _hud.Ask(new YardQuestion
            {
                ForGood = true,
                Ask = "yard.deleteAsk", Note = hope ? "yard.deleteNewer" : "yard.deleteNote", Yes = "yard.delete",
                Agreed = () => Delete(file), Name = name, Time = time, InList = true
            });
        }

        private void Delete(ShipFile file)
        {
            if (file.TryDelete(_catalog, out var error))
            {
                // With the player's file gone, a ship from a save that never counted may be found and take its row.
                ListDesigns();
                return;
            }
            Debug.LogWarning($"Could not delete {file.Path}: {error}", this);
            _hud.Notify("yard.deleteFailed", MessageLevel.Error);
            _hud.RevealVerdict();
        }

        // The player finds the last ship even if the game stopped while saving it.
        private void FinishSave()
        {
            if (!ShipBlueprintFile.TryRecover(DraftPath, _catalog, out var kept, out var error) || kept != null)
            {
                Debug.LogWarning($"Could not finish the last save: {error ?? $"its draft was kept as {kept}"}", this);
            }
        }
    }
}
