using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The sign of a kind of part, or a funnel for no kind in particular.
    internal sealed class FilterIcon : VisualElement
    {
        // The funnel is drawn on a square of this many points.
        private const float Drawn = 20;

        private PartKind _kind;

        internal FilterIcon()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("filter-icon");
            generateVisualContent += Draw;
        }

        internal void Show(PartKind kind)
        {
            if (kind == _kind)
            {
                return;
            }
            RemoveFromClassList(ClassFor(_kind));
            _kind = kind;
            AddToClassList(ClassFor(kind));
            MarkDirtyRepaint();
        }

        private static string ClassFor(PartKind kind)
        {
            return kind switch
            {
                PartKind.Drive => "filter-rocket",
                PartKind.Tanks => "tank",
                PartKind.Solar => "sun",
                PartKind.Scoop => "magnet",
                PartKind.Holds => "package",
                PartKind.Beam => "beam",
                _ => "filter-funnel"
            };
        }

        private void Draw(MeshGenerationContext context)
        {
            if (_kind != PartKind.None)
            {
                return;
            }
            var area = contentRect;
            var scale = area.width / Drawn;
            var pen = context.painter2D;
            pen.BeginPath();
            pen.strokeColor = resolvedStyle.color;
            pen.lineWidth = 2;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            pen.MoveTo(At(2, 2));
            pen.LineTo(At(18, 2));
            pen.LineTo(At(12, 10));
            pen.LineTo(At(12, 18));
            pen.LineTo(At(8, 16));
            pen.LineTo(At(8, 10));
            pen.ClosePath();
            pen.Stroke();
            return;

            Vector2 At(float x, float y) => area.min + new Vector2(x, y) * scale;
        }
    }
}
