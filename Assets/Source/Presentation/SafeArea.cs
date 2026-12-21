using UnityEngine;
using UnityEngine.UIElements;
// The simulated screen and platform, so that the Device Simulator shows what a phone would.
using Application = UnityEngine.Device.Application;
using Screen = UnityEngine.Device.Screen;

namespace SpaceJunkyard.Presentation
{
    // Keeps its panels clear of notches and rounded corners, and marks itself compact when there is less room than the
    // usual layout needs, as on a phone or at a larger UI size. Slim is less room still: a small phone, or a larger size on
    // one.
    [UxmlElement]
    internal partial class SafeArea : VisualElement
    {
        internal const float RoomyWidth = 1000;
        internal const float RoomyHeight = 560;
        internal const float SlimWidth = 600;
        internal const float SlimHeight = 320;

        private Rect _insets;

        public SafeArea()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = style.right = style.top = style.bottom = 0;
            RegisterCallback<GeometryChangedEvent>(Measure);
            if (Application.isMobilePlatform)
            {
                // A landscape flip can move the notch without changing the panel dimensions.
                schedule.Execute(ApplyInsets).Every(250);
            }
        }

        private void Measure(GeometryChangedEvent evt)
        {
            EnableInClassList("compact", evt.newRect.width < RoomyWidth || evt.newRect.height < RoomyHeight);
            EnableInClassList("slim", evt.newRect.width < SlimWidth || evt.newRect.height < SlimHeight);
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
