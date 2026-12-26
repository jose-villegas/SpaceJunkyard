using System;
using System.Collections.Generic;
using Shared.Localization;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;
using Direction = UnityEngine.UIElements.NavigationMoveEvent.Direction;

namespace SpaceJunkyard.Presentation
{
    // A button on top of the list of parts opens the kinds to choose from inside the list, above the cards. The chosen kind
    // chosen again shows everything. The cards stay in catalogue order. The filter lives exactly as long as this visit to
    // the yard.
    internal sealed class PartsFilter
    {
        private readonly VisualElement _panel;
        private readonly VisualElement _tray;
        private readonly VisualElement _shelf;
        private readonly VisualElement _included;
        private readonly VisualElement _actions;
        private readonly IReadOnlyList<(ShipModule Module, Button Card)> _cards;
        private readonly Button _handle;
        private readonly FilterIcon _icon = new();
        // The sign before this one, on its way out.
        private readonly FilterIcon _past = new();
        private readonly ScrollView _options;
        private readonly EdgeFades _fades;
        private readonly List<Button> _buttons = new();
        // Around the buttons. These grow, and leave the size of the buttons to a press.
        private readonly List<VisualElement> _slots = new();
        // What a tap on each does.
        private readonly List<Action> _picks = new();
        // How far the choices are open, the new sign is there, and the cards of a new choice are.
        private readonly Glide _growth;
        private readonly Glide _sign;
        private readonly Glide _fresh;
        private readonly Action _beforeOpen;
        private readonly Action _chosen;
        private readonly Action<EventBase> _pressed;
        private readonly Action _closed;
        private ILocalizer _text;
        private Button _first;
        // The kind the list shows, or null for all of them.
        private Button _current;
        private PartKind _kind;
        // What the cards make way for, also while they come back.
        private int _room;
        private bool _covers;
        // The choices have the keys. Whatever takes them away closes the filter.
        private bool _focused;
        // The button gets the keys back.
        private bool _returned;

        internal bool IsOpen { get; private set; }

