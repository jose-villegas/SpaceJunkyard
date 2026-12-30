using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Localization;
using Shared.Odometer;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class ShipyardHud : IDisposable
    {
        private const long NameShown = 1600;
        private const string UndoButton = "undo";
        // Of the words in #ask-box, which has no layout yet when the question is written.
        private const float QuestionWidth = 284;
        // Holding a part this long only names it.
        private const long LongPress = 450;
        private const int Keys = -1;
        // In the compact layout, the width that takes both side panels and a bench for the handles between them.
        private const float RoomForBoth = 640;
        // How long the verdict is kept in view after a launch, while the panel opens and the verdict comes in.
        private const long RevealTime = 600;
        private const int RevealFrames = 3;
        // How long after an edit Launch and the messages keep the last verdict while the next is worked out. Most checks end
        // within it, and nothing flickers.
        private const long KeepTime = 300;
        // How far a finger goes up or down the tray before it slides the tray instead of choosing a card.
        private const float SlideSlop = 8;
        // How far a badge stands over the corner of a button.
        private const float BadgeRim = 3;
        // A tap within so many seconds of another one, and so many points of its place, only repeats it.
        private const float DoubleTap = 0.3f;
        private const float SameSpot = 24;
        private static readonly string[] Buttons = { "save", "open", "launch", "cancel" };
        private static readonly string[] Tools = { "place", "offset", "turn" };
        private static readonly string[] BalancePictures = { "balance-tools", "balance-always", "balance-off" };
        // The style of Launch in each state.
        private static readonly Dictionary<LaunchState, string> Looks = new()
        {
            [LaunchState.Checking] = "checking", [LaunchState.Wrong] = "wrong", [LaunchState.Over] = "over",
            [LaunchState.Unfinished] = "unfinished", [LaunchState.Ready] = "ready"
        };
        // Icons with no words of their own, named on hover, focus and a long press.
        private static readonly Dictionary<string, string> Glyphs = new()
        {
            ["tray-toggle"] = "yard.parts", ["blend"] = "yard.blend", ["remove"] = "yard.remove", ["undo"] = "yard.undo",
            ["reset"] = "yard.reset", ["design-toggle"] = "yard.design"
        };
        // The words beside the icons of the design panel. Each part in the tray shows the icon of the line it adds to.
        private static readonly Dictionary<string, string> Figures = new()
        {
            ["left-row"] = "yard.left", ["cargo-row"] = "hud.cargo", ["flights-row"] = "yard.flights",
            ["energy-row"] = "hud.energy", ["charge-row"] = "hud.sunlight", ["burn-row"] = "yard.burn", ["weight-row"] = "yard.weight",
            ["collect-row"] = "hud.collect"
        };

        private readonly VisualElement _root;
        private readonly VisualElement _yard;
        private readonly VisualElement _keys;
        private readonly VisualElement _column;
        // The panel of the parts: its row of buttons and the tray.
        private readonly VisualElement _parts;
        private readonly VisualElement _tray;
        private readonly VisualElement _shelf;
        private readonly VisualElement _stock;
        private readonly Button _launch;
        private readonly WaitingDots _checking;
        private readonly VisualElement _design;
        // The rows of buttons at the top and bottom of the side columns.
        private readonly VisualElement[] _rows;
        // What can be done with the chosen part. They lie over the bench and take nothing from it.
        private readonly VisualElement _actions;
        // What a finger finds of its buttons while they grow.
        private readonly List<FingerArea> _areas;
        private readonly Glide _growth;
        private readonly IconDrum _joins;
        private readonly VisualElement _ask;
        private readonly TextField _name;
        private readonly ScrollView _details;
        private readonly VisualElement _designActions;
        private readonly DesignList _designs;
        private readonly VisualElement _status;
        private readonly MessageBox _messages;
        // The soft edge over the lower end of the figures.
        private readonly VisualElement _edge;
        private readonly IVisualElementScheduledItem _revealEnd;
        private readonly IVisualElementScheduledItem _keepEnd;
        private readonly EdgeFades _trayFades;
        private readonly TrayChoice _kinds;
        private readonly TrayChoice _counts;
        private readonly PartsFilter _filter;
        private readonly PartsCount _count;
        private readonly ChoiceRow _tools;
        private readonly Label _tag;
        private readonly PartNameLabel _partLabel;
        private readonly PartNameLabel _cardLabel;
        private readonly PartLabelPlace _cardPlace = new();
        private readonly IVisualElementScheduledItem _cardTurn;
        private readonly Label _tip;
        private readonly IVisualElementScheduledItem _tipEnd;
        private readonly Label _nameTip;
        private readonly IVisualElementScheduledItem _nameEnd;
        private readonly PartThumbnails _thumbnails;
        private readonly NumberDrum _cost;
        private readonly NumberDrum _left;
        private readonly NumberDrum _cargo;
        private readonly NumberDrum _flights;
        private readonly Button _balanceButton;
        private readonly StateSign _balanceSign;
        private readonly Action _askBalance;
        private readonly List<(ShipModule Module, Button Card)> _cards = new();
        // The latest press of each finger or mouse on a card or an icon, kept until that pointer presses again.
        private readonly Dictionary<int, ButtonPress> _presses = new();
        // Each finger or mouse pressed on the tray: where it started and was last, and whether it slid the tray.
        private readonly Dictionary<int, (Vector2 Start, Vector2 Last, bool Slid)> _strokes = new();
        private readonly IDisposable _language;
        private readonly ShipCatalog _catalog;
        private YardBudget _budget;
        private ILocalizer _text;
        private ShipSpecs _specs;
        // The burn time with full tanks and holds, as last worked out. Zero without a push, null if not known yet.
        private double? _burn;
        // About the design on the bench, and what Launch and the messages show, which may still be about the one before.
        private YardVerdict _latest;
        private YardVerdict? _shown;
        // The last verdict is only kept for a moment.
        private bool _keeping;
        // The capabilities of the ship as it arrived, if it is here for a refit.
        private ShipSpecs? _aboard;
        // What came of the last press, until the next edit.
        private (Func<string> Words, MessageLevel Level)? _notice;
        private VisualElement _namedCard;
        private (string Id, int Count) _tagged;
        // How big the name was last laid out, or zero before the first time.
        private Vector2 _tagSize;
        // The question over the yard, or the last one.
        private YardQuestion _question;
        // The pointer whose release is activating a card or an icon, or keys.
        private int _activatedBy = Keys;
        private bool _compact;
        // A part is chosen that something can be done with.
        private bool _chosen;
        // Where a kind or Remove was pressed, and until when a repeat of that goes nowhere, as what was there is gone.
        private Vector2 _spentAt;
        private float _spent;
        // How far the tray has slid up, in points.
        private float _slid;
        // A launch keeps the verdict in view.
        private bool _revealing;
        private int _revealFrame;

        internal VisualElement Space { get; }
        internal float TagHead => _partLabel.Head;
        internal bool TagPlaced => _partLabel.Placed;
        internal bool Compact => _compact;
        // Changes whenever the screen or a panel changes size or place, so the free space needs measuring again.
        internal int Layout { get; private set; }
        internal string DefaultName => _text.Get("yard.name");
        // What the panels leave free, in points: between the side panels shown, and between the rows of buttons that reach
        // into that width, within the margins of the columns. A folded side panel leaves its side free; its rows stay.
        internal Rect Bench
        {
            get
            {
                var xMin = Shown(_tray) ? _tray.worldBound.xMax : _yard.worldBound.xMin;
                var xMax = Shown(_design) ? _design.worldBound.xMin : _yard.worldBound.xMax;
                var column = _column.worldBound;
                var top = column.yMin;
                var bottom = column.yMax;
                foreach (var row in _rows)
                {
                    var reach = Reach(row);
                    // A row that only meets the bench at an edge leaves it whole.
                    if (reach.width <= 0 || reach.xMax <= xMin + 0.5f || reach.xMin >= xMax - 0.5f)
                    {
                        continue;
                    }
                    if (reach.center.y < column.center.y)
                    {
                        top = Mathf.Max(top, reach.yMax);
                    }
                    else
                    {
                        bottom = Mathf.Min(bottom, reach.yMin);
                    }
                }
                return Rect.MinMaxRect(xMin, top, xMax, bottom);
            }
        }
        // The buttons of the chosen part with room for a badge, or nothing while they are gone.
        internal Rect Actions
        {
            get
            {
                if (!_actions.ClassListContains("shown"))
                {
                    return Rect.zero;
                }
                var box = _column.LocalToWorld(_actions.layout);
                return Rect.MinMaxRect(box.xMin, box.yMin - BadgeRim, box.xMax + BadgeRim, box.yMax);
            }
        }
        internal bool Asking => _ask.ClassListContains("shown");
        internal YardBalanceMode.Visibility BalanceVisibility { get; private set; }
        internal bool BalanceError => _shown is { Inspection: { Unbalanced: true } };

        internal event Action TagMeasured;
        internal event Action<string> Tapped;
        // How many of a part the list gives from now on, and that the chosen part shall have as many.
        internal event Action<int> Counted;
        internal event Action Linked;
        internal event Action BalanceAsked;
        internal event Action BalanceModeChanged;
        internal event Action<string, int, Vector2> DraggedOut;
        internal event Action<string> Renamed;
        internal event Action<ShipFile> Opened
        {
            add => _designs.Opened += value;
            remove => _designs.Opened -= value;
        }
        internal event Action<ShipFile, string> Deleting
        {
            add => _designs.Deleting += value;
            remove => _designs.Deleting -= value;
        }

        internal ShipyardHud(VisualElement root, ShipCatalog catalog, in YardBudget budget)
        {
            _root = root;
            _budget = budget;
            Space = root.Q("space");
            _yard = root.Q("yard");
            _column = root.Q("side-left");
            _parts = root.Q("parts");
            _tray = root.Q("tray");
            _shelf = root.Q("shelf");
            _stock = root.Q("stock");
            _design = root.Q("design");
            _launch = root.Q<Button>("launch");
            _checking = _launch.Q<WaitingDots>("launch-checking");
            _rows = new[] { root.Q("build"), root.Q("history"), root.Q("modes"), _launch };
            _actions = root.Q("actions");
            _areas = _actions.Query<Button>().ToList().ConvertAll(button => new FingerArea(button));
            _growth = new Glide(_actions, DrawActions);
            _joins = new IconDrum(root.Q("join-sign"), root.Q("joins-hard"), root.Q("joins-soft"), UiMotion.Long);
            _joins.Show(false, false);
            _ask = root.Q("ask");
            // After the safe area has marked itself compact or not.
            _yard.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
            On("tray-toggle", () => Fold("tray"));
            On("design-toggle", () => Fold("design"));
            _shelf.RegisterCallback<GeometryChangedEvent>(_ => Slide(0));
            _shelf.RegisterCallback<WheelEvent>(evt =>
            {
                Slide(evt.delta.y * 24);
                evt.StopPropagation();
            });
            _shelf.RegisterCallback<PointerDownEvent>(evt => _strokes[evt.pointerId] = (evt.position, evt.position, false),
                TrickleDown.TrickleDown);
            _shelf.RegisterCallback<PointerMoveEvent>(Stroke, TrickleDown.TrickleDown);
            _trayFades = new EdgeFades(_shelf, _shelf, _stock, () => _slid);
            foreach (var part in _rows.Append(Space).Append(_parts).Append(_tray).Append(_design))
            {
                part.RegisterCallback<GeometryChangedEvent>(_ => Layout++);
            }
            _name = root.Q<TextField>("ship-name");
            _details = root.Q<ScrollView>("details");
            _designActions = root.Q("design-actions");
            EdgeFades.Watch(_details);
            _edge = _details.Q(className: "fade-bottom");
            _status = root.Q("status");
            _messages = new MessageBox(_status);
            _askBalance = () => BalanceAsked?.Invoke();
            _revealEnd = _status.schedule.Execute(EndReveal).Every(0);
            _revealEnd.Pause();
            _keepEnd = _launch.schedule.Execute(ShowLatest);
            _keepEnd.Pause();
            _status.RegisterCallback<GeometryChangedEvent>(_ => RevealStatus());
            _details.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => RevealStatus());
            _details.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => RevealStatus());
            _tag = root.Q<Label>("tag");
            _partLabel = new PartNameLabel(root, _tag);
            _cardLabel = new PartNameLabel(root, new Label { name = "card-name", pickingMode = PickingMode.Ignore });
            _cardTurn = root.schedule.Execute(PlaceCardName).Every(0);
            _cardTurn.Pause();
            _tag.RegisterCallback<GeometryChangedEvent>(MeasureTag);
            _tip = root.Q<Label>("tool-tip");
            _tipEnd = _tip.schedule.Execute(() => _tip.RemoveFromClassList("shown"));
            _tipEnd.Pause();
            foreach (var name in Tools)
            {
                var tool = root.Q(name);
                tool.RegisterCallback<PointerEnterEvent>(_ => ShowTip(tool));
                tool.RegisterCallback<FocusEvent>(_ => ShowTip(tool));
            }
            _tools = new ChoiceRow(root.Q("modes"), Tools.Select(name => root.Q<Button>(name)));
            _nameTip = root.Q<Label>("name-tip");
            _nameEnd = _nameTip.schedule.Execute(HideName);
            _nameEnd.Pause();
            foreach (var name in Glyphs.Keys)
            {
                NameOnRequest(root.Q<Button>(name));
            }
            _balanceButton = root.Q<Button>("balance");
            _balanceSign = new StateSign(_balanceButton, still: "balance-picture", pictures: BalancePictures);
            BalanceVisibility = YardBalanceMode.Read();
            _balanceSign.Show((int)BalanceVisibility);
            NameOnRequest(_balanceButton);
            Connect(_balanceButton, CycleBalance);
            root.Q<Button>("remove").clickable.clickedWithEventInfo += evt =>
            {
                // Not if it was only named.
                if (!_chosen)
                {
                    Spend(evt);
                }
            };
            // Reset and Delete ask first. Cancel, Back or Escape, or a tap beside the question, leave the design as it is.
            root.Q<Button>("ask-cancel").clicked += () => GameSound.Press(StopAsking);
            root.Q<Button>("ask-yes").clicked += () =>
            {
                StopAsking();
                GameSound.Press(_question.Agreed);
            };
            _ask.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.target == _ask)
                {
                    GameSound.Press(StopAsking);
                }
            });
            _ask.RegisterCallback<NavigationMoveEvent>(MoveWithinQuestion, TrickleDown.TrickleDown);
            _designs = new DesignList(root, Space, (button, pressed) =>
            {
                NameOnRequest(button);
                Connect(button, pressed);
            });
            // The name of an icon that went with it.
            _designs.Closed += HideNames;
            _designs.Closed += ShowActions;
            // Back on a phone, and Escape, arrive as either event; whichever comes first closes, and the other finds it closed.
            // They come from the panel's root once a tap on nothing in particular has taken the focus away.
            _keys = root.panel.visualTree;
            _keys.RegisterCallback<NavigationCancelEvent>(CloseOnCancel);
            _keys.RegisterCallback<KeyDownEvent>(CloseOnEscape);
            // Before anything else hears it.
            root.RegisterCallback<PointerDownEvent>(StopRepeat, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerOverEvent>(evt => Name(evt.target as VisualElement));
            root.RegisterCallback<FocusInEvent>(evt =>
            {
                var item = evt.target as VisualElement;
                if (Asking && !_ask.Contains(item))
                {
                    // The yard behind the question gets no keys.
                    _ask.Q("ask-cancel").Focus();
                    return;
                }
                Name(item);
            });
            _cost = new NumberDrum(root.Q<Label>("cost"));
            _left = new NumberDrum(root.Q<Label>("left"));
            _cargo = new NumberDrum(root.Q<Label>("cargo"));
            _flights = new NumberDrum(root.Q<Label>("flights"));
            _name.RegisterValueChangedCallback(ReadName);
            _thumbnails = PartThumbnails.Load();
            _catalog = catalog;
            foreach (var module in catalog.Modules)
            {
                if (!module.Root)
                {
                    AddCard(module);
                }
            }
            // The note about the hull takes the cell after the last card, so seven cards and the note fit four rows.
            root.Q("modules").Add(root.Q("included"));
            var shelf = new CardShelf(root);
            _kinds = Choices(shelf, "parts-filter", "filter-options");
            _counts = Choices(shelf, "parts-count", "count-options");
            _filter = new PartsFilter(root, _cards, _kinds, () => Slide(-_slid));
            _count = new PartsCount(_counts, count =>
            {
                Counted?.Invoke(count);
                ShowPrices();
            }, () => Linked?.Invoke());
            _language = GameLanguage.Watch(Translate);
        }

        public void Dispose()
        {
            HideName();
            _partLabel.Dispose();
            _cardLabel.Dispose();
            _language.Dispose();
            _tools.Dispose();
            _joins.Dispose();
            _keys.UnregisterCallback<NavigationCancelEvent>(CloseOnCancel);
            _keys.UnregisterCallback<KeyDownEvent>(CloseOnEscape);
            _name.UnregisterValueChangedCallback(ReadName);
            _cost.Dispose();
            _left.Dispose();
            _cargo.Dispose();
            _flights.Dispose();
            _balanceSign.Dispose();
        }

        // The bench now holds a ship in service. Compare every change with it.
        internal void ShowRefit(in ShipSpecs aboard)
        {
            _aboard = _specs = aboard;
            _root.Q("yard").AddToClassList("refit");
            Translate(_text);
        }

        internal void On(string name, Action pressed)
        {
            Connect(_root.Q<Button>(name), pressed);
        }

        // With its row of buttons, so that a part dropped there goes back too.
        internal bool OverTray(Vector2 position)
        {
            return Shown(_tray) && _parts.worldBound.Contains(position);
        }

        // In the compact layout the design panel may be folded. A launch shows what it found there.
        internal void ShowVerdict()
        {
            if (_compact && !IsOpen("design"))
            {
                Fold("design");
            }
            RevealVerdict();
        }

        // Why the ship stays. What was said since the press, such as that the design is saved, makes way.
        internal void ShowReasons()
        {
            _notice = null;
            ShowMessages();
            RevealVerdict();
        }

        // Scrolls the verdict into view once the panel is laid out, and again if it changes for a moment after.
        internal void RevealVerdict()
        {
            // The list Open shows would cover it.
            _designs.Close();
            _revealing = true;
            _revealFrame = Time.frameCount;
            _revealEnd.ExecuteLater(RevealTime);
            _status.schedule.Execute(RevealStatus);
        }

        // What the controls leave of the screen, measured from its middle in halves of its height, with up as positive.
        internal Rect FreeSpace()
        {
            var screen = Space.worldBound;
            var half = screen.height / 2;
            var bench = Bench;
            return Rect.MinMaxRect((bench.xMin - screen.center.x) / half, (screen.center.y - bench.yMax) / half,
                (bench.xMax - screen.center.x) / half, (screen.center.y - bench.yMin) / half);
        }

        internal void MarkTool(string tool)
        {
            foreach (var name in Tools)
            {
                ButtonRole.Mark(_root.Q(name), "active", name == tool);
            }
            _tools.Choose(Array.IndexOf(Tools, tool));
        }

        // The field reports a name only once it loses focus.
        internal void CommitName()
        {
            if (_name.text != _name.value)
            {
                Renamed?.Invoke(_name.text);
            }
        }

        // A held part gets its check only once it is dropped, so the last verdict stays for as long.
        internal void Show(ShipDraft draft, in ShipInspection inspection, int selected, bool held, bool waits)
        {
            _notice = null;
            var last = _specs;
            _specs = draft.Specs;
            _latest.Bare = draft.Blueprint.Parts.Count == 1;
            _latest.Changed = _aboard != null && draft.Changed;
            _cost.Show(Dollars(_budget.Cost(_specs.Price)), _specs.Price.CompareTo(last.Price));
            _left.Show(Dollars(_budget.Left(_specs.Price)), last.Price.CompareTo(_specs.Price));
            _cargo.Show($"{_specs.CargoCapacity}", _specs.CargoCapacity.CompareTo(last.CargoCapacity));
            _flights.Show(Flights(_specs), _specs.FlightsPerRefuel.CompareTo(last.FlightsPerRefuel));
            if (_aboard is { } aboard)
            {
                Compare("cargo-was", $"{aboard.CargoCapacity}", $"{_specs.CargoCapacity}");
                Compare("flights-was", Flights(aboard), Flights(_specs));
            }
            _root.Q("left-row").EnableInClassList("over", _budget.Over(_specs.Price) > 0);
            ShowPrices();
            _count.Show(selected < 0 ? 0 : draft.Blueprint.Copies(selected).Count, selected >= 0 && draft.Blueprint.HasGap(selected));
            _name.SetValueWithoutNotify(draft.Blueprint.Name);
            Allow(UndoButton, draft.CanUndo || waits);
            ShowChosen(draft, selected);
            // What is missing is known at once, and ends an error about the balance. Loose parts and blocked wings would come and go.
            var known = inspection.Missing != ShipNeeds.None && _shown is { Inspection: var shown } &&
                (shown.Unbalanced || !shown.WingsBlocked && shown.Loose.IsEmpty);
            if (known || !inspection.Checking || _shown is not { Inspection: { Checking: false } })
            {
                Judge(draft, inspection);
                return;
            }
            _latest.Note(draft.Blueprint, inspection);
            if (held)
            {
                _keeping = false;
                _keepEnd.Pause();
            }
            else if (!_keeping)
            {
                // Further edits do not put it off.
                _keeping = true;
                _keepEnd.ExecuteLater(KeepTime);
            }
            ShowDetails();
        }

        // Updates the verdict on the design. A notice stays until the next edit.
        internal void Judge(ShipDraft draft, in ShipInspection inspection)
        {
            // Only the balance is new.
            _specs = draft.Specs;
            // The old time stays until the check ends, whatever the ship weighs meanwhile. Without an engine there is none.
            if (_burn == null && draft.Balanced || !inspection.Checking || (inspection.Missing & ShipNeeds.Drive) != 0)
            {
                _burn = _specs.BurnSeconds > 0 ? _specs.FullBurnSeconds : 0;
            }
            _latest.Note(draft.Blueprint, inspection);
            ShowLatest();
        }

        // Another design is on the bench. The last verdict says nothing about it.
        internal void ForgetVerdict()
        {
            _shown = null;
            _burn = null;
        }

        // What is known so far, without waiting for more.
        internal void ShowLatest()
        {
            _keeping = false;
            _keepEnd.Pause();
            _shown = _latest;
            var inspection = _latest.Inspection;
            foreach (var (state, look) in Looks)
            {
                _launch.EnableInClassList(look, state == inspection.State);
            }
            ButtonRole.Give(_launch, inspection.State switch
            {
                LaunchState.Ready => ButtonRole.Go,
                LaunchState.Checking => ButtonRole.Plain,
                _ => ButtonRole.Refused
            });
            _checking.Waiting = inspection.State == LaunchState.Checking;
            _root.Q<Label>("launch-over").text = Dollars(-inspection.Over);
            ShowDetails();
        }

        // Nothing may change once the ship is paid for, or while the habitat decides.
        internal void Lock(bool locked)
        {
            ButtonLock.Set(_root, !locked);
        }

        internal void Notify(string key, MessageLevel level)
        {
            // Another language can come while it stands.
            _notice = (() => _text.Get(key), level);
            ShowMessages();
            if (level == MessageLevel.Error)
            {
                GameSound.Act(GameSound.Book.Refuse);
            }
        }

        // The ship is fine, but what was asked for did not happen.
        internal void NotifyFull()
        {
            Notify("yard.full", MessageLevel.Warning);
            GameSound.Act(GameSound.Book.Refuse);
        }

        // What cannot be taken back lightly asks first, with Cancel taking the keys so that Enter or a stray key changes
        // nothing. Every button and list of the yard lets go of the fingers on it.
        internal void Ask(YardQuestion question)
        {
            _question = question;
            PutQuestion();
            CloseChoices();
            for (var pointer = 0; pointer < PointerId.maxPointers; pointer++)
            {
                if (_root.panel.GetCapturingElement(pointer) is VisualElement held && _yard.Contains(held))
                {
                    held.ReleasePointer(pointer);
                }
            }
            HideNames();
            _ask.AddToClassList("shown");
            _ask.Q("ask-cancel").Focus();
        }

        // Mochi and the player's own, if there is one, in place of the figures.
        internal void ShowDesigns(string mochi, ShipFile file)
        {
            CloseChoices();
            HideNames();
            _designs.Show(mochi, file);
            ShowActions();
        }

        // How big the name is, for the yard to find it a place, or nothing yet. A new text is laid out later in the same
        // frame, and if it is not as big as the last one, TagMeasured says so.
        internal bool ShowTag(string id, int count, out Vector2 size)
        {
            if (_tagged != (id, count))
            {
                _tagged = (id, count);
                _tag.text = count > 1 ? $"{ModuleName(id)} \u00d7{count}" : ModuleName(id);
                foreach (var (module, card) in _cards)
                {
                    if (module.Id == id)
                    {
                        _partLabel.Show(Effect(module).Icon);
                        break;
                    }
                }
            }
            size = _partLabel.Size;
            return _partLabel.Measured;
        }

        private void MeasureTag(GeometryChangedEvent evt)
        {
            // On a screen with few pixels one of them is more than half a point. Each new place would ask for the next.
            var size = _partLabel.Size;
            if (size.x > 0 && !PartLabelPlace.SameSize(size, _tagSize, 1 / _tag.scaledPixelsPerPoint))
            {
                _tagSize = size;
                TagMeasured?.Invoke();
            }
        }

        internal void PlaceTag(Vector2 bead, Vector2 mark, bool left, float opacity, float fold)
        {
            _partLabel.Place(bead, mark, left, opacity, fold, dot: true);
        }

        internal void HideTag()
        {
            if (_tagged != default)
            {
                _tagged = default;
                _partLabel.Hide();
            }
        }

        internal static string Dollars(long amount)
        {
            return amount < 0 ? $"-${-amount}" : $"${amount}";
        }

        // A button that was only held to learn its name does nothing.
        private void Connect(Button button, Action pressed)
        {
            button.clicked += () =>
            {
                if (!OnlyNamed(button))
                {
                    GameSound.Press(pressed);
                }
            };
        }

        private TrayChoice Choices(CardShelf shelf, string handle, string options)
        {
            return new TrayChoice(_root, shelf, handle, options, (button, pressed) =>
            {
                NameOnRequest(button);
                Connect(button, pressed);
            }, () =>
            {
                // A dismissal over a card consumes the next press before the shelf can start a new stroke.
                _strokes.Clear();
                _designs.Close();
                HideNames();
                _spent = 0;
            }, Spend, HideNames);
        }

        private void CloseChoices()
        {
            _kinds.Close(false);
            _counts.Close(false);
        }

        // Of all copies that a tap or a drag gives.
        private void ShowPrices()
        {
            foreach (var (module, card) in _cards)
            {
                var price = module.Price * _count.Now;
                var label = card.Q<Label>("price");
                label.text = _count.Now > 1 ? $"\u00d7{_count.Now} {Dollars(price)}" : Dollars(price);
                label.EnableInClassList("over", _budget.Over(_specs.Price + price) > 0);
            }
        }

        // A picture of the part, what it adds and its price. Its name shows when asked for.
        private void AddCard(ShipModule module)
        {
            var card = new Button { name = module.Id };
            // Before the button's tap, which a placed part answers with its own sound.
            card.clicked += () => Take(card, module.Id);
            card.AddToClassList("card");
            card.AddToClassList(ButtonRole.Plain);
            var thumb = new VisualElement { name = "thumb", pickingMode = PickingMode.Ignore };
            thumb.AddToClassList("thumb");
            if (_thumbnails != null && _thumbnails.Find(module.Id) is { } picture)
            {
                thumb.style.backgroundImage = new StyleBackground(picture);
            }
            card.Add(thumb);
            card.Add(new WaitingDots { name = "placing" });
            // Its icon is drawn in front of the value.
            var effect = new Label { name = "effect" };
            effect.AddToClassList("effect");
            card.Add(effect);
            card.Add(new Label(Dollars(module.Price)) { name = "price", pickingMode = PickingMode.Ignore });
            HearPresses(card, true);
            card.RegisterCallback<PointerMoveEvent>(evt => PullOut(card, module.Id, evt));
            card.RegisterCallback<FocusEvent>(_ => Reveal(card));
            _root.Q("modules").Add(card);
            _cards.Add((module, card));
        }

        // The part whose place is still looked for, or none.
        internal void ShowWaiting(string id)
        {
            foreach (var (module, card) in _cards)
            {
                var dots = card.Q<WaitingDots>("placing");
                if (dots.Waiting != (module.Id == id))
                {
                    dots.Waiting = module.Id == id;
                    card.EnableInClassList("placing", dots.Waiting);
                }
            }
        }

        private void Take(Button card, string id)
        {
            // Keys and controllers always fit the part. A pointer that held this card until it was named does not, nor one
            // that slid the tray.
            if (_activatedBy != Keys && Slid(_activatedBy) || OnlyNamed(card))
            {
                return;
            }
            GameSound.Press(() => Tapped?.Invoke(id));
        }

        // Follows each finger or mouse on a card or an icon on its own. Only a card is named by a mouse that rests with its
        // button down; an icon is named by the mouse over it.
        private void HearPresses(Button button, bool mouseRests)
        {
            // Before the button takes the pointer.
            button.RegisterCallback<PointerDownEvent>(evt =>
                    Press(button, evt.pointerId, mouseRests || evt.pointerType != UnityEngine.UIElements.PointerType.mouse),
                TrickleDown.TrickleDown);
            // A click comes only from one of these two, after they trickle down.
            button.RegisterCallback<PointerUpEvent>(evt =>
            {
                _activatedBy = evt.pointerId;
                Lift(evt.pointerId);
            }, TrickleDown.TrickleDown);
            button.RegisterCallback<NavigationSubmitEvent>(_ => _activatedBy = Keys, TrickleDown.TrickleDown);
            button.RegisterCallback<PointerCancelEvent>(evt => Lift(evt.pointerId), TrickleDown.TrickleDown);
            button.RegisterCallback<PointerCaptureOutEvent>(evt => Lift(evt.pointerId));
        }

        // Whether the pointer that activates this button held it until it was named, and so asked for no more.
        private bool OnlyNamed(Button button)
        {
            return _activatedBy != Keys && _presses.TryGetValue(_activatedBy, out var held) && held.Button == button && held.Named;
        }

        private void Press(Button button, int pointer, bool rests)
        {
            if (_presses.TryGetValue(pointer, out var earlier))
            {
                earlier.Timer?.Pause();
            }
            if (!_tray.Contains(button))
            {
                // Its last slide of the tray is over.
                _strokes.Remove(pointer);
            }
            var press = new ButtonPress { Button = button, Down = true };
            if (rests)
            {
                press.Timer = button.schedule.Execute(() => LongPressed(press, pointer)).StartingIn(LongPress);
            }
            _presses[pointer] = press;
        }

        private void LongPressed(ButtonPress press, int pointer)
        {
            if (press.Down && press.Button.HasPointerCapture(pointer) && !Slid(pointer))
            {
                press.Named = true;
                if (_tray.Contains(press.Button))
                {
                    ShowName(press.Button);
                }
                else
                {
                    ShowGlyphName(press.Button);
                }
                // Named for as long as the finger rests.
                _nameEnd.Pause();
            }
        }

        // The finger lifted, the system took it back or the button lost it. A name it asked for fades after a moment.
        private void Lift(int pointer)
        {
            if (!_presses.TryGetValue(pointer, out var press) || !press.Down)
            {
                return;
            }
            press.Down = false;
            press.Timer?.Pause();
            if (press.Named && !_presses.Values.Any(other => other.Down && other.Named))
            {
                _nameEnd.ExecuteLater(NameShown);
            }
        }

        // A disabled button hears no finger lift, so it lets go of any still on it.
        private void Allow(string name, bool allowed)
        {
            var button = _root.Q<Button>(name);
            ButtonLock.Set(button, allowed);
            if (!allowed)
            {
                LetGo(button);
            }
        }

        private void LetGo(Button button)
        {
            foreach (var (pointer, press) in _presses)
            {
                if (press.Down && press.Button == button)
                {
                    Lift(pointer);
                    button.ReleasePointer(pointer);
                }
            }
        }

        // What can be done with the chosen part, or that there is none.
        private void ShowChosen(ShipDraft draft, int selected)
        {
            // First, while a button that goes still has the keys.
            var another = _chosen;
            _chosen = selected >= 0;
            ShowActions();
            Allow("remove", selected >= 0);
            var soft = draft.IsSoft(selected);
            Allow("blend", soft != null);
            if (_chosen || !_growth.Running)
            {
                ButtonRole.Mark(_root.Q("blend"), "active", soft == true);
            }
            if (_chosen)
            {
                // It turns only where it was in sight, and goes with the sign it had.
                _joins.Show(soft == true, another && !UiMotion.Reduced);
            }
        }

        // Only for a chosen part. They make way for the list of designs, whose way out hangs in their place.
        private void ShowActions()
        {
            var show = _chosen && !(_designs.IsOpen && IsOpen("design"));
            if (show == _actions.ClassListContains("shown"))
            {
                return;
            }
            _spent = 0;
            if (!show)
            {
                _actions.Query<Button>().ForEach(LetGo);
                if (_root.focusController?.focusedElement is VisualElement focused && _actions.Contains(focused))
                {
                    Space.Focus();
                }
            }
            _actions.EnableInClassList("shown", show);
            // On their way out neither a finger nor the keys can press them.
            _actions.Query<Button>().ForEach(button =>
            {
                button.pickingMode = show ? PickingMode.Position : PickingMode.Ignore;
                button.focusable = show;
                // What was grey before stays so.
                button.EnableInClassList("going", !show && button.enabledSelf);
            });
            _growth.Go(show ? 1 : 0, show ? UiMotion.Middle : UiMotion.Short);
        }

        // Keys have no place.
        private void Spend(EventBase press)
        {
            if (press is IPointerEvent pointer)
            {
                (_spentAt, _spent) = (pointer.position, Time.realtimeSinceStartup + DoubleTap);
            }
        }

        private void StopRepeat(PointerDownEvent evt)
        {
            if (evt.button == 0 && Time.realtimeSinceStartup < _spent && Vector2.Distance(evt.position, _spentAt) < SameSpot)
            {
                _strokes.Remove(evt.pointerId);
                evt.StopImmediatePropagation();
                _root.focusController.IgnoreEvent(evt);
            }
        }

        // Out of the edge of the panel and back into it.
        private void DrawActions(float share)
        {
            var rests = !_growth.Running;
            var shown = _actions.ClassListContains("shown");
            var travels = !rests && !UiMotion.Reduced;
            _actions.EnableInClassList("leaving", !rests && !shown);
            _actions.style.scale = travels ? UiMotion.Grown(share) : StyleKeyword.Null;
            foreach (var area in _areas)
            {
                if (travels && shown)
                {
                    // They grow from the middle of the left edge of all of them.
                    area.Hold(UiMotion.Size(share), new Vector2(0, _actions.layout.height / 2) - area.parent.layout.position);
                }
                else
                {
                    area.Release();
                }
            }
            _actions.style.opacity = rests ? StyleKeyword.Null : UiMotion.Seen(share);
            if (rests && !_chosen)
            {
                // Out of sight, so that the next part does not begin with it.
                ButtonRole.Mark(_root.Q("blend"), "active", false);
            }
        }

        private void PullOut(Button card, string id, PointerMoveEvent evt)
        {
            // A card that holds the pointer gets its moves alone, so it tells the tray. The tray may have them already,
            // which changes nothing.
            Stroke(evt);
            if (card.HasPointerCapture(evt.pointerId) && !OverTray(evt.position) && !Slid(evt.pointerId))
            {
                // A part in hand needs no name.
                if (_presses.TryGetValue(evt.pointerId, out var press))
                {
                    press.Named = false;
                }
                // Losing the pointer also cancels the button's tap.
                card.ReleasePointer(evt.pointerId);
                HideName();
                DraggedOut?.Invoke(id, evt.pointerId, evt.position);
            }
        }

        // Up and down a tray taller than its window, a finger or the mouse slides it once it has clearly gone that way.
        // Sideways it still carries a part out.
        private void Stroke(PointerMoveEvent evt)
        {
            // A mouse may pass over the tray with no button down. A finger is always down while it moves.
            if (!_strokes.TryGetValue(evt.pointerId, out var stroke) ||
                evt.pointerType == UnityEngine.UIElements.PointerType.mouse && evt.pressedButtons == 0)
            {
                return;
            }
            Vector2 position = evt.position;
            var gone = position - stroke.Start;
            // A quick flick may leave the tray in its first move. It began on the tray, so it slides it all the same.
            if (!stroke.Slid && Mathf.Abs(gone.y) > SlideSlop && Mathf.Abs(gone.y) > Mathf.Abs(gone.x) &&
                _stock.layout.height > _shelf.layout.height + 1)
            {
                stroke.Slid = true;
                stroke.Last = stroke.Start;
            }
            if (stroke.Slid)
            {
                Slide(stroke.Last.y - position.y);
                stroke.Last = position;
            }
            _strokes[evt.pointerId] = stroke;
        }

        private bool Slid(int pointer)
        {
            return _strokes.TryGetValue(pointer, out var stroke) && stroke.Slid;
        }

        // Nothing slides where everything fits.
        private void Slide(float by)
        {
            _slid = Mathf.Clamp(_slid + by, 0, Mathf.Max(0, _stock.layout.height - _shelf.layout.height));
            _stock.style.translate = new Translate(0, -_slid);
            _trayFades.Update();
        }

        // Keys may go to a card that has slid out of sight.
        private void Reveal(VisualElement card)
        {
            var window = _shelf.worldBound;
            var place = card.worldBound;
            Slide(place.yMin < window.yMin ? place.yMin - window.yMin : Mathf.Max(0, place.yMax - window.yMax));
        }

        // The compact layout folds the design panel while both side panels do not fit. The question over the yard follows
        // its sizes.
        private void Arrange()
        {
            PlaceDesignActions(_yard.ClassListContains("slim"));
            var compact = _yard.ClassListContains("compact");
            if (compact == _compact)
            {
                if (compact && IsOpen("tray") && IsOpen("design") && _yard.layout.width < RoomForBoth)
                {
                    _yard.AddToClassList("design-shut");
                    MarkFolds();
                }
                return;
            }
            _compact = compact;
            _ask.EnableInClassList("compact", compact);
            _yard.RemoveFromClassList("tray-shut");
            _yard.EnableInClassList("design-shut", compact && _yard.layout.width < RoomForBoth);
            MarkFolds();
        }

        private void PlaceDesignActions(bool scroll)
        {
            var parent = scroll ? _details.contentContainer : _design;
            if (_designActions.parent == parent)
            {
                return;
            }
            var focused = _designActions.focusController.focusedElement as VisualElement;
            var keepFocus = focused != null && _designActions.Contains(focused);
            parent.Insert(scroll ? parent.childCount : _design.IndexOf(_details) + 1, _designActions);
            if (keepFocus)
            {
                focused.Focus();
            }
        }

        // Opens or folds a side panel. Where there is no room for both, opening one folds the other.
        private void Fold(string side)
        {
            CloseChoices();
            var open = !IsOpen(side);
            _yard.EnableInClassList(side + "-shut", !open);
            if (open && _yard.layout.width < RoomForBoth)
            {
                _yard.AddToClassList((side == "tray" ? "design" : "tray") + "-shut");
            }
            MarkFolds();
        }

        private bool IsOpen(string side)
        {
            return !_yard.ClassListContains(side + "-shut");
        }

        private void MarkFolds()
        {
            ButtonRole.Mark(_root.Q("tray-toggle"), "active", IsOpen("tray"));
            ButtonRole.Mark(_root.Q("design-toggle"), "active", IsOpen("design"));
            // A folded panel keeps its room, but the ship behind it is free to touch.
            _parts.pickingMode = IsOpen("tray") ? PickingMode.Position : PickingMode.Ignore;
            ShowActions();
        }

        private static bool Shown(VisualElement panel)
        {
            return panel.resolvedStyle.display != DisplayStyle.None;
        }

        // What a row takes: a row of icons only its buttons shown, since the row may reach past them; the modes their whole
        // bar.
        private static Rect Reach(VisualElement row)
        {
            if (!Shown(row))
            {
                return Rect.zero;
            }
            if (!row.ClassListContains("icons"))
            {
                return row.worldBound;
            }
            var reach = Rect.zero;
            for (var i = 0; i < row.childCount; i++)
            {
                var item = row[i];
                if (item is not Button || !Shown(item))
                {
                    continue;
                }
                var bound = item.worldBound;
                reach = reach.width <= 0 ? bound : Rect.MinMaxRect(Mathf.Min(reach.xMin, bound.xMin), Mathf.Min(reach.yMin, bound.yMin),
                    Mathf.Max(reach.xMax, bound.xMax), Mathf.Max(reach.yMax, bound.yMax));
            }
            return reach;
        }

        // The keys go back and forth between the two answers, and nowhere else.
        private void MoveWithinQuestion(NavigationMoveEvent evt)
        {
            var cancel = _ask.Q("ask-cancel");
            var yes = _ask.Q("ask-yes");
            evt.StopPropagation();
            _root.focusController.IgnoreEvent(evt);
            switch (evt.direction)
            {
                case NavigationMoveEvent.Direction.Left:
                    cancel.Focus();
                    break;
                case NavigationMoveEvent.Direction.Right:
                    yes.Focus();
                    break;
                case NavigationMoveEvent.Direction.Next:
                case NavigationMoveEvent.Direction.Previous:
                    (_root.focusController.focusedElement == cancel ? yes : cancel).Focus();
                    break;
            }
        }

        private void CloseOnCancel(NavigationCancelEvent evt)
        {
            if (GoBack())
            {
                evt.StopPropagation();
            }
        }

        private void CloseOnEscape(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Escape && GoBack())
            {
                evt.StopPropagation();
            }
        }

        private bool GoBack()
        {
            if (_kinds.IsOpen || _counts.IsOpen)
            {
                GameSound.Press(() => (_kinds.IsOpen ? _kinds : _counts).Close(true));
                return true;
            }
            if (Asking)
            {
                GameSound.Press(StopAsking);
                return true;
            }
            if (_designs.IsOpen)
            {
                GameSound.Press(_designs.Close);
                return true;
            }
            return false;
        }

        private void StopAsking()
        {
            if (Asking)
            {
                _ask.RemoveFromClassList("shown");
                if (_question.InList)
                {
                    _designs.Focus();
                }
                else
                {
                    Space.Focus();
                }
            }
        }

        private void PutQuestion()
        {
            var label = _root.Q<RoleText>("ask-question");
            if (_question.Name == null)
            {
                label.Say(_text.Get(_question.Ask));
            }
            else
            {
                label.SayAbout(name => _text.Format(_question.Ask, "name", name), _question.Name, QuestionWidth);
            }
            _root.Q<RoleText>("ask-note").Say(_text.Get(_question.Note));
            var yes = _root.Q<Button>("ask-yes");
            yes.text = _text.Get(_question.Yes);
            ButtonRole.Give(yes, _question.ForGood ? ButtonRole.Take : ButtonRole.TakeLight);
        }

        private void HideNames()
        {
            _tip.RemoveFromClassList("shown");
            HideName();
        }

        // An icon with no words is named while the mouse is over it, while it has the keys, and after a finger rests on it.
        // A finger that rested only asked for the name, so letting go does not press it.
        private void NameOnRequest(Button button)
        {
            button.RegisterCallback<PointerEnterEvent>(evt =>
            {
                if (evt.pointerType == UnityEngine.UIElements.PointerType.mouse)
                {
                    NameGlyph(button);
                }
            });
            button.RegisterCallback<FocusEvent>(_ =>
            {
                if (!_designs.GotBack(button) && !_kinds.GotBack(button) && !_counts.GotBack(button))
                {
                    NameGlyph(button);
                }
            });
            HearPresses(button, false);
        }

        private void NameGlyph(Button button)
        {
            ShowGlyphName(button);
            _nameEnd.ExecuteLater(NameShown);
        }

        private void CycleBalance()
        {
            BalanceVisibility = YardBalanceMode.Next(BalanceVisibility);
            BalanceModeChanged?.Invoke();
            YardBalanceMode.Store(BalanceVisibility);
            _balanceSign.Show((int)BalanceVisibility);
            NameBalance();
            NameGlyph(_balanceButton);
        }

        private void NameBalance()
        {
            _balanceButton.tooltip = _text.Get(BalanceVisibility switch
            {
                YardBalanceMode.Visibility.Always => "yard.balanceAlways",
                YardBalanceMode.Visibility.Off => "yard.balanceOff",
                _ => "yard.balanceTools"
            });
        }

        // Under the button, toward the middle: from its left edge on the left, back from its right edge on the right.
        private void ShowGlyphName(Button button)
        {
            if (button == _balanceButton)
            {
                NameBalanceInBench(button);
                return;
            }
            if (_actions.Contains(button))
            {
                NameAction(button);
                return;
            }
            ShowNameUnder(button, button.worldBound.yMax, button.worldBound.center.x < _yard.worldBound.center.x);
        }

        private void NameBalanceInBench(Button button)
        {
            const float gap = 8;
            var bench = Bench;
            var width = Mathf.Max(1, bench.width - 2 * gap);
            var line = _nameTip.MeasureTextSize(button.tooltip, width, VisualElement.MeasureMode.AtMost, 0,
                VisualElement.MeasureMode.Undefined);
            var height = line.y + _nameTip.resolvedStyle.paddingTop + _nameTip.resolvedStyle.paddingBottom;
            var top = Mathf.Clamp(button.worldBound.yMax + gap, bench.yMin, Mathf.Max(bench.yMin, bench.yMax - height));
            ShowNameUnder(button.tooltip, new Vector2(bench.xMax - gap, top), false, width);
        }

        // Beside those of the chosen part, where it covers neither. Where the other panel or its icons leave it no room, under
        // both of them, on the side that is free.
        private void NameAction(Button button)
        {
            var place = new Vector2(Actions.xMax + 7, button.worldBound.center.y);
            var history = _root.Q("history").worldBound;
            var end = button.worldBound.yMin < history.yMax ? Mathf.Min(Bench.xMax, history.xMin) : Bench.xMax;
            var width = _nameTip.MeasureTextSize(button.tooltip, 0, VisualElement.MeasureMode.Undefined, 0,
                VisualElement.MeasureMode.Undefined).x + _nameTip.resolvedStyle.paddingLeft + _nameTip.resolvedStyle.paddingRight;
            if (place.x + width <= end)
            {
                ShowNameAt(button.tooltip, place);
            }
            else
            {
                ShowNameUnder(button, Actions.yMax, IsOpen("tray"));
            }
        }

        private void ShowNameUnder(Button button, float bottom, bool left)
        {
            const float nameGap = 8;
            ShowNameUnder(button.tooltip, new Vector2(left ? button.worldBound.xMin : button.worldBound.xMax, bottom + nameGap), left);
        }

        private void ShowNameUnder(string name, Vector2 place, bool left, float width = 0)
        {
            HideName();
            var at = _nameTip.parent.WorldToLocal(place);
            _nameTip.text = name;
            NameWidth(width);
            _nameTip.style.left = at.x;
            _nameTip.style.top = at.y;
            _nameTip.EnableInClassList("under", left);
            _nameTip.EnableInClassList("under-end", !left);
            _nameTip.AddToClassList("shown");
        }

        private void EndReveal()
        {
            // A long frame can spend the time before the panel has been laid out.
            if (Time.frameCount - _revealFrame >= RevealFrames)
            {
                _revealing = false;
                _revealEnd.Pause();
            }
        }

        private void RevealStatus()
        {
            if (_revealing && _details.contentViewport.layout.height > 0)
            {
                var top = _details.contentContainer.WorldToLocal(_status.worldBound.min).y;
                var spare = _details.contentViewport.layout.height - _status.layout.height;
                // As little as brings all of it into sight, clear of the soft edges. Where they leave too little room it
                // sits in the middle. Reasons taller than the window show from their first line.
                var most = top - _edge.layout.height;
                var least = top + _edge.layout.height - spare;
                var offset = spare < 0 ? most : least > most ? top - spare / 2 : Mathf.Clamp(_details.scrollOffset.y, least, most);
                _details.scrollOffset = new Vector2(0, Mathf.Max(0, offset));
            }
        }

        // Names a part, or what its icon stands for, for a moment when a finger, the mouse or the focus gets there.
        // The design panel writes its own names.
        private void Name(VisualElement target)
        {
            for (var item = target; item != null && item != _root; item = item.parent)
            {
                if (!_kinds.IsOpen && !_counts.IsOpen && !string.IsNullOrEmpty(item.tooltip) && _shelf.Contains(item))
                {
                    ShowName(item);
                    _nameEnd.ExecuteLater(NameShown);
                    return;
                }
            }
        }

        private void ShowNameAt(string name, Vector2 place)
        {
            HideName();
            var at = _nameTip.parent.WorldToLocal(place);
            _nameTip.text = name;
            NameWidth(0);
            _nameTip.style.left = at.x;
            _nameTip.style.top = at.y;
            _nameTip.RemoveFromClassList("under");
            _nameTip.RemoveFromClassList("under-end");
            _nameTip.AddToClassList("shown");
        }

        private void HideName()
        {
            _nameTip.RemoveFromClassList("shown");
            _cardLabel.Hide();
            _cardPlace.Leave();
            _cardTurn.Pause();
            _namedCard = null;
        }

        // The card is a flat mark. Its name uses the same label as the selected part does.
        private void ShowName(VisualElement item)
        {
            foreach (var (module, card) in _cards)
            {
                if (card != item && !card.Contains(item))
                {
                    continue;
                }
                if (_namedCard != item)
                {
                    HideName();
                    _namedCard = item;
                    _cardLabel.Text.text = item.tooltip;
                    _cardLabel.Show(Effect(module).Icon);
                    _cardTurn.Resume();
                }
                return;
            }
        }

        private void PlaceCardName()
        {
            if (_namedCard?.panel == null || !Shown(_tray) || !Shown(_namedCard))
            {
                HideName();
                return;
            }
            if (!_cardLabel.Measured)
            {
                return;
            }
            var size = _cardLabel.Size;
            var anchor = _namedCard.worldBound;
            var around = new PartLabelPlace.Surroundings { Part = anchor, Bench = Bench, Actions = Actions };
            var marked = _cardPlace.Follow(0, anchor.center, size, _cardLabel.Head, around, Time.unscaledDeltaTime, out _);
            _cardLabel.Place(_cardPlace.Bead, _cardPlace.End(anchor), _cardPlace.Left, marked ? _cardPlace.Opacity : 0, _cardPlace.Fold, dot: false);
        }

        private void NameWidth(float width)
        {
            _nameTip.style.maxWidth = width > 0 ? new StyleLength(width) : StyleKeyword.Null;
            _nameTip.style.whiteSpace = width > 0 ? new StyleEnum<WhiteSpace>(WhiteSpace.Normal) : StyleKeyword.Null;
        }

        // Written beside the icon of a figure, and its name for whoever asks for it.
        private void Caption(string figure, string words)
        {
            var row = _root.Q(figure);
            row.tooltip = words;
            if (row.Q<Label>(className: "caption") is { } caption)
            {
                caption.text = words;
            }
        }

        // What the ship had before, with an arrow to what it gets now. Nothing if that stays the same.
        private void Compare(string label, string before, string after)
        {
            var was = _root.Q<Label>(label);
            was.text = before == after ? "" : before;
            was.style.display = before == after ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void ReadName(ChangeEvent<string> evt)
        {
            Renamed?.Invoke(evt.newValue);
        }

        private void Translate(ILocalizer text)
        {
            _text = text;
            NameBalance();
            _filter.Translate(text);
            _count.Translate(text);
            _designs.Translate(text);
            GameLanguage.ApplyFont(_root, text.Language);
            foreach (var name in Buttons)
            {
                _root.Q<Button>(name).text = text.Get("yard." + name);
            }
            // An icon has no words of its own.
            foreach (var name in Tools)
            {
                _root.Q(name).tooltip = text.Get("yard." + name);
            }
            foreach (var (name, key) in Glyphs)
            {
                _root.Q(name).tooltip = text.Get(key);
            }
            if (Asking)
            {
                PutQuestion();
            }
            _root.Q<Button>("ask-cancel").text = text.Get("yard.dismiss");
            _root.Q<Label>("designs-title").text = text.Get("yard.open");
            _root.Q<Label>("design-built-in").text = text.Get("yard.builtIn");
            _root.Q<Button>("designs-cancel").text = text.Get("yard.dismiss");
            _tip.RemoveFromClassList("shown");
            _nameTip.RemoveFromClassList("shown");
            _root.Q<Label>("included").text = text.Get("yard.included");
            Caption("cost-row", text.Get(_aboard == null ? "yard.cost" : "yard.refitCost"));
            foreach (var (figure, key) in Figures)
            {
                Caption(figure, text.Get(key));
            }
            foreach (var (module, card) in _cards)
            {
                var (icon, kind, name, value) = Effect(module);
                card.tooltip = ModuleName(module.Id);
                var effect = card.Q<Label>("effect");
                effect.tooltip = text.Get(name);
                effect.AddToClassList(icon);
                if (kind != null)
                {
                    effect.AddToClassList("hollow");
                    effect.AddToClassList("kind-" + kind);
                }
                effect.text = value;
            }
            HideTag();
            ShowDetails();
        }

        // Names an icon for a moment when a finger, the mouse or the focus gets there.
        private void ShowTip(VisualElement tool)
        {
            _tip.text = tool.tooltip;
            _tip.AddToClassList("shown");
            _tipEnd.ExecuteLater(1600);
        }

        private void ShowDetails()
        {
            _root.Q<Label>("energy").text = $"{_specs.EnergyCapacity:0}";
            _root.Q<Label>("charge").text = _specs.SolarChargePerSecond > 0 ? Charge(_specs.SolarChargePerSecond) : "-";
            _root.Q<Label>("burn").text = _burn > 0 ? Seconds((float)_burn) : "-";
            var weight = Weight(_specs);
            _root.Q<Label>("weight").text = weight;
            if (_aboard is { } aboard)
            {
                var previous = _root.Q<Label>("weight-was");
                previous.text = Weight(aboard);
                previous.style.visibility = previous.text == weight ? Visibility.Hidden : Visibility.Visible;
            }
            ShowGains();
            _root.Q<Label>("collect").text = _specs.SecondsPerPiece > 0 ? Seconds(_specs.SecondsPerPiece) : "-";
            ShowMessages();
        }

        // The heavier the ship, the less a tank adds to it.
        private void ShowGains()
        {
            foreach (var (module, card) in _cards)
            {
                if (module.FuelCapacity > 0)
                {
                    card.Q<Label>("effect").text = Effect(module).Value;
                }
            }
        }

        private void ShowMessages()
        {
            var messages = _shown is { } verdict ? verdict.Problems(_text, _catalog, _aboard != null, _askBalance) : new List<YardMessage>();
            var left = 0;
            if (_notice is { } notice)
            {
                // The answer to the last press must not hide what is wrong with the ship. Other reasons are only counted, tips are not.
                left = messages.FindAll(message => message.Level == MessageLevel.Warning).Count;
                messages.RemoveAll(message => message.Level != MessageLevel.Error);
                messages.Insert(0, new YardMessage(notice.Level, notice.Words()));
            }
            else if (messages.Count == 0 && _shown is { } fine)
            {
                // A ship as it came for a refit has nothing to check.
                var key = _aboard != null && !fine.Changed ? "yard.refitHint" : fine.Inspection.Checking ? "yard.checking" : "yard.complete";
                messages.Add(new YardMessage(MessageLevel.Info, _text.Get(key)));
            }
            _messages.Show(messages, left);
        }

        // The one thing a part adds: the icon of the figure it changes, what it counts for its colour, the name of that figure
        // and how much. A part that adds to no figure only holds the others in place, and says so.
        private (string Icon, string Kind, string Name, string Value) Effect(in ShipModule module)
        {
            var specs = new ShipSpecs();
            specs.Add(module);
            return specs switch
            {
                { CargoCapacity: > 0 } => ("package", "cargo", "hud.cargo", $"+{specs.CargoCapacity}"),
                { FuelCapacity: > 0 } => ("tank", "fuel", "yard.flights", Gain(module)),
                { SolarChargePerSecond: > 0 } => ("sun", "sunlight", "hud.sunlight", Charge(specs.SolarChargePerSecond)),
                { BurnSeconds: > 0 } => ("timer", "time", "yard.burn", Seconds(specs.BurnSeconds)),
                { SecondsPerPiece: > 0 } => ("magnet", "collect", "hud.collect", Seconds(specs.SecondsPerPiece)),
                _ => ("beam", null, "yard.structure", _text.Get("yard.structure"))
            };
        }

        // Flights with a full hold that one more of these gives this ship.
        private string Gain(in ShipModule module)
        {
            var next = _specs;
            next.Add(module);
            var flights = (next.FullRange - _specs.FullRange) / ShipSpecs.FirstFlight;
            return flights < 0.1 ? _text.Format("yard.less", "n", 0.1) : _text.Format("yard.gain", "n", Math.Round(flights, 1));
        }

        // A tank too small for the first flight still gets a ship to its pocket, with a stop to refuel.
        private string Flights(in ShipSpecs specs)
        {
            return specs.FuelCapacity > 0 && specs.FlightsPerRefuel == 0 ? _text.Format("yard.less", "n", 1) : $"{specs.FlightsPerRefuel}";
        }

        // With full tanks and a full hold.
        private string Weight(in ShipSpecs specs)
        {
            var weight = specs.Weight.Total(specs.CargoCapacity, specs.FuelCapacity);
            return _text.Format("yard.tonnes", "n", Math.Round(weight, weight < 100 ? 1 : 0));
        }

        private string Charge(float perSecond)
        {
            return _text.Format("yard.charge", "n", perSecond);
        }

        private string ModuleName(string id)
        {
            return YardVerdict.ModuleName(_text, id);
        }

        private string Seconds(float seconds)
        {
            return _text.Format("yard.seconds", "n", Mathf.Round(seconds * 100) / 100);
        }

        // A finger or the mouse on a card or an icon. Resting there long enough names it instead of pressing it.
        private sealed class ButtonPress
        {
            internal Button Button;
            internal IVisualElementScheduledItem Timer;
            internal bool Down;
            internal bool Named;
        }
    }
}
