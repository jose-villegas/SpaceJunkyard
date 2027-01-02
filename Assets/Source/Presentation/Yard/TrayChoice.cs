using System;
using System.Collections.Generic;
using Shared.Press;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;
using Direction = UnityEngine.UIElements.NavigationMoveEvent.Direction;

namespace SpaceJunkyard.Presentation.Yard
{
    // A button on top of the list of parts opens choices inside the list, above the cards. What they are is up to its owner.
    internal sealed class TrayChoice
    {
        private const string Space = "space";
        // As far as a sign rolls, in points: its own height.
        private const float Roll = 24;

        private readonly VisualElement _panel;
        private readonly VisualElement _tray;
        private readonly CardShelf _shelf;
        private readonly Button _handle;
        private readonly ScrollView _options;
        private readonly EdgeFades _fades;
        private readonly List<Button> _buttons = new();
        // Around the buttons. These grow, and leave the size of the buttons to a press.
        private readonly List<VisualElement> _slots = new();
        // What a finger finds of each while it grows, and from where across it that grows.
        private readonly List<FingerArea> _areas = new();
        private readonly List<float> _origins = new();
        private readonly FilterIcon _icon = new();
        // The sign before this one, on its way out.
        private readonly FilterIcon _past = new();
        // How far the new sign is there.
        private readonly Glide _sign;
        // How far the choices are open.
        private readonly Glide _growth;
        private readonly Action _beforeOpen;
        private readonly Action<EventBase> _pressed;
        private readonly Action _closed;
        // The sign goes up, down, or not at all.
        private int _rolls;
        // The choices have the keys. Whatever takes them away closes them.
        private bool _focused;
        // The button gets the keys back.
        private bool _returned;

        internal bool IsOpen { get; private set; }
        internal Button Handle => _handle;
        internal IReadOnlyList<Button> Buttons => _buttons;
        // The one that is chosen, or null. It gets the keys first.
        internal Button Current { get; private set; }