        // The way a button of the yard is pressed, and named for whoever asks, is up to the yard.
        internal PartsFilter(VisualElement root, IReadOnlyList<(ShipModule Module, Button Card)> cards,
            Action<Button, Action> connect, Action beforeOpen, Action chosen, Action<EventBase> pressed, Action closed)
        {
            _panel = root.Q("parts");
            _tray = root.Q("tray");
            _shelf = root.Q("shelf");
            _included = root.Q("included");
            _actions = root.Q("actions");
            _handle = root.Q<Button>("parts-filter");
            _options = root.Q<ScrollView>("filter-options");
            _cards = cards;
            _beforeOpen = beforeOpen;
            _chosen = chosen;
            _pressed = pressed;
            _closed = closed;
            _growth = new Glide(_panel, Grow);
            _sign = new Glide(_panel, share =>
            {
                _icon.style.opacity = share;
                _past.style.opacity = 1 - share;
            });
            var stock = root.Q("stock");
            _fresh = new Glide(_panel, share => stock.style.opacity = share);
            _handle.Add(_icon);
            _past.style.opacity = 0;
            _handle.Add(_past);
            _handle.Add(new VisualElement { name = "filter-ring", pickingMode = PickingMode.Ignore });
            connect(_handle, Toggle);
            // The keys colour its lower edge too, as long as they are in use.
            _handle.RegisterCallback<FocusEvent>(_ => _handle.MarkDirtyRepaint());
            _handle.RegisterCallback<BlurEvent>(_ => _handle.MarkDirtyRepaint());
            _options.contentContainer.AddToClassList("filter-grid");
            _fades = EdgeFades.Watch(_options);
            AddChoices();
            root.RegisterCallback<PointerDownEvent>(Outside, TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationMoveEvent>(_ => ShowFocus(), TrickleDown.TrickleDown);
            _panel.RegisterCallback<NavigationSubmitEvent>(_ => ShowFocus(), TrickleDown.TrickleDown);
            _panel.RegisterCallback<KeyDownEvent>(evt =>
            {
                // Android Back can send Escape or Cancel during touch use.
                if (evt.keyCode != KeyCode.Escape)
                {
                    ShowFocus();
                }
            }, TrickleDown.TrickleDown);
            root.RegisterCallback<FocusInEvent>(evt =>
            {
                if (_focused && evt.target is VisualElement item && item != _handle && !_options.Contains(item))
                {
                    Close(false);
                }
            });
            _panel.RegisterCallback<NavigationMoveEvent>(Move, TrickleDown.TrickleDown);
            _tray.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            foreach (var button in _buttons)
            {
                var caption = text.Get("filter." + button.name.Substring("filter-".Length));
                button.Q<Label>().text = caption;
                button.tooltip = caption;
            }
            NameHandle();
        }

        internal void Close(bool returnFocus)
        {
            if (!IsOpen)
            {
                return;
            }
            IsOpen = _focused = false;
            ButtonRole.Mark(_handle, "open", false);
            LetPick(false);
            _shelf.style.marginTop = 0;
            _growth.Go(0, UiMotion.Short);
            _closed();
            if (returnFocus && _handle.focusController.focusedElement != _handle)
            {
                _returned = true;
                _handle.Focus();
            }
        }

        // True once after the button got the keys back. The player just used it, so it need not be named.
        internal bool GotBack(Button button)
        {
            var back = _returned && button == _handle;
            _returned = false;
            return back;
        }

        private void AddChoices()
        {
            var seen = new HashSet<PartKind> { PartKind.None };
            foreach (var (module, card) in _cards)
            {
                _first ??= card;
                if (seen.Add(module.Kind))
                {
                    AddChoice(module.Kind);
                }
            }
        }

        private void AddChoice(PartKind kind)
        {
            var button = new Button { name = "filter-" + kind.ToString().ToLowerInvariant() };
            var icon = new FilterIcon();
            icon.Show(kind);
            button.AddToClassList("filter-choice");
            button.AddToClassList(ButtonRole.Choice);
            button.Add(icon);
            button.Add(new Label { pickingMode = PickingMode.Ignore });
            Action select = () => Select(button, kind);
            Action pick = () => GameSound.Press(select);
            button.clicked += pick;
            button.clickable.clickedWithEventInfo += _pressed;
            _picks.Add(pick);
            var slot = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            slot.AddToClassList("filter-slot");
            slot.Add(button);
            _options.Add(slot);
            _slots.Add(slot);
            _buttons.Add(button);
        }

        private void Select(Button choice, PartKind kind)
        {
            if (!IsOpen)
            {
                return;
            }
            var all = choice == _current;
            _current = all ? null : choice;
            foreach (var button in _buttons)
            {
                ButtonRole.Mark(button, "active", button == _current);
            }
            ButtonRole.Mark(_handle, "active", !all);
            _past.Show(_kind);
            _kind = all ? PartKind.None : kind;
            _icon.Show(_kind);
            _sign.Restart(UiMotion.Short);
            NameHandle();
            _included.style.display = all ? DisplayStyle.Flex : DisplayStyle.None;
            _first = null;
            foreach (var (module, card) in _cards)
            {
                var show = all || module.Kind == kind;
                card.focusable = show;
                card.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (show)
                {
                    _first ??= card;
                }
            }
            _chosen();
            _fresh.Restart(UiMotion.Short);
            Close(true);
        }

        private void NameHandle()
        {
            if (_text != null)
            {
                _handle.tooltip = _text.Format("yard.filter", "kind", _current == null ? _text.Get("filter.all") : _current.tooltip);
            }
        }

        private void Toggle()
        {
            if (IsOpen)
            {
                Close(true);
                return;
            }
            // A second finger cannot change the list underneath a held part.
            for (var i = 0; i < PointerId.maxPointers; i++)
            {
                if (_tray.panel.GetCapturingElement(i) is VisualElement held && held != _handle)
                {
                    GameSound.Await();
                    return;
                }
            }
            _beforeOpen();
            IsOpen = true;
            ButtonRole.Mark(_handle, "open", true);
            Arrange();
            LetPick(true);
            _growth.Go(1, UiMotion.Middle);
            _options.scrollOffset = Vector2.zero;
            // They take the keys once they are laid out.
            _handle.schedule.Execute(() =>
            {
                if (IsOpen)
                {
                    (_current ?? _buttons[0]).Focus();
                    _focused = true;
                }
            });
        }

        private void ShowFocus()
        {
            _panel.AddToClassList("filter-navigation");
            _handle.MarkDirtyRepaint();
        }

        private void Outside(PointerDownEvent evt)
        {
            _panel.RemoveFromClassList("filter-navigation");
            _handle.MarkDirtyRepaint();
            if (!IsOpen || evt.target is not VisualElement target || _handle.Contains(target) || target == _handle)
            {
                return;
            }
            if (_options.Contains(target) || target == _options)
            {
                PickEarly(evt, target);
                return;
            }
            Close(true);
            // A press that dismisses the options over a card, the ship or what can be done with a part ends here.
            if (target.name == "space" || target == _panel || target == _tray || _tray.Contains(target) || _actions.Contains(target))
            {
                End(evt);
            }
        }

        // Drawn small on its way, a choice still counts for all of its place. It counts at once, as no button follows this
        // finger.
        private void PickEarly(PointerDownEvent evt, VisualElement target)
        {
            if (evt.button != 0 || !_growth.Running || _buttons.Exists(button => button == target || button.Contains(target)))
            {
                return;
            }
            var place = _options.contentContainer.WorldToLocal(evt.position);
            var under = _slots.FindIndex(slot => slot.layout.Contains(place));
            if (under >= 0)
            {
                End(evt);
                _picks[under]();
                _pressed(evt);
                GameSound.Tap();
            }
        }

        private void End(PointerDownEvent evt)
        {
            evt.StopPropagation();
            _tray.focusController.IgnoreEvent(evt);
        }

        private void Arrange()
        {
            if (!IsOpen || float.IsNaN(_tray.layout.width) || _tray.layout.width <= 0)
            {
                return;
            }
            var grid = FilterGrid.Fit(_tray.layout.width, _tray.layout.height, _buttons.Count);
            var width = grid.Width + 2 * FilterGrid.Rim;
            // Each grows from its point closest to the button that opens them, which lies above.
            var from = _handle.parent.layout.x + _handle.layout.center.x - (_tray.layout.width - grid.Width) / 2;
            _options.style.width = width;
            // Rounded to pixels the last row can end a little lower, which is no reason to scroll or to fade.
            _options.style.height = grid.Height + 1;
            _options.style.left = (_tray.layout.width - width) / 2;
            _options.contentContainer.style.paddingLeft = FilterGrid.Rim;
            // A rounded viewport can be a fraction narrower than the row, which must not wrap for it.
            _options.contentContainer.style.width = width + 1;
            _options.EnableInClassList("narrow-labels", grid.Button < FilterGrid.Widest);
            for (var i = 0; i < _buttons.Count; i++)
            {
                var column = i % FilterGrid.Columns;
                _slots[i].style.width = grid.Button;
                _slots[i].style.marginRight = column == FilterGrid.Columns - 1 ? 0 : FilterGrid.Gap;
                _slots[i].style.marginTop = i < FilterGrid.Columns ? 0 : FilterGrid.Gap;
                _slots[i].style.transformOrigin =
                    new TransformOrigin(Mathf.Clamp(from - column * (grid.Button + FilterGrid.Gap), 0, grid.Button), 0);
            }
            (_room, _covers) = (grid.Room, grid.Covers);
            _shelf.style.marginTop = _covers ? 0 : _room;
            Grow(_growth.At);
        }

        // Everything is laid out where it ends, at once. This only draws it on its way there.
        private void Grow(float share)
        {
            var rests = !_growth.Running;
            var travels = !rests && !UiMotion.Reduced;
            _options.EnableInClassList("shown", IsOpen || !rests);
            _options.style.opacity = rests ? StyleKeyword.Null : UiMotion.Seen(share);
            var size = travels ? UiMotion.Grown(share) : StyleKeyword.Null;
            foreach (var slot in _slots)
            {
                slot.style.scale = size;
            }
            var place = IsOpen && !_covers ? _room : 0;
            _shelf.style.translate = travels ? new Translate(0, share * _room - place) : StyleKeyword.Null;
            // Drawn higher than it lies, it would end too early. So it reaches further down, and the tray cuts it off.
            _shelf.style.marginBottom = travels && place > 0 ? FilterGrid.End - place : StyleKeyword.Null;
            // Where they make way altogether.
            _shelf.style.opacity = rests || !_covers ? StyleKeyword.Null : 1 - share;
            _tray.EnableInClassList("covered", _covers && IsOpen && rests);
            if (rests)
            {
                // They were measured small.
                _fades.Refresh();
            }
        }

        // On its way out a choice can no longer be pressed, and the cards under it can.
        private void LetPick(bool pick)
        {
            var mode = pick ? PickingMode.Position : PickingMode.Ignore;
            foreach (var button in _buttons)
            {
                button.pickingMode = mode;
            }
            for (var window = _options.contentContainer; window != _tray; window = window.hierarchy.parent)
            {
                window.pickingMode = mode;
            }
        }

        private void Move(NavigationMoveEvent evt)
        {
            if (evt.target is not Button button)
            {
                return;
            }
            var target = IsOpen ? NextOption(button, evt.direction) : NextCard(button, evt.direction);
            if (target != null)
            {
                evt.StopPropagation();
                _tray.focusController.IgnoreEvent(evt);
                target.Focus();
            }
        }

        private Button NextCard(Button from, Direction direction)
        {
            if (from == _handle && direction is Direction.Down or Direction.Next)
            {
                return _first;
            }
            if (direction == Direction.Up && _first != null && _tray.Contains(from) && Mathf.Abs(from.layout.y - _first.layout.y) < 1)
            {
                return _handle;
            }
            return null;
        }

        private Button NextOption(Button from, Direction direction)
        {
            var i = _buttons.IndexOf(from);
            return i < 0 ? _current ?? _buttons[0] : _buttons[FilterGrid.Next(i, _buttons.Count, direction)];
        }
    }

