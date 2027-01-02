using System;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // Choose once on landing. A fast orbit can carry a different sign under the finger before it lifts.
    internal struct LabelHit
    {
        // Of a flame and of the clock, which counts to the second ignition.
        private const string Ignition = "label.burn";
        private const string Cutoff = "yard.burn";
        internal const float Travel = 8;
        private const double Hold = 0.45;

        private readonly Vector2 _at;
        private readonly VisualElement _follow;
        private float _nearest;

        internal VisualElement Source { get; private set; }
        internal Rect Bounds { get; private set; }
        internal LabelSign First { get; private set; }
        internal LabelSign Second { get; private set; }
        internal bool Map { get; private set; }
        internal OrbitBead Bead { get; private set; }
        internal VisualElement Face => Bead == null || Bead.layout.width > 0 ? Bead : Source;

        internal LabelHit(Vector2 at, VisualElement follow = null) : this()
        {
            _at = at;
            _follow = follow;
            _nearest = float.PositiveInfinity;
        }

        internal void Offer(FloatingLabel label, bool map, bool visible = true)
        {
            // The compact map keeps the burn digits when both times are too long for the flame.
            if (visible && (_follow == null || _follow == label) && label.layout.width > 0 &&
                (label.First.layout.width > 0 || map && label.First.Sign == LabelSign.Flame))
            {
                Offer(label, label.worldBound, label.First.Sign, label.Second, map);
            }
        }

        internal void Corners(VisualElement owner, Vector2 center, float radius, LabelSign sign, bool map,
            (Vector2 Center, float Radius) ship, int visible = OrbitMarks.TargetMark.All)
        {
            // The ship owns its disc, even inside a corner's extra finger room. A held sign follows its owner.
            if (_follow == null && (_at - ship.Center).sqrMagnitude <= ship.Radius * ship.Radius)
            {
                return;
            }
            if (radius <= 22 && visible == OrbitMarks.TargetMark.All)
            {
                var half = Vector2.one * (radius + 2);
                Offer(owner, new Rect(center - half, 2 * half), sign, LabelSign.None, map, radius);
                return;
            }
            // Leave the ship free where the map hides a corner or the corners stand far apart.
            for (var i = 0; i < 4; i++)
            {
                if ((visible & (1 << i)) != 0)
                {
                    var corner = center + radius * OrbitMarks.TargetMark.Side(i);
                    Offer(owner, new Rect(corner - Vector2.one * 10, Vector2.one * 20), sign, LabelSign.None, map);
                }
            }
        }

        internal void Offer(VisualElement source, Rect box, LabelSign first, LabelSign second, bool map, float radius = 0)
        {
            if (_follow != null && _follow != source)
            {
                return;
            }
            var delta = Vector2.Max(_at - box.center, box.center - _at);
            var reach = Vector2.Max(box.size * 0.5f, Vector2.one * 22);
            if (_follow == null && (delta.x > reach.x || delta.y > reach.y))
            {
                return;
            }
            // The whole line is a target, including the digits at its far end.
            delta.x = Mathf.Max(0, delta.x - Mathf.Max(0, box.width - box.height) / 2);
            var distance = Mathf.Min(delta.sqrMagnitude, (delta - Vector2.one * radius).sqrMagnitude);
            if (distance >= _nearest)
            {
                return;
            }
            _nearest = distance;
            Bead = _follow == null ? (source as FloatingLabel)?.Nearest(_at) : null;
            (Source, Bounds, First, Second, Map) = (source, box, first, second, map);
        }

        internal readonly bool Same(LabelHit other) => Source == other.Source && First == other.First && Second == other.Second;

        internal readonly bool Accepts(LabelHit current, float distance, double seconds)
        {
            return distance <= Travel && seconds <= Hold && Same(current);
        }

        internal readonly (string Heading, string Words) Explain(ILocalizer text, MapEnds ends, bool cutoff)
        {
            var flame = cutoff ? Cutoff : Ignition;
            var key = First switch
            {
                LabelSign.Pe or LabelSign.Ap when ends.Round => "label.round",
                LabelSign.Pe => "label.lowest",
                LabelSign.Ap => "label.highest",
                LabelSign.Fuel => "label.depot",
                LabelSign.Coins => "label.buyer",
                LabelSign.Magnet => "label.debris",
                LabelSign.Flame => flame,
                _ => Ignition
            };
            var apsis = First is LabelSign.Pe or LabelSign.Ap;
            var words = text.Get(key);
            if (Second != LabelSign.None)
            {
                words += "\n" + text.Get(Second == LabelSign.Flame ? flame : Ignition);
            }
            return (apsis ? text.Get(key + "Heading") : "", words);
        }
    }

    internal sealed class LabelTaps : IDisposable
    {
        // While a note is there a long list on a small screen leaves it the room below.
        private const string Explains = "explains";
        private const float Narrowest = 118;
        private readonly OrbitMap _map;
        private readonly SpaceMarks _marks;
        private readonly SalvageHudSystem _bridge;
        private readonly VisualElement _safe;
        // The corners are painted in the orbit mesh. This control gives their drawing the shared clay press.
        private readonly VisualElement _corners = new() { pickingMode = PickingMode.Ignore };
        private readonly PopUp _tag = new() { name = "orbit-note", InPlace = true, Closable = PopUp.UnderAMouse };
        private readonly Rect[] _blocked;
        private LabelHit _down;
        private LabelHit _open;
        private double _landed;
        private double _start;
        private bool _cutoff;
        private bool _round;
        private LabelSign _sign;
        private string _language;
        private Vector2 _placed;

        internal float Slop => _down.Source != null ? LabelHit.Travel : ViewHands.TapSlop;

        internal LabelTaps(VisualElement root, OrbitMap map, SpaceMarks marks, SalvageHudSystem bridge)
        {
            (_map, _marks, _bridge) = (map, marks, bridge);
            _blocked = new Rect[marks.Panels.Length + 1];
            _safe = root.Q<SafeArea>();
            _corners.AddToClassList(Shared.Press.Presses.PressClass);
            _corners.style.position = Position.Absolute;
            _corners.style.width = _corners.style.height = 28;
            _safe.Add(_corners);
            _tag.AddToClassList("note");
            _safe.Add(_tag);
            _tag.Left += Reset;
            _tag.RegisterCallback<GeometryChangedEvent>(_ => Place());
        }

        public void Dispose()
        {
            Close();
            _corners.RemoveFromHierarchy();
            _tag.RemoveFromHierarchy();
        }

        internal void Close()
        {
            Cancel();
            _tag.Leave(MessageEnd.Aside, true);
        }

        internal void Elsewhere(VisualElement target)
        {
            if (_tag.Shown && target != _tag && !_tag.Contains(target))
            {
                _tag.Leave(MessageEnd.Aside);
            }
        }

        internal bool Begin(Vector2 at)
        {
            _down = Find(at);
            _landed = Time.realtimeSinceStartupAsDouble;
            return _down.Source != null;
        }

        internal void Cancel() => _down = default;

        internal bool Release(float distance, bool touch)
        {
            if (_down.Source == null)
            {
                return false;
            }
            var hit = Find(_down.Bounds.center, _down.Source);
            if (_down.Accepts(hit, distance, Time.realtimeSinceStartupAsDouble - _landed))
            {
                Open(hit, touch);
            }
            return true;
        }

        internal void Update()
        {
            if ((_down.Source != null || _tag.Shown) && _bridge.Trip.Changed)
            {
                Close();
            }
            if (!_tag.Shown)
            {
                return;
            }
            var current = Find(_open.Bounds.center, _open.Source);
            if (!_open.Same(current) || _cutoff != Cutoff(current))
            {
                Close();
                return;
            }
            _open = current;
            if (_language != GameLanguage.Code || _round != Round())
            {
                Write(false);
            }
            Place();
            Beat();
        }

        private LabelHit Find(Vector2 at, VisualElement follow = null)
        {
            var hit = new LabelHit(at, follow);
            _map.Offer(ref hit);
            _marks.Offer(ref hit);
            return hit;
        }

        private bool Cutoff(LabelHit hit)
        {
            return (hit.First == LabelSign.Flame || hit.Second == LabelSign.Flame) && _bridge.Trip.ToCutoff > 0;
        }

        private void Open(LabelHit hit, bool touch)
        {
            _tag.Leave(MessageEnd.Replaced, true);
            _open = hit;
            _cutoff = Cutoff(hit);
            _sign = _down.Bead?.Sign ?? hit.First;
            _start = Time.unscaledTimeAsDouble;
            _placed = Vector2.negativeInfinity;
            _tag.style.maxWidth = StyleKeyword.Null;
            Write(true);
            _safe.AddToClassList(Explains);
            ClayTouch.Tap(_down.Face ?? _corners, touch);
            Place();
        }

        private bool Round() => _open.First is LabelSign.Pe or LabelSign.Ap && _bridge.Exposure.Ends.Round;

        private void Write(bool show)
        {
            _round = Round();
            _language = GameLanguage.Code;
            var (heading, words) = _open.Explain(LocalizerHost.Current, _bridge.Exposure.Ends, _cutoff);
            var read = AssistiveSupport.isScreenReaderEnabled;
            if (show)
            {
                _tag.Show(MessageLevel.Info, words, readAloud: read, heading: heading);
            }
            else
            {
                _tag.Reword(words, heading: heading);
            }
            if (read)
            {
                AssistiveSupport.notificationDispatcher.SendAnnouncement(heading.Length > 0 ? heading + "\n" + words : words);
            }
        }

        private void Reset(MessageEnd why)
        {
            _open = default;
            _safe.EnableInClassList(Explains, why == MessageEnd.Replaced);
            if (!_tag.OffScreen)
            {
                _map.Highlight(default);
                _marks.Highlight(default);
            }
        }

        private void Beat()
        {
            var elapsed = Time.unscaledTimeAsDouble - _start;
            var press = _corners.style.scale;
            var scale = _open.Source is FloatingLabel || press.keyword == StyleKeyword.Null ? 1 : press.value.value.y;
            var beat = _round || !_tag.Shown ? default : new LabelBeat(_sign, elapsed, scale);
            _map.Highlight(beat);
            _marks.Highlight(beat);
        }

        private void Place()
        {
            if (!_tag.Shown || _tag.Held || !(_tag.layout.height > 0))
            {
                return;
            }
            var count = 0;
            foreach (var panel in _marks.Panels)
            {
                if (panel.layout.width > 0 && panel.resolvedStyle.display != DisplayStyle.None)
                {
                    _blocked[count++] = panel.worldBound;
                }
            }
            _blocked[count++] = _open.Bounds;
            var size = _tag.layout.size;
            if (!Beside(_safe.worldBound, size, _blocked.AsSpan(0, count), out var at))
            {
                // Allow the same words to wrap taller in the gap between the two side panels.
                var narrower = Mathf.Max(Narrowest, size.x - 36);
                if (_tag.style.maxWidth.value.value != narrower)
                {
                    _tag.style.visibility = Visibility.Hidden;
                    _tag.style.maxWidth = narrower;
                    return;
                }
            }
            if (_tag.style.visibility.keyword != StyleKeyword.Null)
            {
                _tag.style.visibility = StyleKeyword.Null;
            }
            var local = _safe.WorldToLocal(at);
            if (_placed != local)
            {
                _placed = local;
                _tag.style.translate = new Translate(local.x, local.y);
            }
        }

        // Try wrapping before accepting any overlap. At the narrowest width always show the note.
        internal static bool Beside(Rect sky, Vector2 size, ReadOnlySpan<Rect> obstacles, out Vector2 at)
        {
            return Fit(sky, size, obstacles, 6, out at) || Fit(sky, size, obstacles, 0, out at) || size.x <= Narrowest + 1;
        }

        private static bool Fit(Rect sky, Vector2 size, ReadOnlySpan<Rect> obstacles, float gap, out Vector2 at)
        {
            var wish = obstacles[^1].center - size / 2;
            var best = float.PositiveInfinity;
            var fallback = gap == 0;
            var least = fallback ? float.PositiveInfinity : 0;
            var first = fallback ? -3 : -1;
            var last = Vector2.Max(sky.min, sky.max - size);
            at = sky.min;
            for (var x = first; x < obstacles.Length * 2; x++)
            {
                var left = Edge(obstacles, x, 0, wish.x, size.x, gap);
                left = Mathf.Clamp(left, sky.xMin, last.x);
                for (var y = first; y < obstacles.Length * 2; y++)
                {
                    var top = Edge(obstacles, y, 1, wish.y, size.y, gap);
                    var spot = new Rect(new Vector2(left, Mathf.Clamp(top, sky.yMin, last.y)), size);
                    var cost = (spot.position - wish).sqrMagnitude;
                    if (least == 0 && cost >= best)
                    {
                        continue;
                    }
                    var covered = Covered(spot, obstacles, least);
                    if (covered < least || covered == least && cost < best)
                    {
                        (at, least, best) = (spot.position, covered, cost);
                    }
                }
            }
            return least == 0 && best < float.PositiveInfinity && size.x <= sky.width && size.y <= sky.height;
        }

        private static float Edge(ReadOnlySpan<Rect> obstacles, int index, int axis, float center, float size, float gap)
        {
            if (index < 0)
            {
                // Clamp the two extremes to the safe edges, including when both lie inside panels.
                return index == -1 ? center : index == -2 ? float.NegativeInfinity : float.PositiveInfinity;
            }
            var box = obstacles[index / 2];
            return index % 2 == 0 ? box.min[axis] - size - gap : box.max[axis] + gap;
        }

        private static float Covered(Rect spot, ReadOnlySpan<Rect> obstacles, float least)
        {
            var area = 0f;
            foreach (var box in obstacles)
            {
                if (!box.Overlaps(spot))
                {
                    continue;
                }
                area += SafeArea.Overlap(spot, box);
                if (area > least)
                {
                    break;
                }
            }
            return area;
        }
    }
}
