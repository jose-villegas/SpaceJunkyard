using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The pictures of the fleet, from left to right and from top to bottom. As many stand beside each other as fit beside the
    // ship's panel, however many ships there are, so none of them moves when one more comes. It grows by whole rows until it
    // comes close to the ship in view, and only then scrolls.
    internal sealed class FleetList : IDisposable
    {
        // A picture and its gap, and what is above and left of them, in points as in the sheets. The icon stands to the right.
        private const float Pitch = 46;
        private const float Rim = 2;
        private const float Side = 4;
        private const float IconColumn = 48;
        private const int MostColumns = 6;
        private const int LeastColumns = 3;
        // Between this panel and that of the ship.
        private const float Gap = 4;
        // The ship in view is in the middle, at most this share of the screen high.
        private const float ShipShare = 0.07f;
        private const float Clear = 3;
        // Less than this of a row does not show that more follows. Then the edge moves up into the row above.
        private const float LeastCut = 0.13f;
        private const float BetterCut = 0.8f;
        // The badges reach over the top edge, but not of a list that scrolls, or a picture on its way out would show there.
        private const float Overhang = 2;
        // A list that scrolls ends this far inside the panel, whose outermost pixels are half clear and would let bright words through.
        private const float Inset = 1;
        private const float Slack = 0.5f;
        // The same place comes out this much different after another layout.
        private const float Rounding = 0.05f;

        // Set together with the height, which takes the time it finds. That of a class would only come after it.
        private static readonly List<TimeValue> Grows = new() { new TimeValue(0.17f, TimeUnit.Second) };
        private static readonly List<TimeValue> AtOnce = new() { new TimeValue(0, TimeUnit.Second) };

        private readonly VisualElement _panel;
        private readonly ScrollView _list;
        private readonly SafeArea _area;
        private readonly ListTouch _touch;
        private readonly IVisualElementScheduledItem _reveal;
        private VisualElement _shown;
        // From the corner of the screen to that of the panel, and the size of the screen.
        private (Vector2 Corner, Vector2 Area) _measured;
        private int _cells = 1;
        private bool _scrolls;

        // Its height changed or will.
        internal event Action Changed;
        // It lies on another screen, or on its first, and its pictures in other rows.
        internal event Action Moved;

        // Of the open panel, once it has grown.
        internal float Height { get; private set; } = Rim + Pitch;
        // Whether the last press was for the picture under it, and not to scroll or to stop the list.
        internal bool Meant => _touch.Meant;

        internal FleetList(VisualElement panel)
        {
            _panel = panel;
            _list = panel.Q<ScrollView>("fleet-list");
            _area = panel.GetFirstAncestorOfType<SafeArea>();
            _touch = new ListTouch(_list, () => _scrolls);
            _reveal = _list.schedule.Execute(Bring);
            _reveal.Pause();
            _area.RegisterCallback<GeometryChangedEvent>(Measure);
            _panel.RegisterCallback<GeometryChangedEvent>(Measure);
        }

        public void Dispose()
        {
            _reveal.Pause();
            _touch.Dispose();
            _area.UnregisterCallback<GeometryChangedEvent>(Measure);
            _panel.UnregisterCallback<GeometryChangedEvent>(Measure);
        }

        // The tile that buys counts too.
        internal void Fit(int cells)
        {
            if (_cells != cells)
            {
                _cells = cells;
                Fit(UiMotion.Reduced);
            }
        }

        // Once it is laid out.
        internal void Reveal(VisualElement picture)
        {
            _shown = picture;
            if (picture != null)
            {
                _reveal.ExecuteLater(0);
            }
        }

        private void Bring()
        {
            if (_shown?.panel == null || !_panel.ClassListContains("open"))
            {
                return;
            }
            if (!(_measured.Area.x > 0 && _shown.layout.height > 0))
            {
                // The flight has only just begun.
                _reveal.ExecuteLater(0);
                return;
            }
            _list.ScrollTo(_shown);
        }

        internal void Watch(Button button)
        {
            _touch.Watch(button);
        }

        // A phone has narrower margins, which the panel only has once its style sheet knows of the phone.
        private void Measure(GeometryChangedEvent evt)
        {
            var area = _area.worldBound;
            var now = (Corner: area.max - _panel.worldBound.max, Area: area.size);
            if (_panel.layout.width > 0 && Vector2.Distance(now.Corner, _measured.Corner) + Vector2.Distance(now.Area, _measured.Area) > Rounding)
            {
                _measured = now;
                Fit(true);
                Moved?.Invoke();
            }
        }

        private void Fit(bool atOnce)
        {
            var (corner, area) = _measured;
            var tree = _panel.panel?.visualTree;
            if (tree == null || !(area.x > 0))
            {
                return;
            }
            var ship = _area.ClassListContains("slim") ? PanelFrame.SlimWidth : _area.Compact ? PanelFrame.UsualWidth : PanelFrame.RoomyWidth;
            ship = Mathf.Max(ship, ShipFrame.LineWidth(area));
            var room = area.x - 2 * corner.x - ship - Gap - Side - IconColumn;
            var columns = Mathf.Clamp(Mathf.FloorToInt(room / Pitch), LeastColumns, MostColumns);
            var all = Rim + Pitch * ((_cells + columns - 1) / columns);
            var middle = tree.layout.height / 2;
            var most = _area.worldBound.yMax - corner.y - middle - ShipShare * middle - Clear;
            _scrolls = all > most + Slack;
            Height = _scrolls ? Mathf.Max(Rim + Pitch, Cut(most)) : all;
            _list.EnableInClassList("scrolls", _scrolls);
            _list.style.width = Side + Pitch * columns + IconColumn;
            _list.style.transitionDuration = atOnce ? AtOnce : Grows;
            _list.style.height = _scrolls ? Height - 2 * Inset : Height + Overhang;
            Changed?.Invoke();
        }

        private static float Cut(float height)
        {
            var part = (height - Rim) % Pitch / Pitch;
            return part < LeastCut ? height - (part + 1 - BetterCut) * Pitch : height;
        }
    }
}
