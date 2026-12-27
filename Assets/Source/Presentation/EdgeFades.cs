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
            _top = Add(host, "fade-top", Edge.Top);
            _bottom = Add(host, "fade-bottom", Edge.Bottom);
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

        // One soft edge, for whoever knows by itself when something goes on there. The class "shown" shows it.
        internal static VisualElement Add(VisualElement host, string name, Edge edge)
        {
            var fade = new Shade(edge) { name = name, pickingMode = PickingMode.Ignore };
            fade.AddToClassList("fade");
            fade.AddToClassList(name);
            host.hierarchy.Add(fade);
            return fade;
        }

        internal enum Edge
        {
            Top,
            Bottom,
            Left,
            Right
        }

        // Its colour, solid at the edge and clear towards the middle. One above or below also grows clear at its two sides, as far in
        // as --side says.
        private sealed class Shade : VisualElement
        {
            // Two triangles, clockwise as the panel draws them.
            private static readonly ushort[] Corners = { 0, 1, 2, 0, 2, 3 };
            private static readonly CustomStyleProperty<float> SideName = new("--side");

            private readonly Edge _edge;
            private float _side;

            internal Shade(Edge edge)
            {
                _edge = edge;
                generateVisualContent += Draw;
                RegisterCallback<CustomStyleResolvedEvent>(evt =>
                {
                    _side = evt.customStyle.TryGetValue(SideName, out var side) ? side : 0;
                    MarkDirtyRepaint();
                });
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
                if (_side > 0 && area.width > 2 * _side)
                {
                    Soften(context, area, solid, clear);
                    return;
                }
                Color32 At(Edge vertical, Edge horizontal) => _edge == vertical || _edge == horizontal ? solid : clear;
                var mesh = context.Allocate(4, 6);
                mesh.SetNextVertex(new Vertex { position = new Vector3(area.xMin, area.yMin, Vertex.nearZ), tint = At(Edge.Top, Edge.Left) });
                mesh.SetNextVertex(new Vertex { position = new Vector3(area.xMax, area.yMin, Vertex.nearZ), tint = At(Edge.Top, Edge.Right) });
                mesh.SetNextVertex(new Vertex { position = new Vector3(area.xMax, area.yMax, Vertex.nearZ), tint = At(Edge.Bottom, Edge.Right) });
                mesh.SetNextVertex(new Vertex { position = new Vector3(area.xMin, area.yMax, Vertex.nearZ), tint = At(Edge.Bottom, Edge.Left) });
                foreach (var index in Corners)
                {
                    mesh.SetNextIndex(index);
                }
            }

            // A middle and two sides. The corners are cut so that each side ends in one line.
            private void Soften(MeshGenerationContext context, Rect area, Color32 solid, Color32 clear)
            {
                var (from, to) = _edge == Edge.Top ? (area.yMin, area.yMax) : (area.yMax, area.yMin);
                var across = new[] { area.xMin, area.xMin + _side, area.xMax - _side, area.xMax };
                var mesh = context.Allocate(8, 18);
                for (var i = 0; i < 4; i++)
                {
                    mesh.SetNextVertex(new Vertex { position = new Vector3(across[i], from, Vertex.nearZ), tint = i is 1 or 2 ? solid : clear });
                    mesh.SetNextVertex(new Vertex { position = new Vector3(across[i], to, Vertex.nearZ), tint = clear });
                }
                for (var i = 0; i < 3; i++)
                {
                    var (edge, middle, nextEdge, nextMiddle) = (2 * i, 2 * i + 1, 2 * i + 2, 2 * i + 3);
                    // Clockwise as the panel draws them. On the left the cut goes the other way than on the right.
                    var order = i == 0 ? new[] { edge, nextEdge, nextMiddle, edge, nextMiddle, middle } : new[] { edge, nextEdge, middle, nextEdge, nextMiddle, middle };
                    for (var k = 0; k < 6; k++)
                    {
                        mesh.SetNextIndex((ushort)order[_edge == Edge.Top ? k : k / 3 * 3 + (3 - k % 3) % 3]);
                    }
                }
            }
        }
    }
}
