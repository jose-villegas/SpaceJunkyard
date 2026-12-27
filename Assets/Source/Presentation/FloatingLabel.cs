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
        private readonly Label _prefix;
        private readonly Label _bead;
        private readonly Label _separator;
        private readonly DigitGroup _whole;
        private readonly Label _fractionLabel;
        private readonly NumberDrum _fraction;
        private DigitGroup _thousands;
        private DigitGroup _millions;
        private int _columns;
        private int _last = -1;
        private LabelSign _first;
        private LabelSign _second;
        private bool _numbered;

        internal FloatingLabel(VisualElement parent, string id, string sign, bool numbered = false, bool variable = false)
        {
            name = id;
            pickingMode = PickingMode.Ignore;
            usageHints = UsageHints.DynamicTransform;
            AddToClassList("floating-label");
            if (variable)
            {
                _prefix = Part("prefix");
                _prefix.AddToClassList("bead");
            }
            if (sign != null)
            {
                _bead = Part("bead", sign);
                _bead.EnableInClassList("symbol", sign == Timer);
                _bead.EnableInClassList("numbered", numbered);
            }
            if (variable)
            {
                _bead.generateVisualContent += Flame;
            }
            if (numbered)
            {
                _whole = new DigitGroup("whole");
                Add(_whole);
                _separator = Part("separator");
                _fractionLabel = Part("fraction");
                _fraction = new NumberDrum(_fractionLabel);
                _numbered = true;
            }
            parent.Add(this);
            ClayFaces.Dress(this);
        }

        public void Dispose()
        {
            if (_prefix != null)
            {
                _bead.generateVisualContent -= Flame;
            }
            _millions?.Dispose();
            _thousands?.Dispose();
            _whole?.Dispose();
            _fraction?.Dispose();
            RemoveFromHierarchy();
        }

        internal void Signs(LabelSign first, LabelSign second, bool number)
        {
            if (_first != first || _second != second)
            {
                _first = first;
                _second = second;
                EnableInClassList("paired", second != LabelSign.None);
                if (second != LabelSign.None)
                {
                    Sign(_prefix, first);
                }
                Sign(_bead, second == LabelSign.None ? first : second);
                _bead.MarkDirtyRepaint();
            }
            if (_numbered != number)
            {
                _numbered = number;
                _bead.EnableInClassList("numbered", number);
                _whole.style.display = _separator.style.display = _fractionLabel.style.display =
                    number ? DisplayStyle.Flex : DisplayStyle.None;
                if (!number)
                {
                    _millions?.Show("", 0);
                    _thousands?.Show("", 0);
                    _whole.Show("", 0);
                    _fraction.Show("", 0);
                    EnableInClassList("long", false);
                    EnableInClassList("extended", false);
                    _columns = 0;
                }
            }
            EnableInClassList("tail", number);
        }

        internal void Follow(in LabelSeat seat, string separator, bool snap)
        {
            var changed = _first != seat.First || _second != seat.Second || _numbered != seat.Number.HasValue;
            if (changed)
            {
                Signs(seat.First, seat.Second, seat.Number.HasValue);
            }
            if (seat.Number is int value && !seat.IsClock)
            {
                var places = seat.Places;
                Show(value, seat.Kind, ref places, snap || changed, separator);
            }
            var box = seat.Box;
            var width = Mathf.Round(box.Half.X * 2 / seat.Scale);
            var place = parent.style;
            if (place.width.value.value != width)
            {
                place.width = width;
            }
            place.translate = new Translate(box.Center.X - width / 2, box.Center.Y - 10.5f);
            place.scale = new Scale(new Vector3(seat.Scale, seat.Scale, 1));
        }

        internal void Show(int value, LabelNumber kind, ref int places, bool snap, string decimalSeparator = ".")
        {
            var separator = kind == LabelNumber.Seconds ? ":" : decimalSeparator;
            if (value == _last && places == _columns && !snap && _separator.text == separator)
            {
                return;
            }
            var direction = snap || _last < 0 || UiMotion.Reduced ? 0 : value.CompareTo(_last);
            _last = value;
            EnableInClassList("clock", kind == LabelNumber.Seconds);
            var parts = LabelDigits.Split(value, kind);
            places = LabelDigits.Reserve(places, parts.Thousands, parts.Whole);
            if (_columns != places)
            {
                SizeGroups(places);
            }
            _millions?.Show(LabelDigits.Leading(parts.Thousands / 1000), direction);
            _thousands?.Show(LabelDigits.Leading(parts.Thousands), direction);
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
        internal void Point(Painter2D pen, Vector2 centre, Vector2 mark, OrbitColors colors, float scale = 1)
        {
            var face = ClayFaces.Colour(_bead) ?? colors.BeadTip;
            for (var pass = 0; pass < 2; pass++)
            {
                pen.lineWidth = pass == 0 ? 3 : 1.5f;
                pen.strokeColor = pass == 0 ? colors.Rim : face;
                pen.BeginPath();
                pen.MoveTo(centre);
                pen.LineTo(mark);
                pen.Stroke();
            }

            var direction = (mark - centre).normalized;
            var side = new Vector2(-direction.y, direction.x) * (6 * scale);
            pen.BeginPath();
            pen.MoveTo(centre + side);
            pen.LineTo(Vector2.MoveTowards(centre, mark, _bead.layout.height * 0.81f * scale));
            pen.LineTo(centre - side);
            pen.ClosePath();
            pen.fillColor = colors.BeadTip;
            pen.Fill();
        }

        private static void Sign(Label label, LabelSign sign)
        {
            label.EnableInClassList("symbol", sign != LabelSign.Pe && sign != LabelSign.Ap);
            label.text = sign switch
            {
                LabelSign.Magnet => "<font=\"Signs\">\uE2B5</font>",
                LabelSign.Fuel => "<font=\"Signs\">\uE2AF</font>",
                LabelSign.Coins => "<font=\"Signs\">\uE097</font>",
                LabelSign.Pe => "Pe",
                LabelSign.Ap => "Ap",
                LabelSign.Timer => Timer,
                _ => ""
            };
        }

        // The flame shares the sign font's 24 point grid, stroke and rounded joins.
        private void Flame(MeshGenerationContext context)
        {
            if ((_second == LabelSign.None ? _first : _second) != LabelSign.Flame)
            {
                return;
            }
            var pen = context.painter2D;
            var unit = _bead.layout.height * 0.7f / 24;
            var origin = _bead.contentRect.center - Vector2.one * (12 * unit);
            pen.strokeColor = _bead.resolvedStyle.color;
            pen.lineJoin = LineJoin.Round;
            pen.lineWidth = 2.5f * unit;
            pen.BeginPath();
            pen.MoveTo(origin + new Vector2(8, 2) * unit);
            pen.BezierCurveTo(origin + new Vector2(17, 7) * unit, origin + new Vector2(21, 12) * unit, origin + new Vector2(19, 17) * unit);
            pen.BezierCurveTo(origin + new Vector2(16, 26) * unit, origin + new Vector2(1, 21) * unit, origin + new Vector2(6, 11) * unit);
            pen.LineTo(origin + new Vector2(9, 14) * unit);
            pen.QuadraticCurveTo(origin + new Vector2(12, 10) * unit, origin + new Vector2(8, 2) * unit);
            pen.ClosePath();
            pen.Stroke();
        }

        private Label Part(string kind, string words = "")
        {
            var label = new Label(words) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(kind);
            Add(label);
            return label;
        }

        private void SizeGroups(int places)
        {
            _columns = places;
            _whole.Reserve(places);
            if (places > 3)
            {
                _thousands ??= MoreDigits("thousands");
                _thousands.Reserve(places - 3);
            }
            if (places > 6)
            {
                _millions ??= MoreDigits("millions");
                _millions.Reserve(places - 6);
            }
            EnableInClassList("long", places > 3);
            EnableInClassList("extended", places > 6);
        }

        private DigitGroup MoreDigits(string group)
        {
            var label = new DigitGroup(group);
            Insert(IndexOf(_thousands ?? _whole), label);
            return label;
        }

        private sealed class DigitGroup : Label, IDisposable
        {
            private readonly NumberDrum _drum;

            internal DigitGroup(string group)
            {
                pickingMode = PickingMode.Ignore;
                AddToClassList(group);
                _drum = new NumberDrum(this);
            }

            public void Dispose()
            {
                _drum.Dispose();
            }

            internal void Reserve(int places)
            {
                EnableInClassList("one-place", places == 1);
                EnableInClassList("two-places", places == 2);
                EnableInClassList("three-places", places >= 3);
            }

            internal void Show(string digits, int direction)
            {
                _drum.Show(digits, direction);
            }
        }
    }

    // Both faces start the same turn in the same panel update. A new face, a skipped tick or
    // a change to fast time finishes every outgoing digit together, even across a minute carry.
    internal sealed class MeetingClock
    {
        private FloatingLabel _map;
        private FloatingLabel _space;
        private int _seconds;
        private int _places;
        private bool _fast;
        private double _lastTick;

        internal int Places => _places;

        internal void Publish(TripPrediction trip, FloatingLabel map, bool reset)
        {
            var seconds = trip.MeetingSeconds;
            if (trip.Changed)
            {
                _places = 0;
            }
            if (!reset && !trip.Changed && _map == map && _seconds == seconds && _fast == trip.FastClock)
            {
                return;
            }
            var now = Time.unscaledTimeAsDouble;
            var snap = reset || trip.Changed || _map != map || trip.FastClock ||
                _seconds - seconds != 1 || now - _lastTick < UiMotion.Middle;
            _map = map;
            _fast = trip.FastClock;
            _seconds = seconds;
            _lastTick = now;
            if (seconds > 0)
            {
                Display(snap);
            }
            else
            {
                _space = null;
            }
        }

        internal void Mirror(FloatingLabel label, bool reset)
        {
            if (_space != label || reset)
            {
                _space = label;
                if (label != null && _seconds > 0)
                {
                    Display(true);
                }
            }
        }

        private void Display(bool snap)
        {
            _map.Show(_seconds, LabelNumber.Seconds, ref _places, snap);
            _space?.Show(_seconds, LabelNumber.Seconds, ref _places, snap);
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

        internal static int Reserve(int places, int thousands, string whole)
        {
            if (thousands == 0)
            {
                return Math.Max(places, whole.Length);
            }
            var leading = thousands >= 1000 ? 6 + Group(thousands / 1000).Length : 3 + Group(thousands).Length;
            return Math.Max(places, leading);
        }

        internal static string Leading(int value)
        {
            return value == 0 ? "" : Group(value);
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
