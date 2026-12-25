using System;
using System.Collections.Generic;
using Shared.Localization;
using Shared.Press;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;
using Direction = UnityEngine.UIElements.NavigationMoveEvent.Direction;

namespace SpaceJunkyard.Presentation
{
    // The cards stay in catalogue order. The filter lives exactly as long as this visit to the yard.
    internal sealed class PartsFilter
    {
        private readonly VisualElement _yard;
        private readonly VisualElement _tray;
        private readonly VisualElement _design;
        private readonly VisualElement _included;
        private readonly IReadOnlyList<(ShipModule Module, Button Card)> _cards;
        private readonly TraySurface _surface = new();
        private readonly Button _handle = new() { name = "parts-filter" };
        private readonly FilterIcon _icon = new(true);
        private readonly VisualElement _dot = new() { name = "filter-dot", pickingMode = PickingMode.Ignore };
        private readonly VisualElement _center = new() { pickingMode = PickingMode.Ignore };
        private readonly ScrollView _options = new() { name = "filter-options" };
        private readonly List<Button> _buttons = new();
        private readonly Action _beforeOpen;
        private readonly Action _resetScroll;
        private Button _first;
        private Button _current;
        private int _columns;

        internal bool IsOpen { get; private set; }
        internal Rect Handle => _handle.worldBound;

