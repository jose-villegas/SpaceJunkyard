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
        private readonly IReadOnlyList<(ShipModule Module, Button Card)> _cards;
        private readonly Button _handle;
        private readonly FilterIcon _icon = new();
        private readonly ScrollView _options;
        private readonly List<Button> _buttons = new();
        private readonly Action _beforeOpen;
        private readonly Action _resetScroll;
        private ILocalizer _text;
        private Button _first;
        // The kind the list shows, or null for all of them.
        private Button _current;
        // The choices have the keys. Whatever takes them away closes the filter.
        private bool _focused;
        // The button gets the keys back.
        private bool _returned;

        internal bool IsOpen { get; private set; }

        // The way a button of the yard is pressed, and named for whoever asks, is up to the yard.
        internal PartsFilter(VisualElement root, IReadOnlyList<(ShipModule Module, Button Card)> cards,
            Action<Button, Action> connect, Action beforeOpen, Action resetScroll)
        {
            _panel = root.Q("parts");
            _tray = root.Q("tray");
            _shelf = root.Q("shelf");
            _included = root.Q("included");
            _handle = root.Q<Button>("parts-filter");
            _options = root.Q<ScrollView>("filter-options");
            _cards = cards;
            _beforeOpen = beforeOpen;
            _resetScroll = resetScroll;
            _handle.Add(_icon);
            _handle.Add(new VisualElement { name = "filter-ring", pickingMode = PickingMode.Ignore });
            connect(_handle, Toggle);
            _options.contentContainer.AddToClassList("filter-grid");
            EdgeFades.Watch(_options);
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
            _handle.RemoveFromClassList("open");
            _tray.RemoveFromClassList("filtering");
            MakeRoom(0, false);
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
            button.Add(icon);
            button.Add(new Label { pickingMode = PickingMode.Ignore });
            Action select = () => Select(button, kind);
            button.clicked += () => GameSound.Press(select);
            _options.Add(button);
            _buttons.Add(button);
        }

        private void Select(Button choice, PartKind kind)
        {
            if (!IsOpen)
            {
                return;
            }
            var all = choice == _current;
            _current?.RemoveFromClassList("active");
            _current = all ? null : choice;
            _current?.AddToClassList("active");
            _handle.EnableInClassList("active", !all);
            _icon.Show(all ? PartKind.None : kind);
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
            _resetScroll();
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
            _handle.AddToClassList("open");
            _tray.AddToClassList("filtering");
            Arrange();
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
        }

        private void Outside(PointerDownEvent evt)
        {
            _panel.RemoveFromClassList("filter-navigation");
            if (!IsOpen || evt.target is not VisualElement target || _handle.Contains(target) || target == _handle ||
                _options.Contains(target) || target == _options)
            {
                return;
            }
            Close(true);
            // A press that dismisses the options over a card or the ship ends here.
            if (target.name == "space" || target == _panel || target == _tray || _tray.Contains(target))
            {
                evt.StopPropagation();
                _tray.focusController.IgnoreEvent(evt);
            }
        }

        private void Arrange()
        {
            if (!IsOpen || float.IsNaN(_tray.layout.width) || _tray.layout.width <= 0)
            {
                return;
            }
            var grid = FilterGrid.Fit(_tray.layout.width, _tray.layout.height, _buttons.Count);
            var width = grid.Width + 2 * FilterGrid.Rim;
            _options.style.width = width;
            _options.style.height = grid.Height;
            _options.style.left = (_tray.layout.width - width) / 2;
            _options.contentContainer.style.paddingLeft = FilterGrid.Rim;
            // A rounded viewport can be a fraction narrower than the row, which must not wrap for it.
            _options.contentContainer.style.width = width + 1;
            _options.EnableInClassList("narrow-labels", grid.Button < FilterGrid.Widest);
            for (var i = 0; i < _buttons.Count; i++)
            {
                _buttons[i].style.width = grid.Button;
                _buttons[i].style.marginRight = (i + 1) % FilterGrid.Columns == 0 ? 0 : FilterGrid.Gap;
                _buttons[i].style.marginTop = i < FilterGrid.Columns ? 0 : FilterGrid.Gap;
            }
            MakeRoom(grid.Room, grid.Covers);
        }

        // Above the cards, or in place of them.
        private void MakeRoom(int room, bool covers)
        {
            _tray.EnableInClassList("covered", covers);
            _shelf.style.marginTop = covers ? 0 : room;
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
        private const int End = 4;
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
