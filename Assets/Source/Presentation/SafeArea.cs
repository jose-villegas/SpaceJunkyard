using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    [UxmlElement]
    internal partial class SafeArea : VisualElement
    {
        private Rect _insets;

        public SafeArea()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = style.right = style.top = style.bottom = 0;
            if (Application.isMobilePlatform)
            {
                // A landscape flip can move the notch without changing the panel dimensions.
                schedule.Execute(ApplyInsets).Every(250);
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
