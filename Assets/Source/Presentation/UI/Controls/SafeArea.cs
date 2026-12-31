using System;
using UnityEngine;
using UnityEngine.UIElements;
// The simulated screen and platform, so that the Device Simulator shows what a phone would.
using Application = UnityEngine.Device.Application;
using Screen = UnityEngine.Device.Screen;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // Keeps its panels clear of notches and rounded corners, and marks itself compact when there is less room than the
    // usual layout needs, as on a phone or at a larger UI size. Slim is less room still: a small phone, or a larger size on
    // one. Narrow is slim without the width for full panels on both sides of the ship.
    [UxmlElement]
    internal partial class SafeArea : VisualElement
    {
        internal const float RoomyWidth = 1000;
        internal const float RoomyHeight = 560;
        internal const float SlimWidth = 600;
        internal const float SlimHeight = 320;
        internal const float NarrowWidth = 530;

        private readonly IVisualElementScheduledItem _poll;
        private Rect _insets;

        internal event Action CompactChanged;

        internal bool Compact { get; private set; }

        public SafeArea()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = style.right = style.top = style.bottom = 0;
            RegisterCallback<GeometryChangedEvent>(Measure);
            if (Application.isMobilePlatform)
            {
                // A landscape flip can move the notch without changing the panel dimensions.
                _poll = schedule.Execute(ApplyInsets).Every(250);
            }
        }

        internal static float Overlap(Rect a, Rect b)
        {
            return Mathf.Max(Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), 0) *
                Mathf.Max(Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin), 0);
        }

        private void Measure(GeometryChangedEvent evt)
        {
            // Hidden, as a closed pop-up is: neither roomy nor slim, and no notch to follow.
            if (evt.newRect.width <= 0 || evt.newRect.height <= 0)
            {
                _poll?.Pause();
                return;
            }
            _poll?.Resume();
            var compact = evt.newRect.width < RoomyWidth || evt.newRect.height < RoomyHeight;
            EnableInClassList("compact", compact);
            EnableInClassList("slim", evt.newRect.width < SlimWidth || evt.newRect.height < SlimHeight);
            EnableInClassList("narrow", evt.newRect.width < NarrowWidth);
            if (compact != Compact)
            {
                Compact = compact;
                CompactChanged?.Invoke();
            }
        }

        private void ApplyInsets()
        {
            var safe = Screen.safeArea;
            if (Screen.width <= 0 || Screen.height <= 0 || safe.width <= 0 || safe.height <= 0)
            {
                return;
            }

            var normalized = new Rect(safe.x / Screen.width, safe.y / Screen.height,
                safe.width / Screen.width, safe.height / Screen.height);
            if (_insets == normalized)
            {
                return;
            }

            _insets = normalized;
            style.left = Length.Percent(100 * normalized.xMin);
            style.right = Length.Percent(100 * (1 - normalized.xMax));
            style.top = Length.Percent(100 * (1 - normalized.yMax));
            style.bottom = Length.Percent(100 * normalized.yMin);
        }
    }
}
