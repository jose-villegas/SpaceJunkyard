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
        private readonly VisualElement _tail;
        private readonly OrbitBead _prefix;
        private readonly OrbitBead _bead;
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
        private Label _word;
        private bool _optional;
        private bool _left;
        // Where a beat grows from.
        private Vector2 _root;

        internal OrbitBead First => _second != LabelSign.None && _prefix.layout.width > 0 ? _prefix : _bead;
        internal LabelSign Second => First == _prefix ? _second : LabelSign.None;

        // What a clock counts to, between its signs and its digits. It gets smaller before it is cut, and one that can be spared goes.
        internal string Word
        {
            set
            {
                if (_word.text != value)
                {
                    _word.text = value;
                    FitWord();
                }
            }
        }

        // In space only, the number needs a piece of clay of its own behind it.
        internal FloatingLabel(VisualElement parent, string id) : this(parent, id, LabelSign.None, true, true)
        {
            _tail = new VisualElement { pickingMode = PickingMode.Ignore };
            _tail.AddToClassList("tail");
            Insert(0, _tail);
            ClayFaces.Dress(_tail);
        }

        internal FloatingLabel(VisualElement parent, string id, LabelSign? sign, bool numbered = false, bool variable = false)
        {
            name = id;
            pickingMode = PickingMode.Ignore;
            usageHints = UsageHints.DynamicTransform;
            AddToClassList("floating-label");
            if (variable)
            {
                _prefix = new OrbitBead(LabelSign.None);
                _prefix.AddToClassList("prefix");
                Add(_prefix);
            }
            if (sign.HasValue)
            {
                _bead = new OrbitBead(sign.Value);
                _bead.EnableInClassList("numbered", numbered);
                Add(_bead);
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
            _millions?.Dispose();
            _thousands?.Dispose();
            _whole?.Dispose();
            _fraction?.Dispose();
            RemoveFromHierarchy();
        }

        internal OrbitBead Nearest(Vector2 at)
        {
            var first = First;
            return first == _bead || at.x < (first.worldBound.center.x + _bead.worldBound.center.x) / 2 ? first : _bead;
        }

        // After the meeting the flame, possibly beside Pe or Ap, points at the ship itself.
        internal void BurnMark(float scale) => _bead.Emphasize(scale);

        internal void Signs(LabelSign first, LabelSign second, bool number)
        {
            if (_first != first || _second != second)
            {
                _first = first;
                _second = second;
                EnableInClassList("paired", second != LabelSign.None);
                if (second != LabelSign.None)
                {
                    _prefix.Show(first);
                }
                _bead.Show(second == LabelSign.None ? first : second);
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
        }

        internal void Follow(in LabelSeat seat, string separator, bool snap)
        {
            var changed = _first != seat.First || _second != seat.Second || _numbered != seat.Number.HasValue;
            if (changed)
            {
                Signs(seat.First, seat.Second, seat.Number.HasValue);
                _tail.style.display = _numbered ? DisplayStyle.Flex : DisplayStyle.None;
                _tail.style.left = seat.TailStart;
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
            if (value == _last && (_tail != null || places == _columns) && !snap && _separator.text == separator)
            {
                return;
            }
            var direction = snap || _last < 0 || UiMotion.Reduced ? 0 : value.CompareTo(_last);
            _last = value;
            EnableInClassList("clock", kind == LabelNumber.Seconds);
            var parts = LabelDigits.Split(value, kind);
            // The seat keeps its widest tail. In space the spare columns follow the number.
            var used = LabelDigits.Reserve(0, parts.Thousands, parts.Whole);
            places = Math.Max(places, used);
            var columns = _tail == null ? places : used;
            if (_columns != columns)
            {
                SizeGroups(columns);
            }
            _millions?.Show(LabelDigits.Leading(parts.Thousands / 1000), direction);
            _thousands?.Show(LabelDigits.Leading(parts.Thousands), direction);
            _whole.Show(parts.Whole, direction);
            _separator.text = separator;
            _fraction.Show(parts.Fraction, direction);
        }

        internal void AddWord(bool optional)
        {
            _optional = optional;
            _word = Part("label-word");
            _word.PlaceInFront(_bead);
            RegisterCallback<GeometryChangedEvent>(FitWord);
            _whole.RegisterCallback<GeometryChangedEvent>(FitWord);
        }

        private void FitWord(GeometryChangedEvent evt)
        {
            FitWord();
        }

        private void FitWord()
        {
            if (panel == null || !(layout.width > 0))
            {
                return;
            }
            var room = contentRect.width;
            foreach (var part in Children())
            {
                var style = part.resolvedStyle;
                if (part != _word && style.display != DisplayStyle.None)
                {
                    room -= part.layout.width + style.marginLeft + style.marginRight;
                }
            }
            var gaps = _word.resolvedStyle.marginLeft + _word.resolvedStyle.marginRight;
            EnableInClassList("wordless", !PanelHead.FitWords(_word, resolvedStyle.fontSize, room - gaps) && _optional);
        }

        // The number stands on the side of its bead that is away from the point, and the digits always read the same way.
        internal void Lean(bool left)
        {
            if (_left == left)
            {
                return;
            }
            _left = left;
            EnableInClassList("leans-left", left);
            if (left)
            {
                _bead.BringToFront();
            }
            else
            {
                _bead.SendToBack();
            }
        }

        // The bead has its middle here, however wide the number is. A beat grows towards the middle of the plot, away from its edges.
        internal void Seat(Vector2 centre, float belowMiddle)
        {
            var bead = _bead.layout;
            style.translate = new Translate(centre.x - bead.center.x, centre.y - bead.center.y);
            _root = new Vector2(bead.center.x, belowMiddle < -1 ? bead.yMin : belowMiddle > 1 ? bead.yMax : bead.center.y);
            style.transformOrigin = new TransformOrigin(_root.x, _root.y);
        }

        // Only the bead beats. Its own size belongs to a press, so all of the label grows and the rest undoes it.
        internal void Beat(float scale)
        {
            var still = scale == 1;
            style.scale = still ? StyleKeyword.Null : new Scale(Vector2.one * scale);
            for (var i = 0; i < childCount; i++)
            {
                var part = this[i];
                if (part != _bead)
                {
                    var at = _root - part.layout.position;
                    part.style.transformOrigin = new TransformOrigin(at.x, at.y);
                    part.style.scale = still ? StyleKeyword.Null : new Scale(Vector2.one / scale);
                }
            }
        }

        internal void Move(Vector2 centre)
        {
            var offset = centre - layout.size * 0.5f;
            style.translate = new Translate(offset.x, offset.y);
        }

        // The caller paints this behind the objects the line might cross. A pin is one long tip as far as that will reach.
        internal void Point(Painter2D pen, Vector2 centre, Vector2 mark, OrbitColors colors, float scale = 1,
            float opacity = 1, bool strong = false, bool pin = false)
        {
            if (_tail == null)
            {
                var size = _bead.layout.size;
                centre.x = LabelSeat.TipOrigin(centre.x, mark.x, size.x, size.y);
                scale = size.y / 21;
            }
            var delta = mark - centre;
            var distance = delta.magnitude;
            if (!(distance > 0 && scale > 0 && opacity > 0))
            {
                return;
            }
            var direction = delta / distance;
            var side = new Vector2(-direction.y, direction.x);
            var reach = (pin ? 44 : 17) * scale;
            var end = centre + direction * Mathf.Min(distance, reach);
            var tint = OrbitColors.Tint(opacity);
            // Painter2D has no blur. Widen the silhouette in three increasingly faint layers.
            for (var layer = 3; layer > 0; layer--)
            {
                var shade = colors.BeadShadow;
                shade.a *= opacity * (4 - layer) / 5f;
                Tip(pen, centre, direction, side, end, scale, shade, layer);
            }
            if (distance > reach)
            {
                // Overlap under the opaque tip so its smoothed edge cannot leave a seam.
                Leader(pen, centre, mark, colors.Rim * tint, (ClayFaces.Colour(_bead) ?? colors.Target) * tint, strong);
            }
            Tip(pen, centre, direction, side, end, scale, colors.BeadTip * tint, 0);
        }

        private static void Leader(Painter2D pen, Vector2 start, Vector2 mark, Color rim, Color face, bool strong)
        {
            for (var pass = 0; pass < 2; pass++)
            {
                pen.lineWidth = (pass == 0 ? 3.4f : 1.5f) + (strong ? 1.5f : 0);
                pen.strokeColor = pass == 0 ? rim : face;
                pen.BeginPath();
                pen.MoveTo(start);
                pen.LineTo(mark);
                pen.Stroke();
            }
        }

        private static void Tip(Painter2D pen, Vector2 centre, Vector2 direction, Vector2 side, Vector2 end,
            float scale, Color color, float spread)
        {
            var foot = side * (8.2f * scale + spread);
            var bend = centre + direction * (11 * scale);
            var curve = side * (3.4f * scale + spread * 1.5f);
            var point = end + direction * spread;
            pen.BeginPath();
            pen.MoveTo(centre + foot);
            TipEdge(pen, centre + foot, bend + curve, point);
            TipEdge(pen, point, bend - curve, centre - foot);
            pen.ClosePath();
            pen.fillColor = color;
            pen.Fill();
        }

        // Painter2D can fill a pair of quadratic curves all the way to (0, 0).
        // Six straight segments keep even a short, steep tip within a tenth of a point.
        private static void TipEdge(Painter2D pen, Vector2 start, Vector2 control, Vector2 end)
        {
            const int segments = 6;
            for (var i = 1; i < segments; i++)
            {
                var t = (float)i / segments;
                var u = 1 - t;
                pen.LineTo(start * (u * u) + control * (2 * u * t) + end * (t * t));
            }
            pen.LineTo(end);
        }

        private Label Part(string kind)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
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

    // At 12 to 14 points these signs need a heavier stroke than the same Lucide signs in a line of text.
    internal sealed class OrbitBead : Label
    {
        private float _inkScale = 1;

        internal LabelSign Sign { get; private set; }

        internal OrbitBead(LabelSign sign)
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList(Shared.Press.Presses.PressClass);
            AddToClassList("bead");
            generateVisualContent += Draw;
            Show(sign);
        }

        internal void Show(LabelSign sign)
        {
            if (Sign == sign)
            {
                return;
            }
            Sign = sign;
            text = sign switch { LabelSign.Pe => "Pe", LabelSign.Ap => "Ap", _ => "" };
            EnableInClassList("symbol", text.Length == 0);
            MarkDirtyRepaint();
        }

        internal void Emphasize(float scale)
        {
            if (_inkScale != scale)
            {
                _inkScale = scale;
                MarkDirtyRepaint();
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            if (Sign is LabelSign.None or LabelSign.Pe or LabelSign.Ap)
            {
                return;
            }
            var pen = context.painter2D;
            var unit = _inkScale * resolvedStyle.fontSize / 24;
            var origin = contentRect.center - Vector2.one * (12 * unit);
            pen.strokeColor = resolvedStyle.color;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            pen.lineWidth = 2.5f * unit;
            pen.BeginPath();
            switch (Sign)
            {
                case LabelSign.Timer:
                    pen.Arc(At(12, 14), 8 * unit, 0, 360);
                    Line(10, 2, 14, 2);
                    Line(12, 14, 15, 11);
                    break;
                case LabelSign.Fuel:
                    Fuel();
                    break;
                case LabelSign.Magnet:
                    Magnet();
                    break;
                case LabelSign.Coins:
                    pen.Arc(At(16, 8), 6 * unit, 0, 360);
                    pen.MoveTo(At(13.74f, 17.74f));
                    pen.Arc(At(8, 16), 6 * unit, 17, 253);
                    Line(15, 6, 16, 6);
                    pen.LineTo(At(16, 10));
                    Line(6, 15, 7, 14.5f);
                    pen.LineTo(At(9, 18));
                    break;
                case LabelSign.Flame:
                    pen.MoveTo(At(8, 2));
                    pen.BezierCurveTo(At(17, 7), At(21, 12), At(19, 17));
                    pen.BezierCurveTo(At(16, 26), At(1, 21), At(6, 11));
                    pen.LineTo(At(9, 14));
                    pen.QuadraticCurveTo(At(12, 10), At(8, 2));
                    pen.ClosePath();
                    break;
            }
            pen.Stroke();

            Vector2 At(float x, float y) => origin + new Vector2(x, y) * unit;

            void Line(float x, float y, float toX, float toY)
            {
                pen.MoveTo(At(x, y));
                pen.LineTo(At(toX, toY));
            }

            void Fuel()
            {
                Line(2, 21, 15, 21);
                Line(3, 9, 14, 9);
                Line(3, 21, 3, 5);
                pen.QuadraticCurveTo(At(3, 3), At(5, 3));
                pen.LineTo(At(12, 3));
                pen.QuadraticCurveTo(At(14, 3), At(14, 5));
                pen.LineTo(At(14, 21));
                Line(14, 13, 16, 13);
                pen.QuadraticCurveTo(At(18, 13), At(18, 15));
                pen.LineTo(At(18, 17));
                pen.BezierCurveTo(At(18, 19.7f), At(22, 19.7f), At(22, 17));
                pen.LineTo(At(22, 10));
                pen.QuadraticCurveTo(At(22, 9), At(21.4f, 8.6f));
                pen.LineTo(At(18, 5));
            }

            void Magnet()
            {
                Line(5, 8, 9, 12);
                Line(12, 15, 16, 19);
                Line(2, 11, 8.7f, 4.3f);
                pen.BezierCurveTo(At(11.7f, 1.3f), At(16.7f, 1.3f), At(19.7f, 4.3f));
                pen.BezierCurveTo(At(22.7f, 7.3f), At(22.7f, 12.3f), At(19.7f, 15.3f));
                pen.LineTo(At(13, 22));
                pen.LineTo(At(9, 18));
                pen.LineTo(At(15.5f, 11.5f));
                pen.BezierCurveTo(At(17.5f, 9.5f), At(14.5f, 6.5f), At(12.5f, 8.5f));
                pen.LineTo(At(6, 15));
                pen.ClosePath();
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
