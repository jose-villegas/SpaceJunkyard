using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Localization;
using Shared.Odometer;
using Shared.Press;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    internal sealed partial class ShipyardHud : IDisposable
    {
        private const long NameShown = 1600;
        internal const string NameButton = "name-edit";
        private const string OpenTitle = "yard.open";
        private const string UndoButton = "undo";
        private const string ResetButton = "reset";
        internal const string RemoveButton = "remove";
        private const string JoinButton = "blend";
        private const string LaunchButton = "launch";
        private const string CancelButton = "cancel";
        private const string MoneyLeft = "left-row";
        private const string Texts = "yard.";
        private const string IconName = "name.";
        // Of the size of a name, to its far end.
        private const float Whole = -100;
        private const float Half = -50;
        // Holding a part this long only names it, and so does a mouse that rests on its card.
        private const long LongPress = 450;
        private const int Keys = -1;
        // How long after an edit Launch and the messages keep the last verdict while the next is worked out. Most checks end
        // within it, and nothing flickers.
        private const long KeepTime = 300;
        // How far a finger goes up or down the tray before it slides the tray instead of choosing a card.
        private const float SlideSlop = 8;
        // A tap within so many seconds of another one, and so many points of its place, only repeats it.
        private const float DoubleTap = 0.3f;
        private const float SameSpot = 24;
        private static readonly string[] Tools = { "place", "offset", "turn" };
        private static readonly string[] BalancePictures = { "balance-tools", "balance-always", "balance-off" };
        // Icons with no words of their own, named on hover, focus and a long press.
        private static readonly Dictionary<string, string> Glyphs = new()
        {
            [JoinButton] = "yard.blend", [RemoveButton] = "yard.remove", [UndoButton] = "yard.undo", [ResetButton] = "yard.reset", ["open"] = OpenTitle,
            ["save"] = "yard.save", ["sculpt"] = "yard.sculpt"
        };
        // The icons of the panels.
        private static readonly Dictionary<string, string> Toggles = new()
        {
            ["parts-toggle"] = "yard.parts", ["edit-toggle"] = "yard.edit", ["tools-toggle"] = "yard.tools", ["design-toggle"] = "yard.design",
            ["messages-toggle"] = "yard.messages", ["launch-toggle"] = "yard.launch"
        };
        // The words beside the icons of the design panel. Each part in the tray shows the icon of the line it adds to.
        private static readonly Dictionary<string, string> Figures = new()
        {
            [MoneyLeft] = "yard.left", ["cargo-row"] = "hud.cargo", ["flights-row"] = "yard.flights",
            ["energy-row"] = "hud.energy", ["charge-row"] = "hud.sunlight", ["burn-row"] = "yard.burn", ["weight-row"] = "yard.weight",
            ["collect-row"] = "hud.collect"
        };
        private static readonly string[] MoreIcons = { "parts-filter", "parts-count", "designs-close", DesignList.MochiRow, DesignList.Row, DesignList.Bin, NameButton };
        // A tap names each of these once ever, and the one for the balance once in each state. Whoever owns the switch for tips
        // has to know them too, so that they begin anew with all others.
        internal static readonly TipEntry[] IconNames = Tools.Concat(Glyphs.Keys).Concat(Toggles.Keys).Concat(MoreIcons).Concat(BalancePictures)
            .Select(name => new TipEntry(IconName + name, MessageLevel.Info, true)).ToArray();

        private readonly VisualElement _root;
        private readonly VisualElement _yard;
        private readonly VisualElement _keys;
        private readonly VisualElement _tray;
        private readonly VisualElement _shelf;
        private readonly VisualElement _stock;
        private readonly Button _launch;
        private readonly VisualElement _launchFace;
        private readonly WaitingDots _checking;
        // On the badge of the rocket.
        private readonly WaitingDots _folded;
        private readonly IconDrum _joins;
        private readonly Question _question;
        private readonly TextField _name;
        private readonly Button _nameNow;
        private readonly NameView _naming;
        private readonly ScrollView _details;
        private readonly VisualElement _designActions;
        private readonly DesignList _designs;
        private readonly MessageBox _messages;
        private readonly IVisualElementScheduledItem _keepEnd;
        private readonly EdgeFades _trayFades;
        private readonly TrayChoice _kinds;
        private readonly TrayChoice _counts;
        private readonly PartsFilter _filter;
        private readonly PartsCount _copies;
        private readonly ChoiceRow _tools;
        private readonly Label _tag;
        private readonly PartNameLabel _partLabel;
        private readonly TipRules _iconNames = new(IconNames, Preferences.Store);
        private readonly Label _nameTip;
        private readonly IVisualElementScheduledItem _nameEnd;
        private readonly IVisualElementScheduledItem _rest;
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
        // How many messages there are.
        private int _count;
        // What the name that shows belongs to, and where the mouse rests on a card: on all of it or on its figure.
        private VisualElement _told;
        private (Button Card, VisualElement Item) _resting;
        private (string Id, int Count) _tagged;
        // How big the name was last laid out, or zero before the first time.
        private Vector2 _tagSize;
        // The pointer whose release is activating a card or an icon, or keys.
        private int _activatedBy = Keys;
        private bool _compact;
        // A part is chosen that something can be done with.
        private bool _chosen;
        // It has no copies.
        private bool _alone;
        // Where a kind or Remove was pressed, and until when a repeat of that goes nowhere, as what was there is gone.
        private Vector2 _spentAt;
        private float _spent;
        // How far the tray has slid up, in points.
        private float _slid;
        internal VisualElement Space { get; }
        internal float TagHead => _partLabel.Head;
        internal bool TagPlaced => _partLabel.Placed;
        internal bool Compact => _compact;
        internal bool ListingDesigns => _designs.IsOpen;
        internal bool Naming => _naming.IsOpen;
        // Changes whenever the screen or a panel changes size or place, so the free space needs measuring again.
        internal int Layout { get; private set; }
        internal string DefaultName => _text.Get("yard.name");
        internal YardBalanceMode.Visibility BalanceVisibility { get; private set; }
        internal bool BalanceError => _shown is { Inspection: { Unbalanced: true } };

        internal event Action TagMeasured;
        internal event Action<string> Tapped;
        // How many of a part the list gives from now on, and that the chosen part shall have as many.
        internal event Action<int> Counted;
        internal event Action Unlinked;
        internal event Action BalanceAsked;
        internal event Action BalanceModeChanged;
        internal event Action<string, int, Vector2> DraggedOut;
        // Of a refit, whose name has no file.
        internal event Action<string> Renamed;
        // By Back, with nothing done.
        internal event Action NameLeft;
        // For whatever reason the list closed.
        internal event Action DesignsLeft
        {
            add => _designs.Closed += value;
            remove => _designs.Closed -= value;
        }
        internal event Action<NameAct, string> Named
        {
            add => _naming.Submitted += value;
            remove => _naming.Submitted -= value;
        }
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
            _leftSide = root.Q("side-left");
            _rightSide = root.Q("side-right");
            _tray = root.Q("tray");
            _shelf = root.Q("shelf");
            _stock = root.Q("stock");
            _launch = root.Q<Button>("launch");
            _launchFace = _launch.Q(className: Presses.FaceClass);
            _checking = root.Q<WaitingDots>("launch-checking");
            _folded = root.Q<WaitingDots>("launch-waits");
            _joins = new IconDrum(root.Q("join-sign"), root.Q("joins-hard"), root.Q("joins-soft"), UiMotion.Long);
            _joins.Show(false, false);
            // After the safe area has marked itself compact or not.
            _yard.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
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
            Space.RegisterCallback<GeometryChangedEvent>(_ => Layout++);
            _name = root.Q<TextField>("ship-name");
            _nameNow = root.Q<Button>(NameButton);
            _details = root.Q<ScrollView>("details");
            _designActions = root.Q("design-actions");
            EdgeFades.Watch(_details);
            _messages = new MessageBox(root.Q<ScrollView>("status"));
            _askBalance = () => BalanceAsked?.Invoke();
            _keepEnd = _launch.schedule.Execute(ShowLatest);
            _keepEnd.Pause();
            _tag = root.Q<Label>("tag");
            _partLabel = new PartNameLabel(root, _tag);
            _tag.RegisterCallback<GeometryChangedEvent>(MeasureTag);
            _tools = new ChoiceRow(root.Q("modes"), Tools.Select(name => root.Q<Button>(name)));
            _nameTip = root.Q<Label>("name-tip");
            _nameEnd = _nameTip.schedule.Execute(HideNames);
            _nameEnd.Pause();
            _rest = root.schedule.Execute(NameResting);
            _rest.Pause();
            foreach (var name in Tools.Concat(Glyphs.Keys))
            {
                NameOnRequest(root.Q<Button>(name));
            }
            // Still to come, and a tap says so.
            ButtonLock.Set(root.Q<Button>("sculpt"), false);
            _balanceButton = root.Q<Button>("balance");
            _balanceSign = new StateSign(_balanceButton, still: "balance-picture", pictures: BalancePictures);
            BalanceVisibility = YardBalanceMode.Read();
            _balanceSign.Show((int)BalanceVisibility);
            // In this order, so that a tap names what it is set to now.
            Connect(_balanceButton, CycleBalance);
            NameOnRequest(_balanceButton);
            root.Q<Button>(RemoveButton).clickable.clickedWithEventInfo += evt =>
            {
                // Not if it was only named.
                if (!_chosen)
                {
                    Spend(evt);
                }
            };
            _designs = new DesignList(root, Space, (button, pressed) =>
            {
                NameOnRequest(button);
                Connect(button, pressed);
            });
            // The name of an icon that went with it.
            _designs.Closed += HideNames;
            _naming = new NameView(root, Connect);
            _naming.Closed += HideNames;
            var back = root.Q<Button>("designs-close");
            NameOnRequest(back);
            Connect(back, () => GoBack(true));
            NameOnRequest(_nameNow);
            // Back on a phone, and Escape, arrive as either event; whichever comes first closes, and the other finds it closed.
            // They come from the panel's root once a tap on nothing in particular has taken the focus away.
            _keys = root.panel.visualTree;
            _keys.RegisterCallback<NavigationCancelEvent>(CloseOnCancel);
            _keys.RegisterCallback<KeyDownEvent>(CloseOnEscape);
            // Before anything else hears it.
            root.RegisterCallback<PointerDownEvent>(StopRepeat, TrickleDown.TrickleDown);
            _cost = new NumberDrum(root.Q<Label>("cost"));
            _left = new NumberDrum(root.Q<Label>("left"));
            _cargo = new NumberDrum(root.Q<Label>("cargo"));
            _flights = new NumberDrum(root.Q<Label>("flights"));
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
            _parts = AddPanel(PartsPanel, PartsPanel);
            _design = AddPanel(DesignPanel, DesignPanel, iconIfNarrow: true);
            _reasons = AddPanel(MessagesPanel, MessagesPanel);
            _launching = AddPanel(LaunchPanel, LaunchButton);
            _panels = new[] { _parts, AddPanel("edit", "edit"), AddPanel("tools", "tools"), _design, _reasons, _launching };
            _news = root.Q("messages-place");
            _reasonBadge = root.Q<PanelBadge>("messages-state");
            _launchBadge = root.Q<PanelBadge>("launch-state");
            _parts.Changed += FoldParts;
            _design.Changed += FoldDesign;
            _reasons.Changed += ArrangeMessages;
            _reasons.Changed += ShowBadges;
            _launching.Changed += ShowBadges;
            var taken = new[] { PartsPanel, "edit", "tools", DesignPanel, MessagesPanel, LaunchPanel };
            _toast = new ScreenToast(_yard, taken.Select(name => root.Q(name)).ToArray()) { LastSeat = LastSeat };
            GameStore.OldGameChanged += OldGameChanged;
            _filter = new PartsFilter(root, _cards, _kinds, () => Slide(-_slid));
            _copies = new PartsCount(_counts, count =>
            {
                Counted?.Invoke(count);
                ShowPrices();
            }, () => Unlinked?.Invoke());
            _question = new Question(root);
            _language = GameLanguage.Watch(Translate);
            if (GameStore.OldGameFailed)
            {
                ShowReasons();
            }
        }

        public void Dispose()
        {
            GameStore.OldGameChanged -= OldGameChanged;
            HideNames();
            _toast.Dispose();
            foreach (var panel in _panels)
            {
                panel.Dispose();
            }
            _partLabel.Dispose();
            _language.Dispose();
            _question.Dispose();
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
            // There it stands above the figures and is written at once.
            _details.parent.Insert(0, _name);
            _name.isDelayed = true;
            _name.maxLength = FixedString64Bytes.UTF8MaxLengthInBytes;
            _name.RegisterValueChangedCallback(ReadName);
            Translate(_text);
        }

        internal void On(string name, Action pressed)
        {
            Connect(_root.Q<Button>(name), pressed);
        }

        // With its row of buttons, so that a part dropped there goes back too.
        internal bool OverTray(Vector2 position)
        {
            return _parts.IsOpen && _parts.Rest.Contains(position);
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
            var now = _root.Q("tool-now");
            foreach (var name in Tools)
            {
                now.EnableInClassList(name, name == tool);
            }
            _tools.Choose(Array.IndexOf(Tools, tool));
        }

        // The field reports a name only once it loses focus.
        internal void CommitName()
        {
            if (_aboard != null && _name.text != _name.value)
            {
                Renamed?.Invoke(_name.text);
            }
        }

        // A held part gets its check only once it is dropped, so the last verdict stays for as long.
        internal void Show(ShipDraft draft, in ShipInspection inspection, int selected, bool counted, bool held, bool waits)
        {
            var last = _specs;
            _specs = draft.Specs;
            _latest.Bare = draft.Blueprint.Parts.Count == 1;
            _latest.Changed = _aboard != null && draft.Changed;
            _cost.Show(MoneyText.Dollars(_budget.Cost(_specs.Price)), _specs.Price.CompareTo(last.Price));
            _left.Show(MoneyText.Dollars(_budget.Left(_specs.Price)), last.Price.CompareTo(_specs.Price));
            _cargo.Show($"{_specs.CargoCapacity}", _specs.CargoCapacity.CompareTo(last.CargoCapacity));
            _flights.Show(Flights(_specs), _specs.FlightsPerRefuel.CompareTo(last.FlightsPerRefuel));
            if (_aboard is { } aboard)
            {
                Compare("cargo-was", $"{aboard.CargoCapacity}", $"{_specs.CargoCapacity}");
                Compare("flights-was", Flights(aboard), Flights(_specs));
            }
            _design.Icon.Value = MoneyText.Dollars(_budget.Left(_specs.Price));
            foreach (var name in new[] { MoneyLeft, DesignPanel })
            {
                _root.Q(name).EnableInClassList("over", _budget.Over(_specs.Price) > 0);
            }
            ShowPrices();
            var gap = false;
            _partLabel.Body.EnableInClassList("counted", counted);
            var places = selected < 0 ? 0 : draft.Blueprint.Places(selected, out gap);
            _alone = places == 1;
            _copies.Show(counted ? places : 0, counted && gap);
            ShowName(draft.Blueprint.Name);
            Allow(UndoButton, draft.CanUndo || waits);
            Allow(ResetButton, draft.CanReset || waits);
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

        private void ShowName(string name)
        {
            _nameNow.Q<Label>().text = _nameNow.tooltip = name;
            if (_aboard != null)
            {
                _name.SetValueWithoutNotify(name);
            }
        }

        // Updates the verdict on the design.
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
            var role = inspection.State switch
            {
                LaunchState.Ready => ButtonRole.Go,
                LaunchState.Checking => ButtonRole.Plain,
                _ => ButtonRole.Refused
            };
            ButtonRole.Give(_launch, role);
            ButtonRole.Give(_launchFace, role);
            ShowDetails();
        }

        // Nothing may change once the ship is paid for, or while the habitat decides.
        internal void Lock(bool locked)
        {
            ButtonLock.Set(_root, !locked);
        }

        // Without an opener it is about the design that was pressed in the list.
        internal void Ask(string opener, Func<ILocalizer, QuestionText> words, Action chosen, Action keeping = null)
        {
            CloseChoices();
            HideNames();
            var button = opener == null ? _designs.Asked() : _root.Q<Button>(opener);
            _question.Ask(button, () => words(_text), chosen, () =>
            {
                _question.Close();
                keeping();
            }, returnFocus: () => ReturnKeys(opener == null ? null : button));
        }

        private void ReturnKeys(Button opener)
        {
            if (ListingDesigns)
            {
                _designs.Focus();
            }
            else if (opener == null && _naming.IsOpen)
            {
                _naming.Focus();
            }
            else
            {
                // Reset has nothing left to do then.
                (opener is { enabledInHierarchy: true } ? opener : Space).Focus();
            }
        }

        internal void ShowDesigns(string mochi, IReadOnlyList<DesignEntry> files, string onBench, bool opening = false)
        {
            CloseChoices();
            HideNames();
            _naming.Close();
            SayTitle(OpenTitle);
            _designs.Show(mochi, files, onBench, opening, takesKeys: !_question.IsOpen);
        }

        internal void CloseDesigns() => _designs.Close();

        internal void MarkDesign(string onBench) => _designs.MarkOnBench(onBench);

        internal void DesignTouched(VisualElement row) => _designs.Touched(row);

        internal void DropDesign(string path, Action gone) => _designs.Drop(path, gone);

        internal void EditName(string mode, string name)
        {
            CloseChoices();
            HideNames();
            _designs.Close();
            _design.Icon.Open();
            _naming.Show(mode, name);
            SayTitle(_naming.Title);
        }

        internal void FollowName(bool saved)
        {
            if (_naming.Follow(saved))
            {
                SayTitle(_naming.Title);
            }
        }

        internal void ProposeName(string name) => _naming.Propose(name);

        internal void KnowNames(Func<string, NameUse> uses) => _naming.Know(uses);

        internal void RefuseName(string key)
        {
            _naming.Refuse(key);
            GameSound.Act(GameSound.Book?.Refuse);
        }

        internal void CloseName()
        {
            if (_naming.IsOpen)
            {
                _naming.Close();
                Space.Focus();
            }
        }

        private void SayTitle(string key)
        {
            _root.Q<Label>("designs-title").text = _text.Get(key);
        }

        // How big the name is, for the yard to find it a place, or nothing yet. A new text is laid out later in the same
        // frame, and if it is not as big as the last one, TagMeasured says so.
        internal bool ShowTag(string id, int count, out Vector2 size)
        {
            if (_tagged != (id, count))
            {
                var same = _tagged.Id == id;
                _tagged = (id, count);
                _tag.text = count > 1 ? $"{ModuleName(id)} \u00d7{count}" : ModuleName(id);
                if (same)
                {
                    // Another number on a name that is there. It stays in sight.
                    size = _partLabel.Size;
                    return _partLabel.Measured;
                }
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
            _partLabel.Place(bead, mark, left, opacity, fold);
        }

        internal void GrowTag(float amount) => _partLabel.Grow(amount);

        internal void HideTag()
        {
            if (_tagged != default)
            {
                _tagged = default;
                _partLabel.Hide();
            }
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
                var price = module.Price * _copies.Now;
                var label = card.Q<Label>("price");
                label.text = _copies.Now > 1 ? $"\u00d7{_copies.Now} {MoneyText.Dollars(price)}" : MoneyText.Dollars(price);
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
            card.Add(new Label(MoneyText.Dollars(module.Price)) { name = "price", pickingMode = PickingMode.Ignore });
            HearPresses(card, true);
            card.RegisterCallback<PointerMoveEvent>(evt => PullOut(card, module.Id, evt));
            card.RegisterCallback<FocusEvent>(evt =>
            {
                Reveal(card);
                if (ByKeys(evt))
                {
                    NameCard(card, card);
                }
            });
            NameAtRest(card, effect);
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
            _rest.Pause();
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
            if (press.Down && press.Button.HasPointerCapture(pointer) && !Slid(pointer) && !string.IsNullOrEmpty(press.Button.tooltip))
            {
                press.Named = true;
                if (_tray.Contains(press.Button))
                {
                    NameCard(press.Button, press.Button);
                }
                else
                {
                    NameGlyph(press.Button);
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

        // A disabled button hears no finger lift, so it lets go of any still on it. The keys go back to the ship.
        private void Allow(string name, bool allowed)
        {
            var button = _root.Q<Button>(name);
            // Asked first, as a disabled button may have lost them already.
            var hasKeys = _root.focusController?.focusedElement == button;
            ButtonLock.Set(button, allowed);
            if (allowed)
            {
                return;
            }
            LetGo(button);
            if (hasKeys)
            {
                Space.Focus();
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
            if (selected >= 0 && !_chosen)
            {
                // A press on Remove means this one.
                _spent = 0;
            }
            _chosen = selected >= 0;
            Allow(RemoveButton, _chosen);
            var soft = draft.IsSoft(selected);
            Allow(JoinButton, soft != null);
            ButtonRole.Mark(_root.Q(JoinButton), "active", soft == true);
            _joins.Show(soft == true, !UiMotion.Reduced);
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
                HideNames();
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

        // On the smallest screens the buttons at the foot of the design scroll with its figures.
        private void Arrange()
        {
            _compact = _yard.ClassListContains("compact");
            PlaceDesignActions(_yard.ClassListContains("narrow"));
            ArrangeMessages();
        }

        private void PlaceDesignActions(bool scroll)
        {
            var parent = scroll ? _details.contentContainer : _details.parent;
            if (_designActions.parent == parent)
            {
                return;
            }
            var focused = _designActions.focusController.focusedElement as VisualElement;
            var keepFocus = focused != null && _designActions.Contains(focused);
            parent.Insert(scroll ? parent.childCount : parent.IndexOf(_details) + 1, _designActions);
            if (keepFocus)
            {
                focused.Focus();
            }
        }

        private static bool Shown(VisualElement panel)
        {
            return panel.resolvedStyle.display != DisplayStyle.None;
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

        private bool GoBack(bool button = false)
        {
            if (_kinds.IsOpen || _counts.IsOpen)
            {
                GameSound.Press(() => (_kinds.IsOpen ? _kinds : _counts).Close(true));
                return true;
            }
            if (_naming.IsOpen)
            {
                // Back puts the keyboard away first.
                if (button || !_naming.LeftField && !_naming.Blur())
                {
                    GameSound.Press(() =>
                    {
                        CloseName();
                        NameLeft?.Invoke();
                    });
                }
                return true;
            }
            if (_designs.IsOpen)
            {
                GameSound.Press(_designs.Close);
                return true;
            }
            return false;
        }

        private void HideNames()
        {
            _nameTip.RemoveFromClassList("shown");
            _told = null;
        }

        // An icon with no words is named as the mouse or the keys get to it, and after a finger rests on it. A finger that rested
        // only asked for the name, so letting go does not press it. Without being asked it is named once, with its first use.
        private void NameOnRequest(Button button)
        {
            button.RegisterCallback<PointerEnterEvent>(evt =>
            {
                if (evt.pointerType == UnityEngine.UIElements.PointerType.mouse)
                {
                    NameGlyph(button);
                }
            });
            button.RegisterCallback<FocusEvent>(evt =>
            {
                if (ByKeys(evt))
                {
                    NameGlyph(button);
                }
            });
            button.clicked += () =>
            {
                if (!OnlyNamed(button) && _iconNames.Introduce(NameId(button)))
                {
                    NameGlyph(button);
                }
            };
            HearPresses(button, false);
        }

        // Only keys and controllers go a way. A tap, and whoever gives the focus back, has none.
        private static bool ByKeys(FocusEvent evt) => evt.direction > FocusChangeDirection.none;

        private string NameId(Button button)
        {
            return IconName + (button == _balanceButton ? BalancePictures[(int)BalanceVisibility] : button.name);
        }

        private void NameGlyph(Button button)
        {
            _iconNames.MarkDone(NameId(button));
            ShowName(button, button.tooltip);
        }

        private void NameCard(Button card, VisualElement item)
        {
            ShowName(card, item.tooltip);
        }

        // Only a mouse that stays names a card, or its figure. One that presses or carries something does not ask.
        private void NameAtRest(Button card, VisualElement figure)
        {
            card.RegisterCallback<PointerEnterEvent>(evt => Rest(evt, card));
            figure.RegisterCallback<PointerEnterEvent>(evt => Rest(evt, figure));
            figure.RegisterCallback<PointerLeaveEvent>(evt => Rest(evt, card));
            card.RegisterCallback<PointerLeaveEvent>(_ => _rest.Pause());

            void Rest(IPointerEvent evt, VisualElement item)
            {
                if (evt.pointerType == UnityEngine.UIElements.PointerType.mouse && evt.pressedButtons == 0)
                {
                    _resting = (card, item);
                    _rest.ExecuteLater(LongPress);
                }
            }
        }

        private void NameResting()
        {
            if (!_kinds.IsOpen && !_counts.IsOpen)
            {
                NameCard(_resting.Card, _resting.Item);
            }
        }

        private void CycleBalance()
        {
            if (_told == _balanceButton)
            {
                // It names the state that ends now.
                HideNames();
            }
            BalanceVisibility = YardBalanceMode.Next(BalanceVisibility);
            BalanceModeChanged?.Invoke();
            YardBalanceMode.Store(BalanceVisibility);
            _balanceSign.Show((int)BalanceVisibility);
            NameBalance();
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

        // For a moment. Below a button in the upper half of the screen and above one in the lower half, from its outer edge towards
        // the middle. That would cover other cards or tools, so the names of those stand beside their panel.
        private void ShowName(Button button, string words)
        {
            HideNames();
            // The row of a design has one only if it is cut.
            if (string.IsNullOrEmpty(words))
            {
                return;
            }
            // Pressed clay is wider for a moment.
            var (box, middle) = (button.parent.LocalToWorld(button.layout), _yard.worldBound.center);
            var (left, above) = (box.center.x < middle.x, box.center.y > middle.y);
            var at = new Vector2(left ? box.xMin : box.xMax, above ? box.yMin - NameGap : box.yMax + NameGap);
            var (across, along) = (left ? 0 : Whole, above ? Whole : 0);
            if (_tray.Contains(button) || Array.IndexOf(Tools, button.name) >= 0)
            {
                at = new Vector2(_leftSide.worldBound.xMax + BesideGap, box.center.y);
                (across, along) = (0, Half);
            }
            at = _nameTip.parent.WorldToLocal(at);
            _nameTip.text = words;
            (_nameTip.style.left, _nameTip.style.top) = (at.x, at.y);
            _nameTip.style.translate = new Translate(Length.Percent(across), Length.Percent(along));
            _nameTip.AddToClassList("shown");
            _told = button;
            _nameEnd.ExecuteLater(NameShown);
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
            _copies.Translate(text);
            // What it says is over in the other language.
            _toast.Hide();
            _designs.Translate(text);
            _naming.Translate(text);
            SayTitle(_naming.IsOpen ? _naming.Title : OpenTitle);
            _root.Q("designs-close").tooltip = text.Get("menu.back");
            GameLanguage.ApplyFont(_root, text.Language);
            foreach (var name in new[] { LaunchButton, CancelButton })
            {
                _root.Q(name).Q<Label>().text = text.Get(Texts + name);
            }
            // An icon has no words of its own.
            foreach (var name in Tools)
            {
                _root.Q(name).tooltip = text.Get(Texts + name);
            }
            foreach (var (name, key) in Glyphs.Concat(Toggles))
            {
                _root.Q(name).tooltip = text.Get(key);
            }
            _question.Refresh();
            HideNames();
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
