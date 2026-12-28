using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // How full the tank is, and with stripes how much of that a trip takes. It never shows more stripes than there is fuel.
    internal sealed class FuelBar : VisualElement
    {
        private readonly VisualElement _fill = new() { pickingMode = PickingMode.Ignore };
        private readonly VisualElement _used = new() { pickingMode = PickingMode.Ignore };

        internal FuelBar()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("gauge");
            AddToClassList("fuel-bar");
            _fill.AddToClassList("fill");
            _fill.AddToClassList("fuel-left");
            _used.AddToClassList("fuel-used");
            _used.Add(new Stripes());
            _fill.Add(_used);
            Add(_fill);
        }

        // Both in percent of a full tank.
        internal void Show(int aboard, int used)
        {
            var taken = Mathf.Clamp(used, 0, aboard);
            _fill.style.width = Length.Percent(aboard);
            _used.style.display = taken > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _used.style.width = Length.Percent(aboard > 0 ? 100f * taken / aboard : 0);
        }

        // Slanted, in the colour of the words here. What holds them cuts them off at the round end.
        private sealed class Stripes : VisualElement
        {
            // From one to the next, how wide each is, and how far it leans over its own height, in points.
            private const float Pitch = 6;
            private const float Wide = 3;
            private const float Lean = 0.58f;

            internal Stripes()
            {
                pickingMode = PickingMode.Ignore;
                AddToClassList("fuel-stripes");
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext context)
            {
                var area = contentRect;
                if (!(area.width > 0 && area.height > 0))
                {
                    return;
                }
                var painter = context.painter2D;
                painter.fillColor = resolvedStyle.color;
                var lean = Lean * area.height;
                // Counted from the end that stays in its place while the tank empties.
                for (var right = area.xMax; right > area.xMin - lean; right -= Pitch)
                {
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(right - Wide, area.yMax));
                    painter.LineTo(new Vector2(right, area.yMax));
                    painter.LineTo(new Vector2(right + lean, area.yMin));
                    painter.LineTo(new Vector2(right + lean - Wide, area.yMin));
                    painter.ClosePath();
                    painter.Fill();
                }
            }
        }
    }
}