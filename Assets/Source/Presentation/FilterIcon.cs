using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal sealed class FilterIcon : VisualElement
    {
        private readonly bool _handle;
        private PartKind _kind;

        internal FilterIcon(bool handle)
        {
            _handle = handle;
            pickingMode = PickingMode.Ignore;
            AddToClassList("filter-icon");
            generateVisualContent += Draw;
        }

        internal void Show(PartKind kind)
        {
            if (kind != _kind)
            {
                RemoveFromClassList(ClassFor(_kind));
                _kind = kind;
                AddToClassList(ClassFor(kind));
            }
            MarkDirtyRepaint();
        }

        internal static VisualElement Check()
        {
            var check = new VisualElement { pickingMode = PickingMode.Ignore };
            check.AddToClassList("filter-check");
            check.generateVisualContent += context =>
            {
                var pen = Stroke(context, check.resolvedStyle.color);
                pen.MoveTo(new Vector2(2, 5));
                pen.LineTo(new Vector2(4, 7));
                pen.LineTo(new Vector2(9, 2));
                pen.Stroke();
            };
            return check;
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
                _ => "filter-grid"
            };
        }

        private static Painter2D Stroke(MeshGenerationContext context, Color ink)
        {
            var pen = context.painter2D;
            pen.strokeColor = ink;
            pen.lineWidth = 2;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            pen.BeginPath();
            return pen;
        }

        private void Draw(MeshGenerationContext context)
        {
            if (_kind != PartKind.None)
            {
                return;
            }
            var pen = Stroke(context, resolvedStyle.color);
            if (_handle)
            {
                pen.MoveTo(new Vector2(2, 2));
                pen.LineTo(new Vector2(18, 2));
                pen.LineTo(new Vector2(12, 10));
                pen.LineTo(new Vector2(12, 18));
                pen.LineTo(new Vector2(8, 16));
                pen.LineTo(new Vector2(8, 10));
                pen.ClosePath();
                pen.Stroke();
                return;
            }
            pen.fillColor = resolvedStyle.color;
            for (var i = 0; i < 4; i++)
            {
                var p = new Vector2(1 + i % 2 * 10, 1 + i / 2 * 10);
                pen.MoveTo(p + new Vector2(2, 0));
                pen.ArcTo(p + new Vector2(8, 0), p + new Vector2(8, 8), 2);
                pen.ArcTo(p + new Vector2(8, 8), p + new Vector2(0, 8), 2);
                pen.ArcTo(p + new Vector2(0, 8), p, 2);
                pen.ArcTo(p, p + new Vector2(2, 0), 2);
                pen.ClosePath();
            }
            pen.Fill();
        }
    }
}
