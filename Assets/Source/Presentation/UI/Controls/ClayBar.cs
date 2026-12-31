using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // How full something is, in the colour of its kind, and with stripes how much of that will be used. There are never more stripes than
    // there is to use.
    internal sealed class ClayBar : VisualElement
    {
        private readonly VisualElement _used = new() { pickingMode = PickingMode.Ignore };

        // What beats when it runs low.
        internal VisualElement Fill { get; } = new() { pickingMode = PickingMode.Ignore };

        internal ClayBar(string kind, bool striped = false)
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("clay-bar");
            Fill.AddToClassList("bar-fill");
            Fill.AddToClassList($"fill-{kind}");
            if (striped)
            {
                _used.AddToClassList("bar-used");
                _used.Add(new Stripes());
                Fill.Add(_used);
            }
            Add(Fill);
        }

        // Both in percent of a full one.
        internal void Show(float aboard, float used = 0)
        {
            var taken = Mathf.Clamp(used, 0, aboard);
            Fill.style.width = Length.Percent(aboard);
            _used.style.display = taken > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _used.style.width = Length.Percent(aboard > 0 ? 100 * taken / aboard : 0);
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
                AddToClassList("bar-stripes");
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
