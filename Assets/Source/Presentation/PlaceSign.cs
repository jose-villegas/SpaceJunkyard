using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Says why a part in hand may not stay where it is: a dashed line around it, and a sign on a plate next to it. Past the build
    // area the nearest side of that shows too. It lies over the whole bench and takes no touches.
    [UxmlElement]
    internal partial class PlaceSign : VisualElement
    {
        private const float Dash = 7;
        private const float DashGap = 5;
        // A dot is a dash without length, which the painter would leave out.
        private const float Dot = 0.1f;
        private const float DotGap = 7;
        private const float Line = 2;
        // The dark line under it, which shows on light clay.
        private const float Under = 3;

        private static readonly CustomStyleProperty<Color> LineName = new("--misplaced");
        private static readonly CustomStyleProperty<Color> UnderName = new("--misplaced-under");
        private static readonly CustomStyleProperty<Color> SideName = new("--build-side");
        private static readonly CustomStyleProperty<Color> FaceName = new("--build-side-face");
        // The class of each sign in Shipyard.uss.
        private static readonly Dictionary<PlaceFault, string> Looks = new()
        {
            [PlaceFault.Outside] = "outside", [PlaceFault.Overlap] = "overlap", [PlaceFault.Apart] = "apart"
        };

        private readonly VisualElement _plate;
        private readonly List<Vector2> _points = new();
        private readonly List<int> _ends = new();
        private Color _line;
        private Color _under;
        private Color _side;
        private Color _face;

        // In points of the panel. The yard fills them before it shows them.
        internal List<Vector2> Outline { get; } = new();
        internal List<Vector2> Side { get; } = new();
        internal PlaceFault Fault { get; private set; }

        public PlaceSign()
        {
            pickingMode = PickingMode.Ignore;
            _plate = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            _plate.AddToClassList("place-plate");
            var sign = new VisualElement { pickingMode = PickingMode.Ignore };
            sign.AddToClassList("place-icon");
            var ring = new VisualElement { pickingMode = PickingMode.Ignore };
            ring.AddToClassList("place-ring");
            _plate.Add(sign);
            _plate.Add(ring);
            Add(_plate);
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(_ => ReadColors());
            style.display = DisplayStyle.None;
        }

        // The plate has its middle here. A share of none hides it all.
        internal void Show(PlaceFault fault, Vector2 plate, float share)
        {
            style.display = share > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (share <= 0)
            {
                Fault = PlaceFault.None;
                return;
            }
            Fault = fault;
            foreach (var (item, look) in Looks)
            {
                EnableInClassList(look, item == fault);
            }
            style.opacity = share;
            _plate.style.translate = new Translate(plate.x - SignSpot.Size / 2, plate.y - SignSpot.Size / 2);
            MarkDirtyRepaint();
        }

        private void ReadColors()
        {
            customStyle.TryGetValue(LineName, out _line);
            customStyle.TryGetValue(UnderName, out _under);
            customStyle.TryGetValue(SideName, out _side);
            customStyle.TryGetValue(FaceName, out _face);
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            var painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            if (Fault == PlaceFault.Outside && Side.Count > 0)
            {
                painter.fillColor = _face;
                painter.BeginPath();
                painter.MoveTo(Side[0]);
                for (var i = 1; i < Side.Count; i++)
                {
                    painter.LineTo(Side[i]);
                }
                painter.ClosePath();
                painter.Fill();
                DashedLine.Cut(Side, Dot, DotGap, _points, _ends);
                Stroke(painter, _side, Line);
            }
            DashedLine.Cut(Outline, Dash, DashGap, _points, _ends);
            Stroke(painter, _under, Under);
            Stroke(painter, _line, Line);
        }

        private void Stroke(Painter2D painter, Color color, float width)
        {
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            var from = 0;
            foreach (var end in _ends)
            {
                painter.MoveTo(_points[from]);
                for (var i = from + 1; i < end; i++)
                {
                    painter.LineTo(_points[i]);
                }
                from = end;
            }
            painter.Stroke();
        }
    }
}