        // The way a button of the yard is pressed, and named for whoever asks, is up to the yard.
        internal TrayChoice(VisualElement root, CardShelf shelf, string handle, string options, Action<Button, Action> connect,
            Action beforeOpen, Action<EventBase> pressed, Action closed)
        {
            _panel = root.Q("parts");
            _tray = root.Q("tray");
            _shelf = shelf;
            _handle = root.Q<Button>(handle);
            _options = root.Q<ScrollView>(options);
            _beforeOpen = beforeOpen;
            _pressed = pressed;
            _closed = closed;
            _growth = new Glide(_panel, Grow);
            _sign = new Glide(_panel, share =>
            {
                _icon.style.opacity = share;
                _past.style.opacity = 1 - share;
                var way = _sign.Running && !UiMotion.Reduced ? _rolls * Roll : 0;
                _icon.style.translate = new Translate(0, way * (1 - share));
                _past.style.translate = new Translate(0, -way * share);
            });
            var face = _handle.Q(className: Presses.FaceClass);
            face.Add(_icon);
            _past.style.opacity = 0;
            face.Add(_past);
            connect(_handle, Toggle);
            _options.contentContainer.AddToClassList("filter-grid");
            _fades = EdgeFades.Watch(_options);
            root.RegisterCallback<PointerDownEvent>(Outside, TrickleDown.TrickleDown);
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

        internal Button Add(string name, string sign, Action<Button> select)
        {
            var button = new Button { name = name };
            button.AddToClassList("filter-choice");
            button.AddToClassList(ButtonRole.Choice);
            var icon = new FilterIcon();
            icon.Show(sign);
            button.Add(icon);
            button.Add(new Label { pickingMode = PickingMode.Ignore });
            Action chosen = () =>
            {
                if (IsOpen)
                {
                    select(button);
                }
            };
            button.clicked += () => GameSound.Press(chosen);
            button.clickable.clickedWithEventInfo += _pressed;
            _areas.Add(new FingerArea(button));
            _origins.Add(0);
            var slot = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            slot.AddToClassList("filter-slot");
            slot.Add(button);
            _options.Add(slot);
            _slots.Add(slot);
            _buttons.Add(button);
            return button;
        }

        // Marks what is chosen, if anything. The button that opens the choices carries its sign, and is mint unless all is as usual. A
        // number rolls up to a larger one and down to a smaller one.
        internal void Choose(Button choice, bool usual, string sign, int rolls = 0)
        {
            Current = choice;
            foreach (var button in _buttons)
            {
                ButtonRole.Mark(button, "active", button == choice);
            }
            ButtonRole.Mark(_handle, "active", !usual);
            var last = _icon.Sign;
            _icon.Show(sign);
            if (last != null && last != sign)
            {
                _past.Show(last);
                _rolls = rolls;
                _sign.Restart(UiMotion.Short);
            }
        }

        internal static void Name(Button button, string caption)
        {
            button.Q<Label>().text = caption;
            button.tooltip = caption;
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
            _shelf.Close();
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
            _shelf.Open();
            _growth.Go(1, UiMotion.Middle);
            _options.scrollOffset = Vector2.zero;
            // They take the keys once they are laid out.
            _handle.schedule.Execute(() =>
            {
                if (IsOpen)
                {
                    (Current ?? _buttons[0]).Focus();
                    _focused = true;
                }
            });
        }

        private void Outside(PointerDownEvent evt)
        {
            if (!IsOpen || evt.target is not VisualElement target || _handle.Contains(target) || target == _handle)
            {
                return;
            }
            if (_options.Contains(target) || target == _options)
            {
                return;
            }
            Close(true);
            // A press that dismisses the options over a card, the ship or the button that removes a part ends here.
            if (target.name == Space || target == _panel || target == _tray || _tray.Contains(target) ||
                target.GetFirstOfType<Button>()?.name == ShipyardHud.RemoveButton)
            {
                End(evt);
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
            var from = _handle.parent.layout.x + _handle.layout.center.x - _tray.layout.x - (_tray.layout.width - grid.Width) / 2;
            _options.style.width = width;
            // Rounded to pixels the last row can end a little lower, which is no reason to scroll or to fade.
            _options.style.height = grid.Height + 1;
            _options.style.left = (_tray.layout.width - width) / 2;
            // It only cuts where the choices scroll. Elsewhere their shadows fall on the panel.
            _options.contentViewport.style.overflow = _options.style.overflow = grid.Scrolls ? Overflow.Hidden : Overflow.Visible;
            _options.contentContainer.style.paddingLeft = FilterGrid.Rim;
            // A rounded viewport can be a fraction narrower than the row, which must not wrap for it.
            _options.contentContainer.style.width = width + 1;
            _options.EnableInClassList("narrow-labels", grid.Button < FilterGrid.Widest);
            for (var i = 0; i < _buttons.Count; i++)
            {
                var column = i % FilterGrid.Columns;
                _slots[i].style.width = grid.Button;
                _buttons[i].style.height = grid.Row;
                _slots[i].style.marginRight = column == FilterGrid.Columns - 1 ? 0 : FilterGrid.Gap;
                _slots[i].style.marginTop = i < FilterGrid.Columns ? 0 : FilterGrid.Gap;
                _origins[i] = Mathf.Clamp(from - column * (grid.Button + FilterGrid.Gap), 0, grid.Button);
                _slots[i].style.transformOrigin = new TransformOrigin(_origins[i], 0);
            }
            _shelf.MakeWay(grid);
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
            for (var i = 0; i < _slots.Count; i++)
            {
                _slots[i].style.scale = size;
                if (travels && IsOpen)
                {
                    _areas[i].Hold(UiMotion.Size(share), new Vector2(_origins[i], 0));
                }
                else
                {
                    _areas[i].Release();
                }
            }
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
            if (!IsOpen || evt.target is not Button button)
            {
                return;
            }
            evt.StopPropagation();
            _tray.focusController.IgnoreEvent(evt);
            var i = _buttons.IndexOf(button);
            var next = i < 0 ? Current ?? _buttons[0] : _buttons[FilterGrid.Next(i, _buttons.Count, evt.direction)];
            if (!next.enabledSelf)
            {
                // Past one that cannot be used now, or no further where it is the last.
                next = _buttons[FilterGrid.Next(_buttons.IndexOf(next), _buttons.Count, evt.direction)];
            }
            if (next.enabledSelf)
            {
                next.Focus();
            }
        }
    }

    // The cards below open choices. All choices share it, so the cards stay where they are when one takes the place of another.
    internal sealed class CardShelf
    {
        private readonly VisualElement _tray;
        private readonly VisualElement _shelf;
        // How far the cards have made way.
        private readonly Glide _growth;
        // For what, also while they come back.
        private int _room;
        private bool _covers;
        private bool _open;

        internal CardShelf(VisualElement root)
        {
            _tray = root.Q("tray");
            _shelf = root.Q("shelf");
            _growth = new Glide(root.Q("parts"), Slide);
        }

        internal void MakeWay(in FilterGrid grid)
        {
            _open = true;
            (_room, _covers) = (grid.Room, grid.Covers);
            _shelf.style.marginTop = _covers ? 0 : _room;
            Slide(_growth.At);
        }

        internal void Open()
        {
            _growth.Go(1, UiMotion.Middle);
        }

        internal void Close()
        {
            _open = false;
            _shelf.style.marginTop = 0;
            _growth.Go(0, UiMotion.Short);
        }

        private void Slide(float share)
        {
            var rests = !_growth.Running;
            var travels = !rests && !UiMotion.Reduced;
            var place = _open && !_covers ? _room : 0;
            _shelf.style.translate = travels ? new Translate(0, share * _room - place) : StyleKeyword.Null;
            // Drawn higher than it lies, it would end too early. So it reaches further down, and the tray cuts it off.
            _shelf.style.marginBottom = travels && place > 0 ? -place : StyleKeyword.Null;
            // Where they make way altogether.
            _shelf.style.opacity = rests || !_covers ? StyleKeyword.Null : 1 - share;
            _tray.EnableInClassList("covered", _covers && _open && rests);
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
        internal const int Highest = 48;
        internal const int Lowest = (int)UiSize.SmallestButton;
        // What the choices leave free at either side at least.
        private const int Side = 6;
        // Between the choices and the cards.
        private const int Below = 6;
        // Less than this of the cards is no use to anyone.
        private const int LeastCards = 40;

        internal readonly int Button;
        internal readonly int Row;
        internal readonly int Height;
        internal readonly bool Covers;
        internal readonly bool Scrolls;
        internal int Width => Columns * Button + (Columns - 1) * Gap;
        // What the cards make room for.
        internal int Room => Height + Below;

        private FilterGrid(int button, int row, int height, bool covers, bool scrolls)
        {
            Button = button;
            Row = row;
            Height = height;
            Covers = covers;
            Scrolls = scrolls;
        }

        // On a low panel the rows get lower first. More than there is room for then scroll.
        internal static FilterGrid Fit(float width, float height, int count)
        {
            var button = Mathf.Min(Widest, (Mathf.FloorToInt(width) - 2 * Side - (Columns - 1) * Gap) / Columns);
            var rows = (count + Columns - 1) / Columns;
            var most = Mathf.Max(Highest, Mathf.FloorToInt(height));
            var row = Mathf.Clamp((most + Gap) / rows - Gap, Lowest, Highest);
            var all = rows * (row + Gap) - Gap;
            var high = Mathf.Min(all, most);
            return new FilterGrid(button, row, high, most - high - Below < LeastCards, all > most);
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