    // Three choices to a row, as large as the panel lets them be.
    internal readonly struct FilterGrid
    {
        internal const int Columns = 3;
        internal const int Gap = 4;
        internal const int Widest = 60;
        // Pressed clay goes this far aside, and the window of the choices must not cut it.
        internal const int Rim = 3;
        private const int RowHeight = 48;
        // What the choices leave free at either side at least.
        private const int Side = 6;
        // Between the choices and the cards, and between the cards and the end of the panel.
        private const int Below = 6;
        internal const int End = 4;
        // Less than this of the cards is no use to anyone.
        private const int LeastCards = 40;

        internal readonly int Button;
        internal readonly int Height;
        internal readonly bool Covers;
        internal int Width => Columns * Button + (Columns - 1) * Gap;
        // What the cards make room for.
        internal int Room => Height + Below;

        private FilterGrid(int button, int height, bool covers)
        {
            Button = button;
            Height = height;
            Covers = covers;
        }

        // More rows than there is room for scroll.
        internal static FilterGrid Fit(float width, float height, int count)
        {
            var button = Mathf.Min(Widest, (Mathf.FloorToInt(width) - 2 * Side - (Columns - 1) * Gap) / Columns);
            var rows = (count + Columns - 1) / Columns;
            var most = Mathf.Max(RowHeight, Mathf.FloorToInt(height) - End);
            var high = Mathf.Min(rows * (RowHeight + Gap) - Gap, most);
            return new FilterGrid(button, high, most - high - Below < LeastCards);
        }

        // Where the keys go from here. Sideways they go through all of them, up and down they stop at the ends.
        internal static int Next(int from, int count, Direction direction)
        {
            return direction switch
            {
                Direction.Next or Direction.Right => (from + 1) % count,
                Direction.Previous or Direction.Left => (from + count - 1) % count,
                // The last row may be a short one.
                Direction.Down => from / Columns < (count - 1) / Columns ? Mathf.Min(count - 1, from + Columns) : from,
                Direction.Up => from < Columns ? from : from - Columns,
                _ => from
            };
        }
    }
}
