using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Screen = UnityEngine.Device.Screen;

namespace SpaceJunkyard.Presentation
{
    // Visibility is local to the screen. The registration says what a cue means, not just where it stands.
    internal sealed class ReasonLink
    {
        internal static bool Visible(VisualElement element)
        {
            var bounds = element.worldBound;
            if (element.panel == null || !(bounds.width > 0 && bounds.height > 0))
            {
                return false;
            }
            for (var part = element; part != null; part = part.hierarchy.parent)
            {
                var style = part.resolvedStyle;
                if (!part.visible || style.display == DisplayStyle.None || style.opacity <= 0 ||
                    part != element && part.style.overflow.value == Overflow.Hidden && !part.worldBound.Contains(bounds.center))
                {
                    return false;
                }
                if (part is ScrollView scroll && !scroll.contentViewport.worldBound.Contains(bounds.center))
                {
                    return false;
                }
            }
            return true;
        }
    }

    internal sealed class ReasonLink<T> where T : struct, Enum
    {
        private const float Near = 20;
        private const double RepeatSeconds = 4;
        private const float MillimetresPerInch = 25.4f;

        private readonly ScreenToast _toast;
        private readonly List<Cue> _cues = new();
        private (VisualElement Button, T Reason, double At) _last;
        private (VisualElement Button, T Reason) _answer;

        internal ReasonLink(ScreenToast toast)
        {
            _toast = toast;
        }

        internal void Speaks(T reason, VisualElement element, Action pulse, Func<bool> says = null)
        {
            _cues.Add(new Cue(reason, element, pulse, says));
        }

        internal void Explain(VisualElement button, T reason, MessageLevel level, string words)
        {
            var now = Time.realtimeSinceStartupAsDouble;
            var key = (button, reason);
            var repeat = _last.Button == button && Same(_last.Reason, reason) && Repeated(now, _last.At);
            _last = (button, reason, now);
            if (!UiMotion.Reduced && TryCue(button, reason, out var cue, out var gap))
            {
                cue.Pulse();
                if (!repeat && IsNear(gap, button.panel.scaledPixelsPerPoint, UiSize.Dpi ?? Screen.dpi))
                {
                    return;
                }
            }

            if (_answer.Button == button && Same(_answer.Reason, reason) && _toast.Repeat(words))
            {
                return;
            }
            if (_toast.Say(level, words, true))
            {
                _answer = key;
            }
        }

        internal void Clear()
        {
            _last = default;
            _answer = default;
            _toast.Hide();
        }

        internal static bool Repeated(double now, double last)
        {
            return now - last < RepeatSeconds;
        }

        internal static bool IsNear(float gap, float pixelsPerPoint, float dpi)
        {
            return dpi > 0 && float.IsFinite(dpi) && gap * pixelsPerPoint * MillimetresPerInch <= Near * dpi;
        }

        private bool TryCue(VisualElement button, T reason, out Cue nearest, out float gap)
        {
            nearest = default;
            gap = float.PositiveInfinity;
            foreach (var cue in _cues)
            {
                if (!Same(cue.Reason, reason) || cue.Element.panel != button.panel ||
                    cue.Says?.Invoke() == false || !ReasonLink.Visible(cue.Element))
                {
                    continue;
                }
                var distance = EdgeDistance(button.worldBound, cue.Element.worldBound);
                if (distance < gap)
                {
                    gap = distance;
                    nearest = cue;
                }
            }
            return nearest.Element != null;
        }

        private static float EdgeDistance(Rect a, Rect b)
        {
            var x = Mathf.Max(0, a.xMin - b.xMax, b.xMin - a.xMax);
            var y = Mathf.Max(0, a.yMin - b.yMax, b.yMin - a.yMax);
            return Mathf.Sqrt(x * x + y * y);
        }

        private static bool Same(T left, T right)
        {
            return EqualityComparer<T>.Default.Equals(left, right);
        }

        private readonly struct Cue
        {
            internal readonly T Reason;
            internal readonly VisualElement Element;
            internal readonly Action Pulse;
            internal readonly Func<bool> Says;

            internal Cue(T reason, VisualElement element, Action pulse, Func<bool> says)
            {
                Reason = reason;
                Element = element;
                Pulse = pulse;
                Says = says;
            }
        }
    }
}
