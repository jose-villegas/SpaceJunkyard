using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // In place of a scroll bar: a soft edge where more of a list goes on out of sight, above, below or both. It is measured
    // again only when the list scrolls or changes size. While there is more, the list ends at the round corners of the clay it lies on.
    internal sealed class EdgeFades
    {
        // How far past an edge the list must go before that edge fades, in points.
        private const float Slack = 0.5f;
        // A soft end is this many times as long as what has gone past it, up to its full length. So it is there with the first point
        // that is cut, and comes and goes with the finger.
        private const float Growth = 3;

        private readonly VisualElement _host;
        private readonly VisualElement _window;
        private readonly VisualElement _content;
        private readonly Func<float> _offset;
        private readonly Shade _top;
        private readonly Shade _bottom;
        // Measures again once the panel has laid out whatever just changed.
        private readonly IVisualElementScheduledItem _later;
        private Vector4 _corners;

        // The fades lie over the window from a host that stays put while the content scrolls by the given offset.
        internal EdgeFades(VisualElement host, VisualElement window, VisualElement content, Func<float> offset)
        {
            _host = host;
            _window = window;
            _content = content;
            _offset = offset;
            _top = Put(host, "fade-top", Edge.Top);
            _bottom = Put(host, "fade-bottom", Edge.Bottom);
            _later = host.schedule.Execute(Measure);
            _later.Pause();
            // The host, or a panel around it.
            _bottom.Moved += Cut;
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
            Measure();
            _later.ExecuteLater(0);
        }

        // It has scrolled.
        internal void Update()
        {
            var offset = _offset();
            Show(_top, offset);
            Show(_bottom, Beyond() - offset);
        }

        private void Measure()
        {
            Update();
            Cut();
        }

        // How far it scrolls.
        private float Beyond()
        {
            return Reach() - _window.layout.height;
        }

        // Unity cuts by the corners of the host. It costs a mask, so only where there is something to cut.
        private void Cut()
        {
            var corners = Beyond() > Slack && ClayFaces.Behind(_host, out var place) is { } clay
                ? clay.Round(new Rect(place, _host.layout.size))
                : Vector4.zero;
            if (corners == _corners)
            {
                return;
            }
            _corners = corners;
            var style = _host.style;
            style.borderTopLeftRadius = corners.x;
            style.borderTopRightRadius = corners.y;
            style.borderBottomRightRadius = corners.z;
            style.borderBottomLeftRadius = corners.w;
            // As a class, so that the host has its own overflow again afterwards.
            _host.EnableInClassList("cut", corners != Vector4.zero);
        }

        private static void Show(Shade fade, float beyond)
        {
            fade.EnableInClassList("shown", beyond > Slack);
            fade.Grow(Growth * beyond);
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
            return Put(host, name, edge);
        }

        private static Shade Put(VisualElement host, string name, Edge edge)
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
            // The clay that has no room for a picture yet, and tells once it has.
            private ClayFace _waitsFor;
            // From the edge, in points, as far as the sheet lets it reach.
            private float _length = float.PositiveInfinity;

            // Something it lies in has another place or size.
            internal event Action Moved;

            internal Shade(Edge edge)
            {
                _edge = edge;
                generateVisualContent += Draw;
                RegisterCallback<AttachToPanelEvent>(_ => Follow());
                RegisterCallback<DetachFromPanelEvent>(_ => Leave());
            }

            internal void Grow(float length)
            {
                var most = resolvedStyle.height;
                if (Mathf.Min(length, most) != Mathf.Min(_length, most))
                {
                    MarkDirtyRepaint();
                }
                _length = length;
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
                WaitFor(null);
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
                Moved?.Invoke();
            }

            private void Draw(MeshGenerationContext context)
            {
                var area = contentRect;
                if (_length < area.height)
                {
                    area.yMin = _edge == Edge.Bottom ? area.yMax - _length : area.yMin;
                    area.height = _length;
                }
                if (area.width <= 0 || area.height <= 0)
                {
                    return;
                }
                var strip = new FadeStrip(area, _edge);
                var clay = ClayFaces.Behind(this, out var place);
                var drawn = clay?.Cover(context, place, strip);
                if (drawn == null)
                {
                    strip.Lay(context, null, default, default, default, resolvedStyle.color);
                }
                if (clay != null && drawn != true)
                {
                    // Its picture is still on its way.
                    _again ??= schedule.Execute(MarkDirtyRepaint);
                    if (!clay.Refused)
                    {
                        _again.ExecuteLater(0);
                    }
                    else
                    {
                        WaitFor(clay);
                    }
                }
            }

            private void WaitFor(ClayFace clay)
            {
                if (_waitsFor == clay)
                {
                    return;
                }
                if (_waitsFor != null)
                {
                    _waitsFor.Served -= Wake;
                }
                _waitsFor = clay;
                if (clay != null)
                {
                    clay.Served += Wake;
                }
            }

            private void Wake()
            {
                _waitsFor = null;
                _again.ExecuteLater(0);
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

        // Filled anew for each strip.
        private static readonly List<float> Across = new();
        private static readonly List<float> Down = new();

        private readonly Rect _area;
        private readonly EdgeFades.Edge _edge;

        private bool Sideways => _edge is EdgeFades.Edge.Left or EdgeFades.Edge.Right;
        private float Length => Sideways ? _area.width : _area.height;
        private float Clear => Length - Mathf.Min(Whole, Length / 2);

        internal FadeStrip(Rect area, EdgeFades.Edge edge)
        {
            (_area, _edge) = (area, edge);
        }

        // The picture lies on the face in three parts each way, cut at these places of the strip and of the picture. Beyond the face
        // its edge goes on. Without a picture it is one colour.
        internal void Lay(MeshGenerationContext context, Texture picture, Rect face, in Cuts x, in Cuts y, Color tint)
        {
            Fill(Across, _area.xMin, _area.xMax, x, Sideways);
            Fill(Down, _area.yMin, _area.yMax, y, !Sideways);
            var mesh = context.Allocate(Across.Count * Down.Count, 6 * (Across.Count - 1) * (Down.Count - 1), picture);
            foreach (var down in Down)
            {
                foreach (var across in Across)
                {
                    var seen = tint;
                    seen.a *= Cover(across, down);
                    var part = picture == null
                        ? Vector2.zero
                        : new Vector2(x.From(Mathf.Clamp(across, face.xMin, face.xMax)), 1 - y.From(Mathf.Clamp(down, face.yMin, face.yMax)));
                    mesh.SetNextVertex(new Vertex { position = new Vector3(across, down, Vertex.nearZ), tint = seen, uv = part });
                }
            }
            for (var row = 0; row < Down.Count - 1; row++)
            {
                for (var column = 0; column < Across.Count - 1; column++)
                {
                    // Clockwise as the panel draws them.
                    var upper = row * Across.Count + column;
                    var lower = upper + Across.Count;
                    mesh.SetNextIndex((ushort)upper);
                    mesh.SetNextIndex((ushort)(upper + 1));
                    mesh.SetNextIndex((ushort)(lower + 1));
                    mesh.SetNextIndex((ushort)(lower + 1));
                    mesh.SetNextIndex((ushort)lower);
                    mesh.SetNextIndex((ushort)upper);
                }
            }
        }

        private void Fill(List<float> lines, float from, float to, in Cuts cuts, bool fades)
        {
            lines.Clear();
            lines.Add(from);
            lines.Add(to);
            for (var i = 1; fades && i <= Steps; i++)
            {
                var away = Clear * i / Steps;
                Put(lines, _edge is EdgeFades.Edge.Top or EdgeFades.Edge.Left ? to - away : from + away);
            }
            Put(lines, cuts.To.y);
            Put(lines, cuts.To.z);
        }

        // Between the two ends and in order, each only once.
        private static void Put(List<float> lines, float line)
        {
            var at = lines.Count - 1;
            while (at > 0 && lines[at] >= line)
            {
                at--;
            }
            if (line > lines[at] && at < lines.Count - 1 && line < lines[at + 1])
            {
                lines.Insert(at + 1, line);
            }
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

    // The four lines that cut a stretched picture in three, on what it covers and in the picture.
    internal readonly struct Cuts
    {
        internal readonly Vector4 To;
        private readonly Vector4 _from;

        internal Cuts(Vector4 to, Vector4 from)
        {
            (To, _from) = (to, from);
        }

        internal float From(float at)
        {
            var part = at < To.y ? 0 : at < To.z ? 1 : 2;
            return Mathf.Lerp(_from[part], _from[part + 1], Mathf.InverseLerp(To[part], To[part + 1], at));
        }
    }
}
