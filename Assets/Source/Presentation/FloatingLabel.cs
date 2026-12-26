using System;
using System.Globalization;
using Shared.Odometer;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal enum LabelNumber
    {
        Tenths,
        Seconds
    }

    // A sign can stand alone at a point or beside a rolling value. Only the digits turn.
    internal sealed class FloatingLabel : VisualElement, IDisposable
    {
        internal const string Timer = "<font=\"Signs\">\uE1E0</font>";
        private readonly Label _bead;
        private readonly Label _separator;
        private readonly NumberDrum _whole;
        private readonly NumberDrum _fraction;
        private NumberDrum _thousands;
        private NumberDrum _millions;
        private int _last = -1;

        internal FloatingLabel(VisualElement parent, string id, string sign, bool numbered = false)
        {
            name = id;
            pickingMode = PickingMode.Ignore;
            usageHints = UsageHints.DynamicTransform;
            AddToClassList("floating-label");
            if (sign != null)
            {
                _bead = Part("bead", sign);
                _bead.EnableInClassList("symbol", sign == Timer);
                _bead.EnableInClassList("numbered", numbered);
            }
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
            _millions?.Dispose();
            _thousands?.Dispose();
            _whole?.Dispose();
            _fraction?.Dispose();
            RemoveFromHierarchy();
        }

        internal void Show(int value, LabelNumber kind, bool snap, string decimalSeparator = ".")
        {
            var separator = kind == LabelNumber.Seconds ? ":" : decimalSeparator;
            if (value == _last && !snap && _separator.text == separator)
            {
                return;
            }
            var direction = snap || _last < 0 || UiMotion.Reduced ? 0 : value.CompareTo(_last);
            _last = value;
            var parts = LabelDigits.Split(value, kind);
            if (parts.Thousands != 0 || _thousands != null)
            {
                Leading(parts.Thousands, direction);
            }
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
        internal void Point(Painter2D pen, Vector2 centre, Vector2 mark, OrbitColors colors)
        {
            var face = _bead.resolvedStyle.backgroundColor;
            pen.BeginPath();
            pen.MoveTo(centre);
            pen.LineTo(mark);
            pen.lineWidth = 3;
            pen.strokeColor = colors.Rim;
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
            pen.fillColor = colors.BeadTip;
            pen.Fill();
        }

        private Label Part(string kind, string words = "")
        {
            var label = new Label(words) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(kind);
            Add(label);
            return label;
        }

        // Longer trips add groups on the left. The colon and the last three places keep their columns.
        private void Leading(int thousands, int direction)
        {
            var millions = thousands / 1000;
            _thousands ??= MoreDigits();
            if (millions > 0 || _millions != null)
            {
                _millions ??= MoreDigits();
                _millions.Show(LabelDigits.Group(millions), direction);
            }
            _thousands.Show(LabelDigits.Group(thousands), direction);
            EnableInClassList("long", thousands > 0);
            EnableInClassList("extended", millions > 0);
        }

        private NumberDrum MoreDigits()
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(_thousands == null ? "thousands" : "millions");
            Insert(_bead == null ? 0 : 1, label);
            return new NumberDrum(label);
        }
    }

    // Cache three places at a time, including the leading zeroes inside a long number.
    internal static class LabelDigits
    {
        private static readonly string[] Numbers = MakeNumbers(1000, "0");
        private static readonly string[] Padded = MakeNumbers(100, "000");
        private static readonly string[] Seconds = { "00", "01", "02", "03", "04", "05", "06", "07", "08", "09" };

        internal static (int Thousands, string Whole, string Fraction) Split(int value, LabelNumber kind)
        {
            var time = kind == LabelNumber.Seconds;
            var radix = time ? 60 : 10;
            var whole = value / radix;
            var fraction = value % radix;
            return (whole / Numbers.Length, Group(whole), time && fraction < 10 ? Seconds[fraction] : Numbers[fraction]);
        }

        internal static string Group(int value)
        {
            var group = value % Numbers.Length;
            return value >= Numbers.Length && group < Padded.Length ? Padded[group] : Numbers[group];
        }

        private static string[] MakeNumbers(int count, string format)
        {
            var numbers = new string[count];
            for (var i = 0; i < numbers.Length; i++)
            {
                numbers[i] = i.ToString(format, CultureInfo.InvariantCulture);
            }
            return numbers;
        }
    }
}