        internal PartsFilter(VisualElement root, IReadOnlyList<(ShipModule Module, Button Card)> cards,
            Action beforeOpen, Action resetScroll)
        {
            _yard = root.Q("yard");
            _design = root.Q("design");
            _tray = root.Q("tray");
            _included = root.Q("included");
            _cards = cards;
            _beforeOpen = beforeOpen;
            _resetScroll = resetScroll;
            _tray.Insert(0, _surface);
            _tray.Insert(1, _handle);
            _tray.Insert(2, _options);
            var face = new VisualElement { name = "filter-face", pickingMode = PickingMode.Ignore };
            // The tab around it is drawn with the tray, so only what lies on it gives way.
            face.AddToClassList(Presses.FaceClass);
            face.Add(_icon);
            _dot.Add(_center);
            face.Add(_dot);
            face.RegisterCallback<GeometryChangedEvent>(_ => ArrangeDot());
            _handle.Add(face);
            _handle.AddToClassList(ButtonRole.Choice);
            _handle.clicked += () => GameSound.Press(Toggle);
            _options.contentContainer.AddToClassList("filter-grid");
            _options.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            EdgeFades.Watch(_options);
            AddChoices();
            root.RegisterCallback<PointerDownEvent>(Outside, TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationMoveEvent>(_ => ShowFocus(), TrickleDown.TrickleDown);
            _tray.RegisterCallback<NavigationSubmitEvent>(_ => ShowFocus(), TrickleDown.TrickleDown);
            _tray.RegisterCallback<KeyDownEvent>(evt =>
            {
                // Android Back can send Escape or Cancel during touch use.
                if (evt.keyCode != KeyCode.Escape)
                {
                    ShowFocus();
                }
            }, TrickleDown.TrickleDown);
            root.RegisterCallback<FocusInEvent>(evt =>
            {
                if (_options.ClassListContains("revealed") && evt.target is VisualElement item &&
                    item != _handle && !_options.Contains(item))
                {
                    Close(false);
                }
            });
            _tray.RegisterCallback<NavigationMoveEvent>(Move, TrickleDown.TrickleDown);
            _tray.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
            _yard.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
            _design.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
        }

        internal void Translate(ILocalizer text)
        {
            foreach (var button in _buttons)
            {
                var caption = text.Get("filter." + button.name.Substring("filter-".Length));
                button.Q<Label>().text = caption;
                button.tooltip = caption;
            }
            _handle.tooltip = _current.tooltip;
        }

        internal void Close(bool returnFocus)
        {
            if (!IsOpen)
            {
                return;
            }
            IsOpen = false;
            _tray.RemoveFromClassList("filtering");
            _options.RemoveFromClassList("revealed");
            _surface.Resize(null, returnFocus);
            if (returnFocus)
            {
                _handle.Focus();
            }
        }

        private void ArrangeDot()
        {
            if (!_handle.ClassListContains("active"))
            {
                _icon.style.translate = StyleKeyword.Null;
                return;
            }
            // Snap both circles to whole pixels, even when the tab is an odd number of pixels wide.
            var scale = _handle.panel.scaledPixelsPerPoint;
            var middle = _dot.parent.contentRect.center.x * scale;
            var left = Mathf.Round(middle - 2.75f * scale);
            var radius = middle - left;
            _dot.style.left = left / scale;
            _dot.style.top = Mathf.Round(5.5f * scale - radius) / scale;
            _dot.style.width = _dot.style.height = 2 * radius / scale;
            var ring = Mathf.Round(1.1f * scale) / scale;
            _center.style.left = _center.style.right = _center.style.top = _center.style.bottom = ring;
            _icon.style.translate = new Translate(0, Mathf.Round(3.75f * scale) / scale);
        }

        private void AddChoices()
        {
            var seen = new HashSet<PartKind> { PartKind.None };
            _current = AddChoice(PartKind.None, "all");
            foreach (var (module, card) in _cards)
            {
                _first ??= card;
                if (seen.Add(module.Kind))
                {
                    AddChoice(module.Kind, module.Kind.ToString().ToLowerInvariant());
                }
            }
        }

        private Button AddChoice(PartKind kind, string key)
        {
            var button = new Button { name = "filter-" + key };
            var icon = new FilterIcon(false);
            var all = kind == PartKind.None;
            icon.Show(kind);
            button.AddToClassList("filter-choice");
            button.AddToClassList(ButtonRole.Choice);
            button.EnableInClassList("active", all);
            button.Add(icon);
            button.Add(new Label { pickingMode = PickingMode.Ignore });
            Action select = () => Select(button, kind);
            button.clicked += () => GameSound.Press(select);
            _options.Add(button);
            _buttons.Add(button);
            return button;
        }

        private void Select(Button choice, PartKind kind)
        {
            if (!IsOpen)
            {
                return;
            }
            var all = kind == PartKind.None;
            _current.RemoveFromClassList("active");
            _current = choice;
            _current.AddToClassList("active");
            _handle.tooltip = choice.tooltip;
            _handle.EnableInClassList("active", !all);
            _icon.Show(kind);
            ArrangeDot();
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
            _tray.AddToClassList("filtering");
            Arrange(true);
            _options.scrollOffset = Vector2.zero;
            _handle.schedule.Execute(() =>
            {
                if (IsOpen)
                {
                    _current.Focus();
                    _options.AddToClassList("revealed");
                }
            });
        }

        private void ShowFocus()
        {
            _tray.AddToClassList("filter-navigation");
        }

        private void Outside(PointerDownEvent evt)
        {
            _tray.RemoveFromClassList("filter-navigation");
            if (!IsOpen || evt.target is not VisualElement target || _handle.Contains(target) || target == _handle ||
                _options.Contains(target) || target == _options)
            {
                return;
            }
            Close(true);
            // A press that dismisses the options over a card or the ship ends here.
            if (target.name == "space" || target == _tray || _tray.Contains(target))
            {
                evt.StopPropagation();
                _tray.focusController.IgnoreEvent(evt);
            }
        }

        private void Arrange(bool animate = false)
        {
            if (!IsOpen)
            {
                return;
            }
            var right = _design.resolvedStyle.display == DisplayStyle.None ? _yard.worldBound.xMax - 8 : _design.worldBound.xMin - 6;
            var room = right - _tray.worldBound.xMax;
            var grid = FilterGrid.Fit(room, _tray.layout.height, _buttons.Count);
            _columns = grid.Columns;
            _options.style.width = grid.Width;
            _options.contentContainer.style.width = grid.Width;
            _options.style.height = grid.Height;
            _tray.EnableInClassList("tight-filter", grid.Gap == 2);
            var buttonWidth = grid.Step - grid.Gap;
            _options.EnableInClassList("narrow-labels", buttonWidth < 48);
            // A rounded viewport can be a fraction narrower than the row. Leave the trailing gap free.
            for (var i = 0; i < _buttons.Count; i++)
            {
                _buttons[i].style.width = buttonWidth;
                _buttons[i].style.marginRight = (i + 1) % grid.Columns == 0 ? 0 : grid.Gap;
                _buttons[i].style.marginTop = i < grid.Columns ? 0 : 4;
            }
            _surface.Resize(new Vector2(grid.Width + 46, grid.Height + 6), animate);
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
            if (direction == Direction.Up && from != _handle && _first != null && Mathf.Abs(from.layout.y - _first.layout.y) < 1)
            {
                return _handle;
            }
            return null;
        }

        private Button NextOption(Button from, Direction direction)
        {
            var i = _buttons.IndexOf(from);
            var count = _buttons.Count;
            if (i < 0)
            {
                return _current;
            }
            var next = direction switch
            {
                Direction.Next or Direction.Right => (i + 1) % count,
                Direction.Previous or Direction.Left => (i + count - 1) % count,
                Direction.Down => Mathf.Min(count - 1, i + _columns),
                Direction.Up => Mathf.Max(0, i - _columns),
                _ => i
            };
            return _buttons[next];
        }
    }

    internal readonly struct FilterGrid
    {
        internal readonly int Columns;
        internal readonly int Step;
        internal readonly int Height;
        internal int Gap => Step < 53 ? 2 : 4;
        internal int Width => Columns * Step;

        private FilterGrid(int columns, int step, int height)
        {
            Columns = columns;
            Step = step;
            Height = height;
        }

        internal static FilterGrid Fit(float room, float height, int count)
        {
            // The handle has its own 44 points. Leave room for the curve below the last row.
            var available = Mathf.FloorToInt(room) - 46;
            var columns = available >= count * 53 ? count : Mathf.Clamp(available / 47, 1, (count + 1) / 2);
            var step = Mathf.Clamp(available / columns, 47, 56);
            var rows = (count + columns - 1) / columns;
            return new FilterGrid(columns, step, Mathf.Min(rows * 52, Mathf.Max(48, Mathf.FloorToInt(height) - 18)));
        }
    }
}
