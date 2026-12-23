using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // One translucent fill: overlapping panels would leave a dark line through the join.
    internal sealed class TraySurface : VisualElement
    {
        private const float Duration = 0.13f;
        private static readonly Vector2 Closed = new(28, 48);

        private readonly IVisualElementScheduledItem _motion;
        private Vector2 _size = Closed;
        private Vector2 _from;
        private Vector2 _to = Closed;
        private float _start;

        internal TraySurface()
        {
            name = "tray-surface";
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            _motion = schedule.Execute(Step).Every(16);
            _motion.Pause();
        }

        internal void Resize(Vector2? extension, bool animate)
        {
            _to = extension ?? Closed;
            _motion.Pause();
            if (!animate)
            {
                _size = _to;
                MarkDirtyRepaint();
                return;
            }
            _from = _size;
            _start = Time.unscaledTime;
            _motion.Resume();
        }

        private void Step()
        {
            var t = Mathf.Clamp01((Time.unscaledTime - _start) / Duration);
            _size = Vector2.Lerp(_from, _to, 1 - (1 - t) * (1 - t));
            MarkDirtyRepaint();
            if (t >= 1)
            {
                _motion.Pause();
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            var width = layout.width;
            var height = layout.height;
            if (height <= 0 || width <= 0)
            {
                return;
            }
            var right = width + _size.x;
            var radius = Mathf.Min(parent.resolvedStyle.borderTopLeftRadius, height / 2);
            var bottom = Mathf.Min(_size.y, height);
            var inward = Mathf.Min(11, Mathf.Min(_size.x - radius, (height - bottom) / 2));
            var pen = context.painter2D;
            pen.fillColor = resolvedStyle.color;
            pen.BeginPath();
            pen.MoveTo(new Vector2(radius, 0));
            pen.ArcTo(new Vector2(right, 0), new Vector2(right, bottom), radius);
            if (inward > 0)
            {
                pen.ArcTo(new Vector2(right, bottom), new Vector2(width, bottom), radius);
                pen.ArcTo(new Vector2(width, bottom), new Vector2(width, height), inward);
                pen.ArcTo(new Vector2(width, height), new Vector2(0, height), Mathf.Min(radius, height - bottom - inward));
            }
            else
            {
                pen.ArcTo(new Vector2(right, height), new Vector2(0, height), radius);
            }
            pen.ArcTo(new Vector2(0, height), Vector2.zero, radius);
            pen.ArcTo(Vector2.zero, new Vector2(radius, 0), radius);
            pen.ClosePath();
            pen.Fill();
        }
    }
}
