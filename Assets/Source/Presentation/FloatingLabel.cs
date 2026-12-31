using System;
using System.Globalization;
using Shared.Odometer;
using SpaceJunkyard.Presentation.Labels;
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
        private const float TailEnd = 100;
        private const float TailMiddle = 50;
        private const float FlightHeight = 21;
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
        private bool _tailDirty = true;
        private bool _pin;
        private float _fold = 1;
        private OrbitBead _foldBead;
        private bool _foldLeft;
        // Where a beat grows from.
        private Vector2 _root;
        private Vector2 _mapPosition;
        private Vector2 _mapBead;

        internal OrbitBead First => _second != LabelSign.None ? _prefix : _bead;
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
            return first == _bead || Mathf.Abs(at.x - first.worldBound.center.x) < Mathf.Abs(at.x - _bead.worldBound.center.x)
                ? first : _bead;
        }

        // After the meeting the flame stands for the ship itself. Beside Pe or Ap its line ends at their dot.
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

        internal void Follow(in LabelSeat seat, string separator, bool snap, float presence = 1)
        {
            var changed = _first != seat.First || _second != seat.Second || _numbered != seat.Number.HasValue;
            if (changed)
            {
                Signs(seat.First, seat.Second, seat.Number.HasValue);
                _tail.style.display = _numbered ? DisplayStyle.Flex : DisplayStyle.None;
                _tailDirty = true;
            }
            if (seat.Number is int value && !seat.IsClock)
            {
                var places = seat.Places;
                Show(value, seat.Kind, ref places, snap || changed, separator);
            }
            _pin = seat.Pin;
            Arrange(seat);
            FoldTail(seat.Fold);
            PlaceInSpace(seat, presence);
        }

        internal void PlaceInSpace(in LabelSeat seat, float presence)
        {
            var box = seat.Box;
            var width = Mathf.Round(box.Half.X * 2 / seat.Scale);
            var place = parent.style;
            if (place.width.value.value != width)
            {
                place.width = width;
            }
            const float Middle = FlightHeight / 2;
            var bead = seat.Bead;
            var root = width / 2 + (bead.X - box.Center.X) / seat.Scale;
            var scale = seat.Scale * LabelPresence.Size(presence, UiMotion.Reduced);
            place.translate = new Translate(bead.X - root, bead.Y - Middle);
            place.transformOrigin = new TransformOrigin(root, Middle);
            place.scale = new Scale(Vector2.one * scale);
            place.opacity = seat.Opacity * presence;
        }

        internal void PresentOnMap(float presence, float opacity, float beat)
        {
            style.visibility = presence > 0 ? Visibility.Visible : Visibility.Hidden;
            style.opacity = presence * opacity;
            var size = LabelPresence.Size(presence, UiMotion.Reduced);
            var offset = _mapPosition + (1 - size) * (_mapBead - _root);
            style.translate = new Translate(offset.x, offset.y);
            Beat(beat, size);
        }

        private void Arrange(in LabelSeat seat)
        {
            if (_left == seat.Left && !_tailDirty)
            {
                return;
            }
            _tailDirty = false;
            _left = seat.Left;
            EnableInClassList("leans-left", _left);
            if (_left)
            {
                _bead.BringToFront();
                _prefix.BringToFront();
            }
            else
            {
                _bead.PlaceInFront(_tail);
                _prefix.PlaceInFront(_tail);
            }
            _tail.style.left = _left ? 0 : seat.TailStart;
            _tail.style.right = _left ? seat.TailStart : 0;
        }

        internal void FoldTail(float share)
        {
            var fixedBead = _pin ? _bead : First;
            if (share == _fold && fixedBead == _foldBead && _foldLeft == _left)
            {
                return;
            }
            _fold = share;
            _foldBead = fixedBead;
            _foldLeft = _left;
            // The map's bead still takes its visibility from the round-orbit stylesheet.
            fixedBead.style.opacity = _tail == null ? StyleKeyword.Null : new StyleFloat(1);
            for (var i = 0; i < childCount; i++)
            {
                var part = this[i];
                if (part != fixedBead)
                {
                    part.style.opacity = share;
                }
                if (part == _tail)
                {
                    part.style.transformOrigin = new TransformOrigin(Length.Percent(_left ? TailEnd : 0), Length.Percent(TailMiddle));
                    part.style.scale = new Scale(new Vector2(share, 1));
                }
            }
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
            _mapPosition = centre - bead.center;
            _mapBead = bead.center;
            _root = new Vector2(bead.center.x, belowMiddle < -1 ? bead.yMin : belowMiddle > 1 ? bead.yMax : bead.center.y);
            style.transformOrigin = new TransformOrigin(_root.x, _root.y);
        }

        // Only the bead beats. Its own size belongs to a press, so all of the label grows and the rest undoes it.
        private void Beat(float scale, float size)
        {
            var still = scale == 1;
            style.scale = new Scale(Vector2.one * (scale * size));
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
            _mapBead = layout.size * 0.5f;
            _root = _mapBead;
            _mapPosition = centre - _mapBead;
            style.transformOrigin = new TransformOrigin(_root.x, _root.y);
        }

        // The caller paints this behind the objects the line might cross. A pin is one long tip as far as that will reach.
        internal void Point(Painter2D pen, Vector2 centre, Vector2 mark, OrbitColors colors, float scale = 1,
            float opacity = 1, bool strong = false, bool pin = false, float inkSize = 1, bool dot = true)
        {
            if (_tail == null)
            {
                var size = _bead.layout.size;
                scale *= size.y / FlightHeight;
            }
            LabelPointerInk.Draw(pen, centre, mark, colors, ClayFaces.Colour(_bead) ?? colors.Target, scale, opacity, strong, pin, inkSize, dot);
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
