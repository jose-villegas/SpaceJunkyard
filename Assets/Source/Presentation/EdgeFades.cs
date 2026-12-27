using System;
using System.Collections.Generic;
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

        // A piece of the clay it lies on, so it has no edge of its own, not even on the shaded rim: whole at the edge and clear towards
        // the middle.
        private sealed class Shade : VisualElement
        {
            private readonly Edge _edge;
            private readonly List<VisualElement> _above = new();
            private IVisualElementScheduledItem _again;

            internal Shade(Edge edge)
            {
                _edge = edge;
                generateVisualContent += Draw;
                RegisterCallback<AttachToPanelEvent>(_ => Follow());
                RegisterCallback<DetachFromPanelEvent>(_ => Leave());
            }

            // It has to know where on the clay it lies.
            private void Follow()
            {
                FacePictures.Dropped += MarkDirtyRepaint;
                for (var each = hierarchy.parent; each != null; each = each.hierarchy.parent)
                {
                    each.RegisterCallback<GeometryChangedEvent>(Move);
                    _above.Add(each);
                }
            }

            private void Leave()
            {
                FacePictures.Dropped -= MarkDirtyRepaint;
                foreach (var each in _above)
                {
                    each.UnregisterCallback<GeometryChangedEvent>(Move);
                }
                _above.Clear();
            }

            private void Move(GeometryChangedEvent evt)
            {
                MarkDirtyRepaint();
            }

            private void Draw(MeshGenerationContext context)
            {
                var area = contentRect;
                if (area.width <= 0 || area.height <= 0)
                {
                    return;
                }
                var strip = new FadeStrip(area, _edge);
                var clay = ClayFaces.Behind(this, out var place);
                var drawn = clay?.Cover(context, place, strip);
                if (drawn == null)
                {
                    strip.Lay(context, null, Array.Empty<float>(), Array.Empty<float>(), _ => default, resolvedStyle.color);
                }
                if (clay != null && drawn != true)
                {
                    // Its picture is still on its way.
                    _again ??= schedule.Execute(MarkDirtyRepaint);
                    _again.ExecuteLater(0);
                }
            }
        }
    }

    // How a soft edge covers what lies below it.
    internal readonly struct FadeStrip
    {
        // Nothing is left of the list this close to where it is cut, in points.
        private const float Whole = 2.5f;
        private const int Steps = 8;
        // Light adds up in linear colours, where a tenth of a bright word still looks a third as bright. This way it seems to go evenly.
        private const float Eye = 2.2f;

        private readonly Rect _area;
        private readonly EdgeFades.Edge _edge;

        private bool Sideways => _edge is EdgeFades.Edge.Left or EdgeFades.Edge.Right;
        private float Length => Sideways ? _area.width : _area.height;
        private float Clear => Length - Mathf.Min(Whole, Length / 2);

        internal FadeStrip(Rect area, EdgeFades.Edge edge)
        {
            (_area, _edge) = (area, edge);
        }

        // The cuts are places where the picture is stretched another way, and from says which part of it lies at a point.
        internal void Lay(MeshGenerationContext context, Texture picture, float[] cutsX, float[] cutsY, Func<Vector2, Vector2> from, Color tint)
        {
            var xs = Lines(_area.xMin, _area.xMax, cutsX, Sideways);
            var ys = Lines(_area.yMin, _area.yMax, cutsY, !Sideways);
            var mesh = context.Allocate(xs.Length * ys.Length, 6 * (xs.Length - 1) * (ys.Length - 1), picture);
            foreach (var y in ys)
            {
                foreach (var x in xs)
                {
                    var part = from(new Vector2(x, y));
                    var seen = tint;
                    seen.a *= Cover(x, y);
                    mesh.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = seen, uv = new Vector2(part.x, 1 - part.y) });
                }
            }
            for (var row = 0; row < ys.Length - 1; row++)
            {
                for (var column = 0; column < xs.Length - 1; column++)
                {
                    var corner = row * xs.Length + column;
                    // Clockwise as the panel draws them.
                    foreach (var next in new[] { corner, corner + 1, corner + xs.Length + 1, corner + xs.Length + 1, corner + xs.Length, corner })
                    {
                        mesh.SetNextIndex((ushort)next);
                    }
                }
            }
        }

        private float[] Lines(float from, float to, float[] cuts, bool fades)
        {
            var lines = new SortedSet<float>(Array.FindAll(cuts, cut => cut > from && cut < to)) { from, to };
            for (var i = 1; fades && i <= Steps; i++)
            {
                var away = Clear * i / Steps;
                lines.Add(_edge is EdgeFades.Edge.Top or EdgeFades.Edge.Left ? to - away : from + away);
            }
            var all = new float[lines.Count];
            lines.CopyTo(all);
            return all;
        }

        private float Cover(float x, float y)
        {
            var away = _edge switch
            {
                EdgeFades.Edge.Top => y - _area.yMin,
                EdgeFades.Edge.Bottom => _area.yMax - y,
                EdgeFades.Edge.Left => x - _area.xMin,
                _ => _area.xMax - x
            };
            return 1 - Mathf.Pow(Mathf.Clamp01((away - (Length - Clear)) / Clear), Eye);
        }
    }
}
