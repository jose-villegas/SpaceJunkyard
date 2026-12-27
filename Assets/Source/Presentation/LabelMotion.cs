using System;
using System.Numerics;

namespace SpaceJunkyard.Presentation
{
    // Both marks come back into the light in real time, even while the trip is paused.
    internal struct MarkReveal
    {
        internal const float Pale = 0.4f;
        private double? _since;
        private float _from;

        internal bool Behind { get; private set; }
        internal float Full { get; private set; }
        internal bool Moving => _since.HasValue && Full != (Behind ? 0 : 1);
        internal float Strength => Pale + (1 - Pale) * Full;

        internal void Show(bool behind, double now)
        {
            var to = behind ? 0 : 1;
            if (!_since.HasValue || UiMotion.Reduced)
            {
                Full = to;
                _since = now;
            }
            if (Behind != behind)
            {
                Behind = behind;
                _from = Full;
                _since = now;
            }
            if (Moving)
            {
                var t = (float)((now - _since.Value) / UiMotion.Middle);
                Full = t >= 1 ? to : _from + (to - _from) * LabelMotion.Ease(t);
            }
        }
    }

    internal struct LabelHold
    {
        internal int Key;
        internal int Side;
        internal double Since;
        internal Vector2 Offset;
        internal Vector2? From;

        internal void Start(int side, double now)
        {
            From = Side < 0 || UiMotion.Reduced ? null : Offset;
            Side = side;
            Since = now;
        }
    }

    // The target follows its first bead even when a clock joins it or leaves.
    internal sealed class LabelMotion
    {
        private const float StepLimit = 24;
        private const double FadeOut = UiMotion.Middle / 2;
        private const double FadePause = 0.5;
        // Offsets in one octant around the bead. Try nearby places only if its path is cut off.
        private static readonly Vector2[] Detours = { new(4, 0), new(4, 4), new(14, 0), new(14, 14), new(22, 0), new(22, 4), new(21, 11) };
        private readonly LabelSeats _seats;
        private LabelHold _hold;
        private double _lastMove;
        private Vector2? _leaving;
        private double _returnAt;

        internal int Side => _hold.Side;
        internal bool Leaving => _leaving.HasValue;
        internal float Opacity { get; private set; }

        internal LabelMotion(LabelSeats seats)
        {
            _seats = seats;
            Reset();
        }

        internal static float Ease(float t) => t * t * (3 - 2 * t);

        internal void Reset()
        {
            _hold = new LabelHold { Side = -1 };
            _leaving = null;
            _returnAt = double.NegativeInfinity;
            Opacity = 1;
        }

        internal LabelBox Aside(LabelView view, LabelSeat seat)
        {
            return Slide(view, seat, seat.Box.Center, seat.Box.Center + _hold.Offset);
        }

        internal bool Move(LabelView view, ref LabelSeat seat, int side, double now)
        {
            var origin = seat.Mark + seat.BeadOffset(seat.Box.Half);
            var last = origin + _hold.Offset;
            if (Side != side || !_hold.From.HasValue && Vector2.DistanceSquared(last, seat.Box.Center) > 100)
            {
                _hold.Start(side, now);
            }
            var returning = Opacity < 1;
            Opacity = Math.Clamp((float)((now - _returnAt) / UiMotion.Short), 0, 1);
            if (Leaving)
            {
                Fade(view, ref seat, now);
            }
            else if (_hold.From is Vector2 offset && !UiMotion.Reduced)
            {
                Advance(view, ref seat, now, origin + offset, last, returning);
            }
            else
            {
                _hold.From = null;
            }
            _hold.Offset = seat.Box.Center - origin;
            _lastMove = now;
            return _hold.From.HasValue || Leaving || Opacity < 1;
        }

        private void Advance(LabelView view, ref LabelSeat seat, double now, Vector2 from, Vector2 last, bool returning)
        {
            var t = Math.Min(1, (float)((now - _hold.Since) / UiMotion.Middle));
            var aim = RoundTarget(seat, from, Ease(t));
            // A long frame can legitimately span most of the turn.
            var step = Math.Max(StepLimit, (float)(now - _lastMove) * 150 / UiMotion.Middle);
            var next = new LabelBox(aim, seat.Box.Half * 2);
            var blocked = Vector2.DistanceSquared(aim, last) > step * step || !_seats.CanGlide(view, seat, next);
            if (blocked)
            {
                next = Slide(view, seat, last, seat.Box.Center);
            }
            if (next.Center == seat.Box.Center || t >= 1 && Vector2.DistanceSquared(last, seat.Box.Center) <= StepLimit * StepLimit)
            {
                _hold.From = null;
                return;
            }
            if (blocked && !_seats.CanGlide(view, seat, next))
            {
                Displaced(last, seat.Box.Center, now, returning);
                return;
            }
            if (blocked && ShouldFade(seat, next, now))
            {
                _returnAt = now + FadeOut;
                _leaving = next.Center - seat.BeadOffset(seat.Box.Half);
                Fade(view, ref seat, now);
                return;
            }
            seat.Box = next;
        }

