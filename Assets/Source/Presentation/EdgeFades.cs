using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // In place of a scroll bar: a soft edge where more of a list goes on out of sight, above, below or both. It is measured
    // again only when the list scrolls or changes size.
    internal sealed class EdgeFades
    {
        // How far past an edge the list must go before that edge fades, in points.
        private const float Slack = 0.5f;

        private readonly VisualElement _window;
        private readonly VisualElement _content;
        private readonly Func<float> _offset;
        private readonly VisualElement _top;
        private readonly VisualElement _bottom;
        // Measures again once the panel has laid out whatever just changed.
        private readonly IVisualElementScheduledItem _later;

        // The fades lie over the window from a host that stays put while the content scrolls by the given offset.
        internal EdgeFades(VisualElement host, VisualElement window, VisualElement content, Func<float> offset)
        {
            _window = window;
            _content = content;
            _offset = offset;
            _top = Add(host, "fade-top", true);
            _bottom = Add(host, "fade-bottom", false);
            _later = host.schedule.Execute(Update);
            _later.Pause();
            window.RegisterCallback<GeometryChangedEvent>(_ => Refresh());
            content.RegisterCallback<GeometryChangedEvent>(_ => Refresh());
        }

        // A scroll view that hides its scroll bar and fades instead, once however often it is asked. It scrolls a focused item
        // into sight unless something else, such as a carousel, brings it there.
        internal static EdgeFades Watch(ScrollView view, bool followFocus = true)
        {
            if (view.userData is EdgeFades known)
            {
                return known;
            }
            view.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            var fades = new EdgeFades(view, view.contentViewport, view.contentContainer, () => view.scrollOffset.y);
            view.userData = fades;
            view.verticalScroller.valueChanged += _ => fades.Update();
            if (!followFocus)
            {
                return fades;
            }
            // Keys and controllers may reach an item out of sight.
            view.RegisterCallback<FocusInEvent>(evt =>
            {
                if (evt.target is VisualElement item && view.contentContainer.Contains(item))
                {
                    view.ScrollTo(item);
                }
            });
            return fades;
        }

        // Now, and again once the panel has laid out what changed, such as words in another language.
        internal void Refresh()
        {
            Update();
            _later.ExecuteLater(0);
        }

        internal void Update()
        {
            var offset = _offset();
            _top.EnableInClassList("shown", offset > Slack);
            _bottom.EnableInClassList("shown", Reach() - _window.layout.height - offset > Slack);
        }

        // How far below its top the content goes: to the bottom of its lowest item, which may lie past the content's own box,
        // as far as a scroll view lets it scroll.
        private float Reach()
        {
            var reach = _content.layout.height;
            var top = _content.worldBound.yMin;
            for (var i = 0; i < _content.childCount; i++)
            {
                var item = _content[i];
                if (item.resolvedStyle.display != DisplayStyle.None)
                {
                    reach = Mathf.Max(reach, item.worldBound.yMax - top);
                }
            }
            return reach;
        }

        private static VisualElement Add(VisualElement host, string name, bool top)
        {
            var fade = new Shade(top) { name = name, pickingMode = PickingMode.Ignore };
            fade.AddToClassList("fade");
            fade.AddToClassList(name);
            host.hierarchy.Add(fade);
            return fade;
        }

        // Its colour, solid at the edge and clear towards the middle.
        private sealed class Shade : VisualElement
        {
            // Two triangles, clockwise as the panel draws them.
            private static readonly ushort[] Corners = { 0, 1, 2, 0, 2, 3 };

            private readonly bool _top;

            internal Shade(bool top)
            {
                _top = top;
                generateVisualContent += Draw;
                RegisterCallback<CustomStyleResolvedEvent>(_ => MarkDirtyRepaint());
            }

            private void Draw(MeshGenerationContext context)
            {
                var area = contentRect;
                if (area.width <= 0 || area.height <= 0)
                {
                    return;
                }
                Color32 solid = resolvedStyle.color;
                var clear = solid;
                clear.a = 0;
                var (upper, lower) = _top ? (solid, clear) : (clear, solid);
                var mesh = context.Allocate(4, 6);
                mesh.SetNextVertex(new Vertex { position = new Vector3(area.xMin, area.yMin, Vertex.nearZ), tint = upper });
                mesh.SetNextVertex(new Vertex { position = new Vector3(area.xMax, area.yMin, Vertex.nearZ), tint = upper });
                mesh.SetNextVertex(new Vertex { position = new Vector3(area.xMax, area.yMax, Vertex.nearZ), tint = lower });
                mesh.SetNextVertex(new Vertex { position = new Vector3(area.xMin, area.yMax, Vertex.nearZ), tint = lower });
                foreach (var index in Corners)
                {
                    mesh.SetNextIndex(index);
                }
            }
        }
    }
}
