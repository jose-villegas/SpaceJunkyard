using System;
using SpaceJunkyard.Presentation.App;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // A panel beside its icon that has two pages. The icon says how much of it is open, the frame which page, and both are kept between
    // games. What lies on the pages is up to the owner, who looks again at every change.
    internal sealed class PanelFrame : IDisposable
    {
        // How wide a panel is, in points as in the sheets: on the smallest screens, on small ones at the left, on others and on large ones.
        internal const float NarrowWidth = 206;
        internal const float SlimWidth = 224;
        internal const float UsualWidth = 236;
        internal const float RoomyWidth = 276;
        // An icon, and the row of icons at the top and at the bottom.
        internal const float Icon = 48;
        private const float RoomyEdge = 18;
        private const float UsualEdge = 8;

        private readonly IconToggle _toggle;
        private readonly SafeArea _area;
        private readonly string _preference;
        private Button[] _entries = Array.Empty<Button>();
        private ChoiceRow _choice;

        internal VisualElement Body { get; } = new() { pickingMode = PickingMode.Ignore };
        internal int Page { get; private set; }
        internal PanelSize Size => _toggle.Size;
        // Of the screen, without what a notch takes. Nothing before the first layout.
        internal Vector2 Area { get; private set; }

        // Another size, page or screen.
        internal event Action Changed;

        // The panel has its icon already, which the toggle turns.
        internal PanelFrame(VisualElement panel, IconToggle toggle, string preference, int first)
        {
            _toggle = toggle;
            _preference = preference;
            _area = panel.GetFirstAncestorOfType<SafeArea>();
            Body.AddToClassList("frame-body");
            // Below the icon and its badge.
            panel.Insert(0, Body);
            Page = Preferences.Store.GetInt(preference, first);
            _toggle.Resized += Tell;
            _area.RegisterCallback<GeometryChangedEvent>(Measure);
        }

        public void Dispose()
        {
            _toggle.Resized -= Tell;
            _area.UnregisterCallback<GeometryChangedEvent>(Measure);
            _choice?.Dispose();
            Body.RemoveFromHierarchy();
        }

        // Between the pages, with a button for each by its class, which gives it its sign.
        internal Button[] AddSwitch(out VisualElement row, params string[] names)
        {
            row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("frame-switch");
            _entries = new Button[names.Length];
            for (var i = 0; i < names.Length; i++)
            {
                var page = i;
                _entries[i] = new Button(() => Turn(page));
                _entries[i].AddToClassList(names[i]);
                _entries[i].AddToClassList(ButtonRole.Choice);
                row.Add(_entries[i]);
            }
            _choice = new ChoiceRow(row, _entries);
            Body.Add(row);
            Mark();
            return _entries;
        }

        internal void Turn(int page)
        {
            if (Page == page)
            {
                return;
            }
            Page = page;
            Preferences.Store.SetInt(_preference, page);
            Preferences.Store.Save();
            Mark();
            Tell();
        }

        // From a panel to the edge of the screen, and how wide one at the right side is.
        internal static (float Edge, float Side) Room(Vector2 area)
        {
            var roomy = area.x >= SafeArea.RoomyWidth && area.y >= SafeArea.RoomyHeight;
            return (roomy ? RoomyEdge : UsualEdge, roomy ? RoomyWidth : area.x < SafeArea.NarrowWidth ? NarrowWidth : UsualWidth);
        }

        // How wide all that is open at the left side is, which keeps clear of the followed ship.
        internal static float LeftSide(Vector2 area)
        {
            var side = Room(area).Side;
            return side == UsualWidth && (area.x < SafeArea.SlimWidth || area.y < SafeArea.SlimHeight) ? SlimWidth : side;
        }

        private void Mark()
        {
            for (var i = 0; i < _entries.Length; i++)
            {
                _entries[i].EnableInClassList("chosen", i == Page);
            }
            _choice?.Choose(Page);
        }

        private void Measure(GeometryChangedEvent evt)
        {
            if (evt.newRect.width > 0 && evt.newRect.height > 0)
            {
                Area = evt.newRect.size;
                Tell();
            }
        }

        private void Tell()
        {
            Changed?.Invoke();
        }
    }
}
