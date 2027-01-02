using System;
using System.Collections.Generic;
using System.IO;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // Bridges one draft to the clay surface, the camera and the panels, then sends the finished ship to orbit.
    [RequireComponent(typeof(Camera), typeof(UIDocument))]
    internal sealed partial class Shipyard : MonoBehaviour
    {
        // How far the camera is from the middle of the ship.
        private const float Away = 20;
        private const float FramingSpeed = 4;
        private const string DesignsFolder = "Ships";
        private const string LibraryFolder = "Designs";
        private const string ResetAsk = "yard.resetAsk";
        private const string ResetReason = "yard.resetNote";
        private const string ResetAnswer = "yard.reset";
        private const string DeleteAsk = "yard.deleteAsk";
        private const string DeleteReason = "yard.deleteNote";
        private const string DeleteNewer = "yard.deleteNewer";
        private const string DeleteAnswer = "yard.delete";
        private const string DesignName = "name";

        // The ship turns around this point.
        internal static readonly Vector3 Middle = ShipPicture.Middle;

        [SerializeField] private MeshFilter _shell;
        [SerializeField] private Transform _sky;
        [SerializeField] private MeshRenderer _dockPicture;
        [SerializeField] private ShipCatalog _catalog;
        [SerializeField] private TextAsset _reference;
        [SerializeField] private GameObject _wingPrefab;
        [SerializeField] private Material _handleClay;
        [SerializeField] private Economy _economy;
        [Header("Light")]
        [SerializeField, Range(0, 1), Tooltip("Share of the light from above. More hides the relief of white clay.")] private float _lightFromAboveOnShip = 1;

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
        private Vector2 _returnTo;
        private Quaternion _usual;
        // On the way back to it.
        private bool _returning;
        private Transform _ship;
        private YardDock _dock;
        private YardShipLight _light;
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
        private bool _personal;
        private int _saveNumber;
        private int _listing;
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
        internal bool Settled => !Placing && !_check.Running && !_dirty && !Looking && (_surface.Light || _launched);
        // Where the player's own design is kept, unless a test run says otherwise.
        internal static string Folder { private get; set; }
        internal string DraftPath { get; set; }
        private DesignLibrary Library => new(Path.GetDirectoryName(DraftPath), _catalog);
#if UNITY_EDITOR
        internal bool FrameAtOnce { get; set; }
#endif

        private void Awake()
        {
            var folder = Folder ?? Path.Combine(GameStore.DataFolder, DesignsFolder, LibraryFolder);
            DraftPath = new DesignLibrary(folder, _catalog).NewPath();
            GameStore.Catalog = _catalog;
            _camera = GetComponent<Camera>();
            _size = _view = _camera.orthographicSize;
            _usual = Quaternion.Euler(transform.eulerAngles.x, transform.eulerAngles.y, 0);
            _opening = new Vector2(YardDock.Pitch, YardDock.Yaw);
            (_pitch, _yaw) = (_opening.x, _opening.y);
            _dock = new YardDock(_dockPicture, _usual);
            _light = new YardShipLight(_camera, _dockPicture.sharedMaterial, _usual, _lightFromAboveOnShip);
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
            _hud.Tapped += Tap;
            _hud.DraggedOut += TakeFromTray;
            _hud.Counted += Count;
            _hud.Unlinked += Unlink;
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
            _hud.BalanceAsked += RevealBalance;
            _hud.BalanceModeChanged += ClearBalanceOverride;
            _hud.On("cancel", Leave);
            _gizmo = new YardGizmo(_handleClay, _ship);
            MoveToYard(_gizmo.Root);
            _balanceMarks = new YardBalanceMarks(_ship);
            MoveToYard(_balanceMarks.Root);
            _balancePreview = new YardBalancePreview(_catalog);
            _ghost = new PanelGhost(_ghostClay, _shell);
            MoveToYard(_ghost.Root);
            _dots = new RingDots(_handleClay, _ship);
            MoveToYard(_dots.Root);
            _strays = new StrayClay(ClayInHand);
            var guides = new List<Transform> { _ghost.Root.transform, _gizmo.Root.transform, _dots.Root.transform, _balanceMarks.Root.transform };
            foreach (var root in _strays.Roots)
            {
                MoveToYard(root);
                guides.Add(root.transform);
            }
            _guides = guides.ToArray();
            AddHand();
            ListenForHands();
            Refresh();
            _touch = new ClayTouch(GetComponent<UIDocument>().rootVisualElement, gameObject.scene);
            _touch.Locked += (control, _) => _hud.ExplainLocked(control);
            GameSound.StartAmbience();
            EnterCheats();
        }

        private void Update()
        {
            _hud.DeliverStorageNotice();
            PlaceTaps();
            FinishCheck();
            FollowTwo(Time.unscaledDeltaTime);
            TurnBack();
            MakeRoom();
            FrameShip();
            Slide();
            AimGizmo();
            ShowHands(Time.unscaledDeltaTime);
            // A part in hand may move again any moment, and so may one nudged with a key. Anything else is done.
            var rest = _holding || Looking ? float.PositiveInfinity : _nudged == _draft.Revision && !_departing ? ClaySurface.Rest : 0;
            _dirty = _surface.Update(_mesh, _drawn, _dirty, rest);
            JoinHands();
            Depart();
            ShowPanelSpace(Time.unscaledTime, Time.unscaledDeltaTime);
            ShowTag(Time.unscaledDeltaTime);
            AwaitRefit();
        }

        // A finger may have turned the ship since the update.
        private void LateUpdate()
        {
            _ghost.Place();
            ShowBalance();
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
                _light?.Dispose();
                // It may have changed the project's settings, whatever else goes wrong.
                _dock?.Dispose();
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                FinishWrites();
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                FinishWrites();
            }
        }

        private void OnApplicationQuit() => FinishWrites();

        private static void FinishWrites()
        {
            GameStore.CanReplaceOldGame(Time.realtimeSinceStartupAsDouble, flush: true);
            GameStore.Flush();
        }

        private void CleanUp()
        {
            LeaveCheats();
            var sold = Undock();
            DropTaps();
            _check.Dispose();
            _hands.ForEach(hand => hand.Dispose());
            _hud?.Dispose();
            _touch?.Dispose();
            if (sold)
            {
                _surface?.HandOff(_mesh);
            }
            _surface?.Dispose();
            _gizmo?.Dispose();
            _balancePreview?.Dispose();
            _balanceMarks?.Dispose();
            _dots?.Dispose();
            _ghost?.Dispose();
            _strays?.Dispose();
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
            var key = (_draft.Revision, _pitch, _yaw, _hud.Layout);
            if (key != _roomFor)
            {
                _roomFor = key;
                var rotation = Quaternion.Euler(_pitch, _yaw, 0);
                // Measured from the middle of the bench.
                free.position -= aim;
                var parts = ShipPicture.PartsInView(_draft.Blueprint, rotation);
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
#if UNITY_EDITOR
            if (FrameAtOnce)
            {
                _aim = aim;
                _view = goal;
                return;
            }
#endif
            _aim = Vector2.MoveTowards(_aim, aim, FramingSpeed * Time.unscaledDeltaTime);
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

        // The box around the build area, as far as a part can reach beyond it, as an eye turned this way sees it.
        private static Rect AreaInView(Quaternion rotation)
        {
            var (right, up) = (rotation * Vector3.right, rotation * Vector3.up);
            Vector3 corner = (float3)ShipBlueprint.Reach + ClaySurface.Farthest;
            var across = Vector3.Dot(ShipPicture.Abs(right), corner);
            var along = Vector3.Dot(ShipPicture.Abs(up), corner);
            var middle = new Vector2(Vector3.Dot(Middle, right), Vector3.Dot(Middle, up));
            return Rect.MinMaxRect(-across - middle.x, -along - middle.y, across - middle.x, along - middle.y);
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
            // A part in hand shows on its own whether it holds, until it is let go.
            if (!_holding && _draft.Revision != _placed)
            {
                _placed = _draft.Revision;
                _loose = ShipAttachment.Loose(_draft.Blueprint);
                Redraw();
            }
            // Camera moves and selection end up here too. Only a changed design needs another look.
            if (_draft.Revision != _inspected)
            {
                _inspected = _draft.Revision;
                _inspection = ShipInspection.Of(_draft.Specs, _budget);
                // A launch that waits is about another design.
                _launching = _departing = false;
                CancelChangedTapAction();
                StartCheck();
            }
            ShowDraft();
        }

        private void ShowDraft()
        {
            _hud.Show(_draft, _inspection, _selected, Counted, _holding, Placing);
        }

        // Never lets more than one run. One about an older design gives up early, and the next starts once it has ended.
        private void StartCheck()
        {
            if (!_check.Running || _check.Done)
            {
                _check.Dispose();
                _check = new ShipCheck(_draft.Blueprint, _catalog, _balancePreview.Stop());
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
            _markedRevision = _draft.Revision;
            _verifiedBalance = _inspection.Balance;
            _draft.Balance(_inspection.Balance);
            _inspection.Judge(_draft.Specs, Refitting ? _tank : null, _cells, ShipClay.FlightReach(_field));
            if (_inspection.Unbalanced)
            {
                _inspection.BalanceFault = YardThrustFault.Diagnose(_draft.Blueprint, _catalog);
            }
            else
            {
                // A live answer can describe a nearby pose. Only the verdict for this revision ends the override.
                ClearBalanceOverride();
            }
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
            _field = ShipClay.Build(_draft.Blueprint);
            Redraw();
        }

        // Another finger may still hold a part. Every edit finishes that drag first, as its own undo step.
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
                RemoveCopy();
                Refresh();
            }
        }

        // Only this one of the copies, with what hangs on it.
        private void RemoveCopy()
        {
            _draft.Remove(_selected, CarryCheck.On(_draft.Blueprint, _selected));
            _selected = -1;
            GameSound.Act(GameSound.Book.Remove);
        }

        private void ToggleJoin()
        {
            LetGo();
            _draft.ToggleJoin(_selected);
            Refresh();
        }

        // Of the part that was tapped on the ship, from where it stands. Without one, of the parts still to come.
        private void Count(int count)
        {
            LetGo();
            if (!Counted)
            {
                _count = count;
                return;
            }
            var last = _selected;
            if (CopyPlan.Of(_draft.Blueprint, _selected, count) is not { } plan || !_draft.TryCopy(ref _selected, plan.Others, plan.Gone))
            {
                _hud.Notify("yard.full", MessageLevel.Warning);
                return;
            }
            _growth.Renumber(last, _selected);
            GameSound.Act(GameSound.Book.Place);
            Refresh();
        }

        // The copies stay, each a part of its own.
        private void Unlink()
        {
            LetGo();
            if (Counted)
            {
                _draft.Separate(_selected);
                GameSound.Act(GameSound.Book.Place);
                Refresh();
            }
        }

        private void Undo()
        {
            LetGo();
            if (TakeBackTap())
            {
                return;
            }
            if (_draft.Undo())
            {
                _hud.ForgetVerdict();
            }
            _selected = -1;
            Refresh();
        }

        // Parts that still look for a place come first, so that one Undo brings them back too.
        private void AskReset()
        {
            LetGo();
            if (WaitsForTaps(AskReset) || !_draft.CanReset)
            {
                return;
            }
            Ask(opener: "reset", text => new QuestionText
            {
                Level = MessageLevel.Info,
                Title = _ => text.Get(ResetAsk),
                Reason = text.Get(ResetReason),
                Do = text.Get(ResetAnswer),
                Role = ButtonRole.TakeLight,
                Sign = Question.Erase
            }, ResetDraft);
        }

        private void ResetDraft()
        {
            LetGo();
            DropTaps();
            _draft.Reset();
            _hud.ForgetVerdict();
            _selected = -1;
            Refresh();
        }

        private void LoadExample() => LoadExample(false);

        private void LoadExample(bool trial)
        {
            if (_example != null)
            {
                // The draft edits its blueprint in place, so never hand out the shared example.
                var example = JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_example));
                // It has no opinion on parts that are still to come.
                example.Join = _draft.Blueprint.Join;
                if (!trial && _personal)
                {
                    ForgetDesign();
                }
                Replace(example);
            }
        }

        private void Replace(ShipBlueprint blueprint)
        {
            LetGo();
            DropTaps();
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
            LetGo();
            if (WaitsForTaps(Launch))
            {
                return;
            }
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
            if (!_departing || _dirty || Looking || !_surface.Built || Closed || _holding || _check.Running ||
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
            ClayShipSystem.Send(Manager, launch, _draft.Blueprint, _mesh, Photograph(), _inspection.Drive);
            SceneManager.LoadSceneAsync(SceneNames.SampleScene);
        }

        // Whatever the player last looked at, every design is seen the same way.
        private Texture2D Photograph()
        {
            return ShipPicture.Take(_camera, _ship, _guides, _usual, Middle,
                ShipPicture.PartsInView(_draft.Blueprint, _usual, true));
        }

        private void Save()
        {
            LetGo();
            if (WaitsForTaps(Save))
            {
                return;
            }
            var ask = false;
            AskBeforeSaving(ref ask);
            if (!ask)
            {
                SaveDesign();
            }
        }

        private async void SaveDesign(ShipFile confirmed = null)
        {
            if (!_draft.Blueprint.TryDerive(_catalog, out _, out var error))
            {
                SaveFailed(error);
                return;
            }
            var library = Library;
            var creating = !_personal;
            if (creating && File.Exists(DraftPath))
            {
                DraftPath = library.NewPath();
            }
            _personal = true;
            var path = DraftPath;
            var number = ++_saveNumber;
            var revision = _draft.Revision;
            var name = _draft.Blueprint.Name;
            var result = await DesignWrites.Save(library, path, _draft.Blueprint, creating, propose: true, confirmed: confirmed);
            if (this == null)
            {
                return;
            }
            if (path == DraftPath && number == _saveNumber)
            {
                if (result.Fault == DesignFault.None && _draft.Revision == revision && result.Ship.Name != name)
                {
                    _draft.AcceptSavedName(result.Ship.Name);
                    Redraw();
                }
                else if (result.Fault != DesignFault.None && !File.Exists(path))
                {
                    ForgetDesign();
                }
            }
            RefreshDesigns();
        }

        private void SaveFailed(string error)
        {
            Debug.LogWarning($"Could not save the draft: {error}", this);
            _hud.Notify("yard.saveFailed", MessageLevel.Error);
        }

        private void ForgetDesign()
        {
            _personal = false;
            _saveNumber++;
            DraftPath = Library.NewPath();
        }

        private async void ListDesigns()
        {
            LetGo();
            var request = ++_listing;
            try
            {
                var name = _example?.Name ?? DesignLibrary.BuiltIn;
                var listing = DesignWrites.List(Library);
                var opening = !_hud.ListingDesigns;
                var pending = !listing.IsCompleted;
                if (pending && opening)
                {
                    _hud.ShowDesigns(name, Array.Empty<DesignEntry>());
                }
                var files = await listing;
                if (this != null && request == _listing && (!pending || _hud.ListingDesigns))
                {
                    _hud.ShowDesigns(name, files, opening);
                }
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                if (this != null && request == _listing)
                {
                    _hud.Notify("yard.openFailed", MessageLevel.Error);
                }
            }
        }

        private async void Open(ShipFile file)
        {
            LetGo();
            var request = ++_listing;
            var written = DesignWrites.Written;
            var pending = !written.IsCompleted;
            await written;
            if (this == null || Closed || request != _listing)
            {
                return;
            }
            var result = Library.Load(file, latest: pending);
            if (result.Fault == DesignFault.None)
            {
                _saveNumber++;
                _personal = true;
                DraftPath = file.Path;
                Replace(result.Ship);
                return;
            }
            // The design on the bench stays as it was.
            Debug.LogWarning($"Could not open the draft: {result.Fault}", this);
            _hud.Notify("yard.openFailed", MessageLevel.Error);
        }

        private void AskDelete(ShipFile file, string name)
        {
            // This version cannot open it, but the ship may be whole.
            var hope = file.Fault is ShipFault.Newer or ShipFault.UnknownPart;
            Ask(opener: "design-saved-delete", text => new QuestionText
            {
                Level = MessageLevel.Warning,
                Title = written => text.Format(DeleteAsk, DesignName, written),
                Reason = text.Get(hope ? DeleteNewer : DeleteReason),
                Do = text.Get(DeleteAnswer),
                Name = name,
                Role = ButtonRole.Take,
                Sign = Question.Bin
            }, () => Delete(file), fromList: true);
        }

        private void Ask(string opener, Func<ILocalizer, QuestionText> words, Action chosen, bool fromList = false)
        {
            LetGo();
            _afterTaps = null;
            _hud.Ask(opener, words, chosen, fromList);
        }

        private async void Delete(ShipFile file)
        {
            var result = await DesignWrites.Delete(Library, file);
            if (this == null)
            {
                return;
            }
            if (result.Fault == DesignFault.None && DraftPath == file.Path)
            {
                ForgetDesign();
            }
            RefreshDesigns();
        }

        private void RefreshDesigns()
        {
            if (_hud.ListingDesigns)
            {
                ListDesigns();
            }
        }
    }
}
