using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Application = UnityEngine.Device.Application;

namespace SpaceJunkyard.Presentation
{
    // The seat belongs to the screen; the PopUp still owns motion, timing and input.
    internal sealed class ScreenToast : IDisposable
    {
        private const float Gap = 8;
        private const float PhoneWidth = 330;
        private const float DesktopWidth = 420;
        private const float MinimumHeight = 48;

        private readonly VisualElement _area;
        private readonly VisualElement[] _panels;
        private readonly List<Rect> _occupied = new();
        private readonly VisualElement _seat;
        private readonly PopUp _message;
        private readonly Label _words;
        private string _shown;
        private Action<MessageEnd> _left;

        internal ScreenToast(VisualElement area, params VisualElement[] panels)
        {
            _area = area;
            _panels = panels;
            _seat = new VisualElement { pickingMode = PickingMode.Ignore };
            _seat.style.position = Position.Absolute;
            // A toast in the lower row must not slide across controls in the upper one.
            _seat.style.overflow = Overflow.Hidden;
            _message = new PopUp { name = "screen-toast", Closable = true };
            _message.style.minHeight = MinimumHeight;
            _words = _message.Q<Label>(className: "words");
            _seat.Add(_message);
            _area.Add(_seat);
            _message.Left += Left;
            _area.RegisterCallback<GeometryChangedEvent>(Measure);
            foreach (var panel in _panels)
            {
                panel.RegisterCallback<GeometryChangedEvent>(Measure);
            }
        }

        public void Dispose()
        {
            _message.Leave(MessageEnd.Aside, true);
            _message.Left -= Left;
            _area.UnregisterCallback<GeometryChangedEvent>(Measure);
            foreach (var panel in _panels)
            {
                panel.UnregisterCallback<GeometryChangedEvent>(Measure);
            }
            _seat.RemoveFromHierarchy();
        }

        internal bool Say(MessageLevel level, string words, bool answer, Action<MessageEnd> left = null)
        {
            if (!answer && _message.Shown || !Seat(words))
            {
                return false;
            }
            if (answer)
            {
                _message.Leave(MessageEnd.Replaced, true);
            }
            if (!_message.Show(level, words))
            {
                return false;
            }
            _shown = words;
            _left = left;
            return true;
        }

        internal bool Repeat(string words)
        {
            if (!_message.Shown)
            {
                return false;
            }
            if (_shown != words)
            {
                _shown = words;
                _message.Reword(words);
            }
            _message.Extend();
            Seat(words);
            return true;
        }

        internal void Hide()
        {
            _message.Leave(MessageEnd.Aside, true);
        }

        private void Left(MessageEnd reason)
        {
            var left = _left;
            _left = null;
            _shown = null;
            left?.Invoke(reason);
        }

        private void Measure(GeometryChangedEvent evt)
        {
            if (_shown != null && !Seat(_shown))
            {
                Hide();
            }
        }

        private bool Seat(string words)
        {
            _occupied.Clear();
            foreach (var panel in _panels)
            {
                if (ReasonLink.Visible(panel))
                {
                    _occupied.Add(_area.WorldToLocal(panel.worldBound));
                }
            }
            var bare = RoleText.Bare(words);
            var style = _message.resolvedStyle;
            var horizontal = Mathf.Max(83, style.paddingLeft + style.paddingRight + 24);
            var max = Mathf.Min(Application.isMobilePlatform ? PhoneWidth : DesktopWidth, _area.layout.width - 2 * Gap);
            var natural = Width(bare, horizontal, max);
            var firstHeight = Height(bare, horizontal, natural);
            var second = MinimumHeight + 2 * Gap;
            var size = new Vector2(natural, firstHeight);
            if (TrySeat(_area.contentRect, _occupied, size, Gap, out var seat) ||
                TrySeat(_area.contentRect, _occupied, size, second, out seat) ||
                Wrap(bare, horizontal, natural, second, out seat))
            {
                _seat.style.left = seat.x;
                _seat.style.top = seat.y;
                _seat.style.width = seat.width;
                return true;
            }
            return false;
        }

        private float Width(string words, float chrome, float max)
        {
            var width = _words.MeasureTextSize(words, 0, VisualElement.MeasureMode.Undefined,
                0, VisualElement.MeasureMode.Undefined).x;
            return Mathf.Min(max, Mathf.Ceil((float.IsFinite(width) && width > 0 ? width : words.Length * 9) + chrome + 2));
        }

        private float Height(string words, float chrome, float width)
        {
            var height = _words.MeasureTextSize(words, Mathf.Max(1, width - chrome), VisualElement.MeasureMode.AtMost,
                0, VisualElement.MeasureMode.Undefined).y;
            var style = _message.resolvedStyle;
            return Mathf.Max(MinimumHeight, Mathf.Ceil(height + style.paddingTop + style.paddingBottom + 6));
        }

        private bool Wrap(string words, float chrome, float natural, float second, out Rect seat)
        {
            for (var width = natural - 8; width >= chrome + 56; width -= 8)
            {
                var size = new Vector2(width, Height(words, chrome, width));
                if (TrySeat(_area.contentRect, _occupied, size, second, out seat) ||
                    TrySeat(_area.contentRect, _occupied, size, Gap, out seat))
                {
                    return true;
                }
            }
            seat = default;
            return false;
        }

        internal static bool TrySeat(Rect area, IReadOnlyList<Rect> occupied, Vector2 size, float top, out Rect seat)
        {
            seat = default;
            var left = area.xMin + Gap;
            var right = area.xMax - Gap - size.x;
            if (!(size.x > 0 && size.y > 0 && right >= left && top + size.y <= area.yMax - Gap))
            {
                return false;
            }
            var centre = area.center.x - size.x * 0.5f;
            var best = float.PositiveInfinity;
            TakeSeat(occupied, new Rect(Mathf.Clamp(centre, left, right), top, size.x, size.y), centre, ref seat, ref best);
            foreach (var panel in occupied)
            {
                var before = Mathf.Clamp(panel.xMin - Gap - size.x, left, right);
                var after = Mathf.Clamp(panel.xMax + Gap, left, right);
                TakeSeat(occupied, new Rect(before, top, size.x, size.y), centre, ref seat, ref best);
                TakeSeat(occupied, new Rect(after, top, size.x, size.y), centre, ref seat, ref best);
            }
            return !float.IsPositiveInfinity(best);
        }

        private static void TakeSeat(IReadOnlyList<Rect> occupied, Rect proposed, float centre, ref Rect seat, ref float best)
        {
            var distance = Mathf.Abs(centre - proposed.x);
            if (distance >= best)
            {
                return;
            }
            foreach (var panel in occupied)
            {
                if (proposed.Overlaps(new Rect(panel.x - Gap, panel.y, panel.width + 2 * Gap, panel.height)))
                {
                    return;
                }
            }
            best = distance;
            seat = proposed;
        }
    }
}