        private void Displaced(Vector2 last, Vector2 destination, double now, bool returning)
        {
            // No legal step remains. Waiting here would jump the bead when the clock joins at an edge.
            _hold.From = null;
            if (Vector2.DistanceSquared(last, destination) > StepLimit * StepLimit)
            {
                if (!returning)
                {
                    _returnAt = now;
                }
                Opacity = 0;
            }
        }

        private bool ShouldFade(LabelSeat seat, LabelBox next, double now)
        {
            var gap = Vector2.DistanceSquared(next.Center, seat.Box.Center);
            if (gap <= StepLimit * StepLimit || now - _returnAt - UiMotion.Short < FadePause)
            {
                return false;
            }
            var origin = seat.Mark + seat.BeadOffset(seat.Box.Half);
            var distance = Vector2.Distance(next.Center, origin);
            var far = distance > 60 && distance > Vector2.Distance(seat.Box.Center, origin) + StepLimit;
            return far || now - _hold.Since > UiMotion.Long;
        }

        private void Fade(LabelView view, ref LabelSeat seat, double now)
        {
            // Hold the old picture still while it leaves. Use the live free seat at the invisible frame.
            _hold.From = null;
            var old = new LabelBox(_leaving.Value + seat.BeadOffset(seat.Box.Half), seat.Box.Half * 2);
            var progress = (float)(1 - (_returnAt - now) / FadeOut);
            if (progress < 1 && _seats.CanGlide(view, seat, old))
            {
                seat.Box = old;
                Opacity = 1 - Ease(progress);
                return;
            }
            _leaving = null;
            _returnAt = Math.Min(_returnAt, now);
            Opacity = now - _returnAt >= UiMotion.Short ? 1 : 0;
        }

        // Sweep around the rectangle a label must leave clear for the target, including when coming from below.
        private static Vector2 RoundTarget(LabelSeat seat, Vector2 from, float t)
        {
            if (t <= 0 || t >= 1)
            {
                return t <= 0 ? from : seat.Box.Center;
            }
            var reach = seat.Box.Half + new Vector2(seat.Radius + LabelSeats.Gap + 1);
            var start = (from - seat.Mark) / reach;
            var end = (seat.Box.Center - seat.Mark) / reach;
            var angle = MathF.Atan2(start.Y, start.X);
            var sweep = MathF.Atan2(start.X * end.Y - start.Y * end.X, Vector2.Dot(start, end));
            var turn = angle + sweep * t;
            var way = new Vector2(MathF.Cos(turn), MathF.Sin(turn));
            return seat.Mark + reach * way * ((Extent(start) * (1 - t) + Extent(end) * t) / Extent(way));

            static float Extent(Vector2 v) => Math.Max(Math.Abs(v.X), Math.Abs(v.Y));
        }

        private LabelBox Slide(LabelView view, LabelSeat seat, Vector2 last, Vector2 aim)
        {
            var size = seat.Box.Half * 2;
            var best = new LabelBox(last, size);
            var distance = _seats.CanGlide(view, seat, best) ? Vector2.DistanceSquared(aim, last) : float.PositiveInfinity;
            foreach (var direction in LabelBox.Around.Slice(4))
            {
                foreach (var step in Detours)
                {
                    Consider(view, direction * step);
                    Consider(view, direction * new Vector2(step.Y, step.X));
                }
            }
            return best;

            void Consider(LabelView screen, Vector2 by)
            {
                var box = LabelSeats.Clamp(screen.Sky, last + by, size);
                var cost = Vector2.DistanceSquared(aim, box.Center);
                // A joining clock can push the whole box back from the edge by more than the step.
                if (cost < distance && Vector2.DistanceSquared(last, box.Center) <= StepLimit * StepLimit &&
                    _seats.CanGlide(screen, seat, box))
                {
                    distance = cost;
                    best = box;
                }
            }
        }
    }
}
