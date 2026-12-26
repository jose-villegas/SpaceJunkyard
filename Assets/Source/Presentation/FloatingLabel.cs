using System;
using System.Globalization;
using Shared.Odometer;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // A sign can stand alone at a point or beside a rolling value. Only the digits turn.
    internal sealed class FloatingLabel : VisualElement, IDisposable
    {
        internal const string Timer = "<font=\"Signs\">\uE1E0</font>";
        private static readonly CustomStyleProperty<Color> Tip = new("--bead-tip");
        private readonly Label _bead;
        private readonly Label _separator;
        private readonly NumberDrum _whole;
        private readonly NumberDrum _fraction;
        private int _last = -1;

        internal FloatingLabel(VisualElement parent, string id, string sign, bool numbered = false)
        {
            name = id;
            pickingMode = PickingMode.Ignore;
            usageHints = UsageHints.DynamicTransform;
            AddToClassList("floating-label");
            _bead = Part("bead", sign);
            _bead.EnableInClassList("symbol", sign == Timer);
            if (numbered)
            {
                _whole = new NumberDrum(Part("whole"));
                _separator = Part("separator");
                _fraction = new NumberDrum(Part("fraction"));
            }
            parent.Add(this);
        }

        public void Dispose()
        {
            _whole?.Dispose();
            _fraction?.Dispose();
            RemoveFromHierarchy();
        }

        internal void Show(int value, string separator, bool snap)
        {
            if (value == _last && !snap)
            {
                return;
            }
            var direction = snap || _last < 0 || UiMotion.Reduced ? 0 : value.CompareTo(_last);
            _last = value;
            var parts = LabelDigits.Split(value, separator == ":");
            _whole.Show(parts.Whole, direction);
            _separator.text = separator;
            _fraction.Show(parts.Fraction, direction);
        }

        internal void Move(Vector2 centre)
        {
            var offset = centre - layout.size * 0.5f;
            style.translate = new Translate(offset.x, offset.y);
        }

        // The caller paints this behind the objects the line might cross.
        internal void Point(Painter2D pen, Vector2 centre, Vector2 mark, Color rim)
        {
            var face = _bead.resolvedStyle.backgroundColor;
            pen.BeginPath();
            pen.MoveTo(centre);
            pen.LineTo(mark);
            pen.lineWidth = 3;
            pen.strokeColor = rim;
            pen.Stroke();
            pen.lineWidth = 1.5f;
            pen.strokeColor = face;
            pen.Stroke();

            var direction = (mark - centre).normalized;
            var side = new Vector2(-direction.y, direction.x) * 6;
            pen.BeginPath();
            pen.MoveTo(centre + side);
            pen.LineTo(centre + direction * (layout.height * 0.81f));
            pen.LineTo(centre - side);
            pen.ClosePath();
            pen.fillColor = customStyle.TryGetValue(Tip, out var tip) ? tip : face;
            pen.Fill();
        }

        private Label Part(string kind, string words = "")
        {
            var label = new Label(words) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(kind);
            Add(label);
            return label;
        }
    }

    // Share both halves of a number across all the labels. The usual range includes
    // 144.0 and 132:05; longer trips can still print their minutes.
    internal static class LabelDigits
    {
        private static readonly string[] Numbers = MakeNumbers();
        private static readonly string[] Seconds = { "00", "01", "02", "03", "04", "05", "06", "07", "08", "09" };

        internal static (string Whole, string Fraction) Split(int value, bool time)
        {
            var radix = time ? 60 : 10;
            var whole = value / radix;
            var fraction = value % radix;
            return (whole < Numbers.Length ? Numbers[whole] : whole.ToString(CultureInfo.InvariantCulture),
                time && fraction < 10 ? Seconds[fraction] : Numbers[fraction]);
        }

        private static string[] MakeNumbers()
        {
            var numbers = new string[200];
            for (var i = 0; i < numbers.Length; i++)
            {
                numbers[i] = i.ToString(CultureInfo.InvariantCulture);
            }
            return numbers;
        }
    }
}
