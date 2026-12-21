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
    internal sealed class ShipyardHud : IDisposable
    {
        private const int MaxProblems = 2;
        private const long NameShown = 1600;
        // Holding a part this long only names it.
        private const long LongPress = 450;
        private const int Keys = -1;
        // In the compact layout, the width that takes both side panels and a bench for the handles between them.
        private const float RoomForBoth = 640;
        // How long the verdict is kept in view after a launch, while the panel opens and the verdict comes in.
        private const long RevealTime = 600;
        // The least width of a button in the bottom bar, as high as the bar, in points.
        private const float FingerWidth = 48;
        // How far a finger goes up or down the tray before it slides the tray instead of choosing a card.
        private const float SlideSlop = 8;
        private static readonly Dictionary<ShipNeeds, string> Essentials = new()
        {
            [ShipNeeds.Drive] = "drive.booster", [ShipNeeds.Fuel] = "tank.standard", [ShipNeeds.Power] = ShipClay.Wings,
            [ShipNeeds.Collector] = "collector.scoop", [ShipNeeds.Hold] = "hold.standard"
        };
        private static readonly string[] Buttons =
        {
            "remove", "blend", "undo", "reset", "example", "save", "open", "launch", "cancel"
        };
        private static readonly string[] Tools = { "place", "offset", "turn" };
        // The buttons between the mode buttons and Launch. Launch gives up room before their words go below 11 points.
        private static readonly string[] Middle = { "blend", "remove" };
        // The words beside the icons of the design panel. Each part in the tray shows the icon of the line it adds to.
        private static readonly Dictionary<string, string> Figures = new()
        {
            ["left-row"] = "yard.left", ["cargo-row"] = "hud.cargo", ["flights-row"] = "yard.flights",
            ["energy-row"] = "hud.energy", ["charge-row"] = "hud.sunlight", ["burn-row"] = "yard.burn",
            ["collect-row"] = "hud.collect"
        };

        private readonly VisualElement _root;
        private readonly VisualElement _yard;
        private readonly VisualElement _tray;
        private readonly VisualElement _shelf;
        private readonly VisualElement _stock;
        private readonly Button _launch;
        private readonly VisualElement _design;
        private readonly VisualElement _edits;
        private readonly VisualElement _tools;
        private readonly TextField _name;
        private readonly ScrollView _details;
        private readonly Label _status;
        private readonly IVisualElementScheduledItem _revealEnd;
        private readonly EdgeFades _trayFades;
        private readonly Label _tag;
        private readonly Label _tip;
        private readonly IVisualElementScheduledItem _tipEnd;
        private readonly Label _nameTip;
        private readonly IVisualElementScheduledItem _nameEnd;
        private readonly PartThumbnails _thumbnails;
        private readonly NumberDrum _cost;
        private readonly NumberDrum _left;
        private readonly NumberDrum _cargo;
        private readonly NumberDrum _flights;
        private readonly List<(ShipModule Module, Button Card)> _cards = new();
        private readonly List<string> _looseParts = new();
        // The latest press of each finger or mouse on a card, kept until that pointer presses again.
        private readonly Dictionary<int, CardPress> _presses = new();
        // Each finger or mouse pressed on the tray: where it started and was last, and whether it slid the tray.
        private readonly Dictionary<int, (Vector2 Start, Vector2 Last, bool Slid)> _strokes = new();
        private readonly YardBudget _budget;
        private readonly IDisposable _language;
        private ILocalizer _text;
        private ShipSpecs _specs;
        private ShipInspection _inspection;
        private bool _bare = true;
        // The capabilities of the ship as it arrived, if it is here for a refit.
        private ShipSpecs? _aboard;
        private bool _changed;
        private string _notice;
        private string _tagged;
        // The pointer whose release is activating a card, or keys.
        private int _activatedBy = Keys;
        private bool _compact;
        // How far the tray has slid up, in points.
        private float _slid;
        // A launch keeps the verdict in view.
        private bool _revealing;

        internal VisualElement Space { get; }
        internal bool Compact => _compact;
        // Changes whenever the screen or a panel changes size or place, so the free space needs measuring again.
        internal int Layout { get; private set; }
        internal string DefaultName => _text.Get("yard.name");
        // What the panels leave free, in points. A folded side panel leaves its side free.
        internal Rect Bench => Rect.MinMaxRect(Shown(_tray) ? _tray.worldBound.xMax : _yard.worldBound.xMin,
            _edits.worldBound.yMax, Shown(_design) ? _design.worldBound.xMin : _yard.worldBound.xMax, _tools.worldBound.yMin);

        internal event Action<string> Tapped;
        internal event Action<string, int, Vector2> DraggedOut;
        internal event Action<string> Renamed;

        internal ShipyardHud(VisualElement root, ShipCatalog catalog, in YardBudget budget)
        {
            _root = root;
            _budget = budget;
            Space = root.Q("space");
            _yard = root.Q("yard");
            _tray = root.Q("tray");
            _shelf = root.Q("shelf");
            _stock = root.Q("stock");
            _design = root.Q("design");
            _edits = root.Q("edits");
            _tools = root.Q("tools");
            _launch = root.Q<Button>("launch");
            // After the safe area has marked itself compact or not.
            _yard.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
            root.Q<Button>("tray-toggle").clicked += () => Fold("tray");
            root.Q<Button>("design-toggle").clicked += () => Fold("design");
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
            foreach (var part in new[] { Space, _tray, _design, _edits, _tools })
            {
                part.RegisterCallback<GeometryChangedEvent>(_ => Layout++);
            }
            _name = root.Q<TextField>("ship-name");
            _details = root.Q<ScrollView>("details");
            EdgeFades.Watch(_details);
            _status = root.Q<Label>("status");
            _revealEnd = _status.schedule.Execute(() => _revealing = false);
            _revealEnd.Pause();
            _status.RegisterCallback<GeometryChangedEvent>(_ => RevealStatus());
            _details.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => RevealStatus());
            foreach (var name in Middle)
            {
                KeepRoomForWords(root.Q<Button>(name));
            }
            _tag = root.Q<Label>("tag");
            _tip = root.Q<Label>("tool-tip");
            _tipEnd = _tip.schedule.Execute(() => _tip.RemoveFromClassList("shown"));
            _tipEnd.Pause();
            foreach (var name in Tools)
            {
                var tool = root.Q(name);
                tool.RegisterCallback<PointerEnterEvent>(_ => ShowTip(tool));
                tool.RegisterCallback<FocusEvent>(_ => ShowTip(tool));
            }
            _nameTip = root.Q<Label>("name-tip");
            _nameEnd = _nameTip.schedule.Execute(() => _nameTip.RemoveFromClassList("shown"));
            _nameEnd.Pause();
            root.RegisterCallback<PointerOverEvent>(evt => Name(evt.target as VisualElement));
            root.RegisterCallback<FocusInEvent>(evt => Name(evt.target as VisualElement));
            _cost = new NumberDrum(root.Q<Label>("cost"));
            _left = new NumberDrum(root.Q<Label>("left"));
            _cargo = new NumberDrum(root.Q<Label>("cargo"));
            _flights = new NumberDrum(root.Q<Label>("flights"));
            _name.RegisterValueChangedCallback(ReadName);
            _thumbnails = PartThumbnails.Load();
            foreach (var module in catalog.Modules)
            {
                if (!module.Root)
                {
                    AddCard(module);
                }
            }
            // The note about the hull takes the cell after the last card, so seven cards and the note fit four rows.
            root.Q("modules").Add(root.Q("included"));
            _language = GameLanguage.Watch(Translate);
        }

        public void Dispose()
        {
            _language.Dispose();
            _name.UnregisterValueChangedCallback(ReadName);
            _cost.Dispose();
            _left.Dispose();
            _cargo.Dispose();
            _flights.Dispose();
        }

        // The bench now holds a ship in service. Compare every change with it.
        internal void ShowRefit(in ShipSpecs aboard)
        {
            _aboard = _specs = aboard;
            _root.Q("yard").AddToClassList("refit");
            Translate(_text);
        }

        internal void On(string button, Action pressed)
        {
            _root.Q<Button>(button).clicked += () => GameSound.Press(pressed);
        }

        internal bool OverTray(Vector2 position)
        {
            return Shown(_tray) && _tray.worldBound.Contains(position);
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

        // Scrolls the verdict into view once the panel is laid out, and again if it changes for a moment after.
        internal void RevealVerdict()
        {
            _revealing = true;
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
                _root.Q(name).EnableInClassList("active", name == tool);
            }
        }

        // The field reports a name only once it loses focus.
        internal void CommitName()
        {
            if (_name.text != _name.value)
            {
                Renamed?.Invoke(_name.text);
            }
        }

        internal void Show(ShipDraft draft, in ShipInspection inspection, int selected)
        {
            _notice = null;
            var last = _specs;
            _specs = draft.Specs;
            _bare = draft.Blueprint.Parts.Count == 1;
            _changed = _aboard != null && draft.Changed;
            _cost.Show(Dollars(_budget.Cost(_specs.Price)), _specs.Price.CompareTo(last.Price));
            _left.Show(Dollars(_budget.Left(_specs.Price)), last.Price.CompareTo(_specs.Price));
            _cargo.Show($"{_specs.CargoCapacity}", _specs.CargoCapacity.CompareTo(last.CargoCapacity));
            _flights.Show($"{_specs.FlightsPerRefuel}", _specs.FlightsPerRefuel.CompareTo(last.FlightsPerRefuel));
            if (_aboard is { } aboard)
            {
                Compare("cargo-was", aboard.CargoCapacity, _specs.CargoCapacity);
                Compare("flights-was", aboard.FlightsPerRefuel, _specs.FlightsPerRefuel);
            }
            _root.Q("left").EnableInClassList("over", _budget.Over(_specs.Price) > 0);
            foreach (var (module, card) in _cards)
            {
                card.Q("price").EnableInClassList("over", _budget.Over(_specs.Price + module.Price) > 0);
            }
            _name.SetValueWithoutNotify(draft.Blueprint.Name);
            _root.Q("undo").SetEnabled(draft.CanUndo);
            _root.Q("remove").SetEnabled(selected >= 0);
            var soft = draft.IsSoft(selected);
            _root.Q("blend").SetEnabled(soft != null);
            _root.Q("blend").EnableInClassList("active", soft == true);
            Judge(draft.Blueprint, inspection);
        }

        // Updates the verdict on the design. A notice stays until the next edit.
        internal void Judge(ShipBlueprint blueprint, in ShipInspection inspection)
        {
            _inspection = inspection;
            _looseParts.Clear();
            for (var i = 0; i < blueprint.Parts.Count; i++)
            {
                var id = blueprint.Parts[i].Id;
                if ((inspection.Loose >> i & 1) != 0 && !_looseParts.Contains(id))
                {
                    _looseParts.Add(id);
                }
            }
            _root.Q("launch").EnableInClassList("ready", inspection.Ready);
            ShowDetails();
        }

        // Nothing may change once the ship is paid for, or while the habitat decides.
        internal void Lock(bool locked)
        {
            _root.SetEnabled(!locked);
        }

        internal void Notify(string key, bool problem)
        {
            _notice = key;
            ShowStatus(_text.Get(key), problem ? "warning" : "done");
            if (problem)
            {
                GameSound.Act(GameSound.Book.Refuse);
            }
        }

        internal void NotifyFull()
        {
            Notify("yard.full", true);
        }

        internal void ShowTag(string id, Vector2 position)
        {
            if (_tagged != id)
            {
                _tagged = id;
                _tag.text = ModuleName(id);
                _tag.style.display = DisplayStyle.Flex;
            }
            _tag.style.left = position.x;
            _tag.style.top = position.y;
        }

        internal void HideTag()
        {
            if (_tagged != null)
            {
                _tagged = null;
                _tag.style.display = DisplayStyle.None;
            }
        }

        // A picture of the part, what it adds and its price. Its name shows when asked for.
        private void AddCard(ShipModule module)
        {
            var card = new Button { name = module.Id };
            // Before the button's tap, which a placed part answers with its own sound.
            card.clicked += () => Take(card, module.Id);
            card.AddToClassList("card");
            var thumb = new VisualElement { name = "thumb", pickingMode = PickingMode.Ignore };
            thumb.AddToClassList("thumb");
            if (_thumbnails != null && _thumbnails.Find(module.Id) is { } picture)
            {
                thumb.style.backgroundImage = new StyleBackground(picture);
            }
            card.Add(thumb);
            // Its icon is drawn in front of the value.
            var effect = new Label { name = "effect" };
            effect.AddToClassList("effect");
            card.Add(effect);
            card.Add(new Label(Dollars(module.Price)) { name = "price", pickingMode = PickingMode.Ignore });
            // Before the button takes the pointer.
            card.RegisterCallback<PointerDownEvent>(evt => Press(card, evt.pointerId), TrickleDown.TrickleDown);
            // A click comes only from one of these two, after they trickle down.
            card.RegisterCallback<PointerUpEvent>(evt =>
            {
                _activatedBy = evt.pointerId;
                Lift(evt.pointerId);
            }, TrickleDown.TrickleDown);
            card.RegisterCallback<NavigationSubmitEvent>(_ => _activatedBy = Keys, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerCancelEvent>(evt => Lift(evt.pointerId), TrickleDown.TrickleDown);
            card.RegisterCallback<PointerCaptureOutEvent>(evt => Lift(evt.pointerId));
            card.RegisterCallback<PointerMoveEvent>(evt => PullOut(card, module.Id, evt));
            card.RegisterCallback<FocusEvent>(_ => Reveal(card));
            _root.Q("modules").Add(card);
            _cards.Add((module, card));
        }

        private void Take(Button card, string id)
        {
            // Keys and controllers always fit the part. A pointer that held this card until it was named does not, nor one
            // that slid the tray.
            if (_activatedBy != Keys && (Slid(_activatedBy) ||
                _presses.TryGetValue(_activatedBy, out var held) && held.Card == card && held.Named))
            {
                return;
            }
            GameSound.Press(() => Tapped?.Invoke(id));
        }

        private void Press(Button card, int pointer)
        {
            if (_presses.TryGetValue(pointer, out var earlier))
            {
                earlier.Timer.Pause();
            }
            var press = new CardPress { Card = card, Down = true };
            press.Timer = card.schedule.Execute(() => LongPressed(press, pointer)).StartingIn(LongPress);
            _presses[pointer] = press;
        }

        private void LongPressed(CardPress press, int pointer)
        {
            if (press.Down && press.Card.HasPointerCapture(pointer) && !Slid(pointer))
            {
                press.Named = true;
                ShowName(press.Card);
                // Named for as long as the finger rests.
                _nameEnd.Pause();
            }
        }

        // The finger lifted, the system took it back or the card lost it. A name it asked for fades after a moment.
        private void Lift(int pointer)
        {
            if (!_presses.TryGetValue(pointer, out var press) || !press.Down)
            {
                return;
            }
            press.Down = false;
            press.Timer.Pause();
            if (press.Named && !_presses.Values.Any(other => other.Down && other.Named))
            {
                _nameEnd.ExecuteLater(NameShown);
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
                _nameTip.RemoveFromClassList("shown");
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

        // The compact layout carries the launch button in the bottom bar, where it stays whatever folds, and folds the
        // design panel while both side panels do not fit.
        private void Arrange()
        {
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
            (compact ? _tools : _design).Add(_launch);
            _yard.RemoveFromClassList("tray-shut");
            _yard.EnableInClassList("design-shut", compact && _yard.layout.width < RoomForBoth);
            MarkFolds();
        }

        // Opens or folds a side panel. Where there is no room for both, opening one folds the other.
        private void Fold(string side)
        {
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
            _root.Q("tray-toggle").EnableInClassList("active", IsOpen("tray"));
            _root.Q("design-toggle").EnableInClassList("active", IsOpen("design"));
        }

        private static bool Shown(VisualElement panel)
        {
            return panel.resolvedStyle.display != DisplayStyle.None;
        }

        // An unseen copy of the button's words at 11 points, the least they shrink to, keeps the button that wide, and never
        // narrower than a finger.
        private static void KeepRoomForWords(Button button)
        {
            var words = new Label { name = button.name + "-least", pickingMode = PickingMode.Ignore };
            words.AddToClassList("least");
            button.Add(words);
            words.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                var sides = button.resolvedStyle.paddingLeft + button.resolvedStyle.paddingRight +
                    button.resolvedStyle.borderLeftWidth + button.resolvedStyle.borderRightWidth;
                button.style.minWidth = Mathf.Max(FingerWidth, Mathf.Ceil(evt.newRect.width + sides + 1));
            });
        }

        private void RevealStatus()
        {
            if (_revealing && _details.contentViewport.layout.height > 0)
            {
                _details.ScrollTo(_status);
            }
        }

        // Names a part, or what its icon stands for, for a moment when a finger, the mouse or the focus gets there.
        // The design panel writes its own names.
        private void Name(VisualElement target)
        {
            for (var item = target; item != null && item != _root; item = item.parent)
            {
                if (!string.IsNullOrEmpty(item.tooltip) && _tray.Contains(item))
                {
                    ShowName(item);
                    _nameEnd.ExecuteLater(NameShown);
                    return;
                }
            }
        }

        // Beside the tray, so the finger that asked does not cover it.
        private void ShowName(VisualElement item)
        {
            var at = _nameTip.parent.WorldToLocal(new Vector2(_tray.worldBound.xMax + 10, item.worldBound.center.y));
            _nameTip.text = item.tooltip;
            _nameTip.style.left = at.x;
            _nameTip.style.top = at.y;
            _nameTip.AddToClassList("shown");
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
        private void Compare(string label, int before, int after)
        {
            var was = _root.Q<Label>(label);
            was.text = before == after ? "" : $"{before}";
            was.style.display = before == after ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void ReadName(ChangeEvent<string> evt)
        {
            Renamed?.Invoke(evt.newValue);
        }

        private void Translate(ILocalizer text)
        {
            _text = text;
            GameLanguage.ApplyFont(_root, text.Language);
            foreach (var name in Buttons)
            {
                _root.Q<Button>(name).text = text.Get("yard." + name);
            }
            foreach (var name in Middle)
            {
                _root.Q<Label>(name + "-least").text = text.Get("yard." + name);
            }
            foreach (var name in Tools)
            {
                // An icon has no words of its own.
                _root.Q(name).tooltip = text.Get("yard." + name);
            }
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
                var (icon, name, value) = Effect(module);
                card.tooltip = ModuleName(module.Id);
                var effect = card.Q<Label>("effect");
                effect.tooltip = text.Get(name);
                effect.AddToClassList(icon);
                effect.text = value;
            }
            _tagged = null;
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
            _root.Q<Label>("burn").text = _specs.BurnSeconds > 0 ? Seconds(_specs.BurnSeconds) : "-";
            _root.Q<Label>("collect").text = _specs.SecondsPerPiece > 0 ? Seconds(_specs.SecondsPerPiece) : "-";
            if (_notice != null)
            {
                _status.text = _text.Get(_notice);
                return;
            }
            var lines = new List<string>();
            if (_inspection.Over > 0)
            {
                lines.Add(_text.Format("yard.over", "amount", Dollars(_inspection.Over)));
            }
            if (_bare)
            {
                lines.Add(_text.Get("yard.hint"));
            }
            if (!_specs.Flightworthy)
            {
                lines.Add(_text.Format("yard.missing", "parts", Missing()));
            }
            if (_looseParts.Count > 0)
            {
                lines.Add(_text.Format("yard.loose", "parts", string.Join(", ", _looseParts.ConvertAll(ModuleName))));
            }
            if (_inspection.WingsBlocked)
            {
                lines.Add(_text.Get("yard.blocked"));
            }
            if (_inspection.Stranded)
            {
                lines.Add(_text.Get("yard.stranded"));
            }
            if (_inspection.Dry)
            {
                lines.Add(_text.Get("yard.reserve"));
            }
            if (lines.Count == 0 && _aboard != null && !_changed)
            {
                ShowStatus(_text.Get("yard.refitHint"), "");
                return;
            }
            if (lines.Count == 0 && _inspection.Checking)
            {
                ShowStatus(_text.Get("yard.checking"), "");
                return;
            }
            var ready = lines.Count == 0;
            if (lines.Count > MaxProblems)
            {
                // The rest show up as these are fixed.
                lines.RemoveRange(MaxProblems, lines.Count - MaxProblems);
            }
            ShowStatus(ready ? _text.Get("yard.complete") : string.Join("\n", lines), ready ? "done" : "warning");
        }

        private void ShowStatus(string message, string mood)
        {
            _status.text = message;
            _status.EnableInClassList("done", mood == "done");
            _status.EnableInClassList("warning", mood == "warning");
        }

        private string Missing()
        {
            var names = new List<string>();
            foreach (var (need, module) in Essentials)
            {
                if ((_specs.Missing & need) != 0)
                {
                    names.Add(ModuleName(module));
                }
            }
            return string.Join(", ", names);
        }

        // The one thing a part adds: the icon of the figure it changes, the name of that figure and how much. A part that
        // adds to no figure only holds the others in place, and says so.
        private (string Icon, string Name, string Value) Effect(in ShipModule module)
        {
            var specs = new ShipSpecs();
            specs.Add(module);
            return specs switch
            {
                { CargoCapacity: > 0 } => ("package", "hud.cargo", $"+{specs.CargoCapacity}"),
                { FuelCapacity: > 0 } => ("tank", "yard.flights", $"+{specs.FlightsPerRefuel}"),
                { SolarChargePerSecond: > 0 } => ("sun", "hud.sunlight", Charge(specs.SolarChargePerSecond)),
                { BurnSeconds: > 0 } => ("timer", "yard.burn", Seconds(specs.BurnSeconds)),
                { SecondsPerPiece: > 0 } => ("magnet", "hud.collect", Seconds(specs.SecondsPerPiece)),
                _ => ("beam", "yard.structure", _text.Get("yard.structure"))
            };
        }

        private string Charge(float perSecond)
        {
            return _text.Format("yard.charge", "n", perSecond);
        }

        private string ModuleName(string id)
        {
            return _text.Get("module." + id);
        }

        private string Seconds(float seconds)
        {
            return _text.Format("yard.seconds", "n", Mathf.Round(seconds * 100) / 100);
        }

        private static string Dollars(long amount)
        {
            return amount < 0 ? $"-${-amount}" : $"${amount}";
        }

        // A finger or the mouse on a card. Resting there long enough names the part instead of fitting it.
        private sealed class CardPress
        {
            internal Button Card;
            internal IVisualElementScheduledItem Timer;
            internal bool Down;
            internal bool Named;
        }
    }
}
