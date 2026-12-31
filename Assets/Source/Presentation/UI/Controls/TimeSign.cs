using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // Two bars for stopped time, or a triangle for each step of speed, in the colour of its words. The style sheet gives the
    // height and the sign takes the width it needs.
    [UxmlElement]
    internal partial class TimeSign : VisualElement
    {
        // Drawn on a grid of 24 lines, like the other icons.
        private const float Grid = 24;
        private const float Step = 9;
        private int _triangles;

        // None shows the bars.
        internal int Triangles
        {
            get => _triangles;
            set
            {
                _triangles = value;
                Fit();
                MarkDirtyRepaint();
            }
        }

        private float Lines => _triangles == 0 ? Grid : 6 + Step * _triangles;

        public TimeSign()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("time-sign");
            generateVisualContent += Draw;
            RegisterCallback<GeometryChangedEvent>(_ => Fit());
        }

        private void Fit()
        {
            if (layout.height > 0)
            {
                style.width = layout.height * Lines / Grid;
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            var painter = context.painter2D;
            var unit = layout.height / Grid;
            painter.strokeColor = painter.fillColor = resolvedStyle.color;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.lineWidth = (_triangles == 0 ? 5 : 2.5f) * unit;
            painter.BeginPath();
            if (_triangles == 0)
            {
                foreach (var x in stackalloc float[] { 8, 16 })
                {
                    painter.MoveTo(new Vector2(x, 5) * unit);
                    painter.LineTo(new Vector2(x, 19) * unit);
                }
                painter.Stroke();
                return;
            }
            for (var i = 0; i < _triangles; i++)
            {
                var left = 4 + Step * i;
                painter.MoveTo(new Vector2(left, 6) * unit);
                painter.LineTo(new Vector2(left, 18) * unit);
                painter.LineTo(new Vector2(left + 7, 12) * unit);
                painter.ClosePath();
            }
            painter.Fill();
            painter.Stroke();
        }
    }
}
