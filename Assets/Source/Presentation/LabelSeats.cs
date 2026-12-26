using System;
using System.Numerics;

namespace SpaceJunkyard.Presentation
{
    internal enum LabelSign
    {
        None, Magnet, Fuel, Coins, Pe, Ap, Flame, Timer
    }

    internal struct LabelCandidate
    {
        internal int Key;
        internal int Rank;
        internal Vector3 Point;
        internal Vector2 Outward;
        internal float Radius;
        internal bool MayPoint;
        internal LabelSign Sign;
        // Seconds or tenths, so the caller need not format text to find it a place.
        internal int? Number;
    }

    internal struct LabelSeat
    {
        internal int Key;
        internal LabelSign First;
        internal LabelSign Second;
        internal int? Number;
        internal Vector2 Mark;
        internal float Radius;
        internal float Scale;
        internal LabelBox Box;

        internal static float BeadWidth(LabelSign sign)
        {
            return sign == LabelSign.Pe || sign == LabelSign.Ap ? 26 : 21;
        }

        internal readonly Vector2 Size()
        {
            var width = BeadWidth(First);
            if (Second != LabelSign.None)
            {
                width += 1 + BeadWidth(Second);
            }
            if (Number.HasValue)
            {
                var sign = Second == LabelSign.None ? First : Second;
                var time = sign == LabelSign.Timer || sign == LabelSign.Flame;
                var whole = Number.Value / (time ? 60 : 10);
                // Fixed cells: 8 per digit, 4 for the separator, 12 for the ends of the tail.
                width += 16 + 8 * (time ? 3 : 2);
                for (; whole >= 10; whole /= 10)
                {
                    width += 8;
                }
            }
            return new Vector2(width, 21) * Scale;
        }
    }

    // The caller supplies stable keys and calls Reset on a change of subject. Lower ranks go first.
    internal sealed class LabelSeats
    {
        private struct Mark
        {
            internal LabelCandidate Candidate;
            internal LabelSeat Seat;
            internal bool Visible;
            internal bool Joined;
        }

        private struct Hold
        {
            internal int Key;
            internal int Side;
            internal double Since;
            internal Vector2 Offset;
            internal Vector2? From;
        }

        private const float Gap = 6;
        private static readonly Vector2[] Sides =
        {
            new(1, 0), new(-1, 0), new(0, -1), new(0, 1),
            new(1, -1), new(-1, -1), new(1, 1), new(-1, 1)
        };
        private static readonly float[] Steps = { 0, 15, 34, 56 };
        private readonly Mark[] _marks;
        private readonly LabelSeat[] _seats;
        private Hold[] _last;
        private Hold[] _next;
        private int _count;
        private int _previous;
        private int _total;

        internal LabelPointer? Pointer { get; private set; }

        internal LabelSeats(int capacity)
        {
            _marks = new Mark[capacity];
            _seats = new LabelSeat[capacity];
            _last = new Hold[capacity];
            _next = new Hold[capacity];
        }

        internal void Reset()
        {
            _count = 0;
            Pointer = null;
        }

        internal ReadOnlySpan<LabelSeat> Place(LabelView view, ReadOnlySpan<LabelCandidate> candidates,
            int limit, double now)
        {
            (_last, _next) = (_next, _last);
            _previous = _count;
            Reset();
            Sort(candidates);
            Project(view);
            Join();
            for (var i = 0; i < _total && _count < limit; i++)
            {
                ref var mark = ref _marks[i];
                if (mark.Visible && !mark.Joined && Choose(view, ref mark.Seat, mark.Candidate.Outward, now))
                {
                    _seats[_count++] = mark.Seat;
                }
            }
            return _seats.AsSpan(0, _count);
        }

        private void Sort(ReadOnlySpan<LabelCandidate> candidates)
        {
            _total = 0;
            foreach (var candidate in candidates)
            {
                var index = _total++;
                while (index > 0 && _marks[index - 1].Candidate.Rank > candidate.Rank)
                {
                    _marks[index] = _marks[index - 1];
                    index--;
                }
                _marks[index] = new Mark { Candidate = candidate };
            }
        }

        private void Project(LabelView view)
        {
            var claimed = false;
            for (var i = 0; i < _total; i++)
            {
                ref var mark = ref _marks[i];
                var item = mark.Candidate;
                var mayPoint = item.MayPoint && !claimed;
                claimed |= item.MayPoint;
                mark.Visible = view.Visible(item.Point, out var point, out var blocker);
                var seat = new LabelSeat
                {
                    Key = item.Key, Mark = point, Radius = item.Radius, First = item.Sign, Number = item.Number
                };
                if (mark.Visible)
                {
                    seat.Scale = view.Scale(item.Point.Z);
                }
                else if (mayPoint)
                {
                    Pointer = view.Pointer(item.Point, point, blocker);
                    if (Pointer.HasValue)
                    {
                        mark.Visible = true;
                        seat.Mark = Pointer.Value.Point;
                        seat.Radius = LabelPointer.Radius;
                        seat.Scale = 1;
                    }
                }
                mark.Seat = seat;
            }
        }

        private void Join()
        {
            var clock = -1;
            var target = -1;
            for (var i = 0; i < _total; i++)
            {
                ref var mark = ref _marks[i];
                if (mark.Candidate.Sign == LabelSign.Timer)
                {
                    clock = i;
                }
                if (mark.Visible && mark.Candidate.MayPoint && target < 0)
                {
                    target = i;
                }
            }
            if (clock >= 0)
            {
                JoinClock(ref _marks[clock], target);
            }
            for (var i = 0; i < _total; i++)
            {
                ref var mark = ref _marks[i];
                if (mark.Visible && mark.Seat.First == LabelSign.Flame)
                {
                    JoinLetters(ref mark);
                }
            }
        }

        private void JoinClock(ref Mark meeting, int target)
        {
            if (target >= 0 && (!meeting.Visible || InsideCorners(meeting.Seat, _marks[target].Seat)))
            {
                ref var seat = ref _marks[target].Seat;
                seat.Second = LabelSign.Timer;
                seat.Number = meeting.Seat.Number;
                meeting.Joined = true;
            }
            if (meeting.Visible)
            {
                JoinLetters(ref meeting);
            }
        }

        private bool InsideCorners(LabelSeat meeting, LabelSeat target)
        {
            var offset = Vector2.Abs(meeting.Mark - target.Mark);
            return !Pointer.HasValue && Math.Max(offset.X, offset.Y) <= target.Radius;
        }

        private void JoinLetters(ref Mark timed)
        {
            for (var i = 0; i < _total; i++)
            {
                ref var mark = ref _marks[i];
                var sign = mark.Candidate.Sign;
                if (!mark.Visible || mark.Joined || (sign != LabelSign.Pe && sign != LabelSign.Ap) ||
                    Vector2.DistanceSquared(mark.Seat.Mark, timed.Seat.Mark) >= 100)
                {
                    continue;
                }
                mark.Joined = true;
                if (!timed.Joined)
                {
                    timed.Seat.Second = timed.Seat.First;
                    timed.Seat.First = sign;
                }
                return;
            }
        }

        private bool Choose(LabelView view, ref LabelSeat seat, Vector2 outward, double now)
        {
            if (outward.LengthSquared() > 0)
            {
                outward = Vector2.Normalize(outward);
            }
            var hold = Previous(seat.Key);
            var size = seat.Size();
            var best = -1;
            var score = float.PositiveInfinity;
            foreach (var extra in Steps)
            {
                var reach = size / 2 + new Vector2(seat.Radius + Gap + 1 + extra);
                for (var side = 0; side < Sides.Length; side++)
                {
                    var box = Clamp(view.Sky, seat.Mark + Sides[side] * reach, size);
                    var cost = Cost(box.Center - seat.Mark, outward, side, hold, now) + extra * 0.4f;
                    if (cost < score && Free(view, box))
                    {
                        best = side;
                        score = cost;
                        seat.Box = box;
                    }
                }
            }
            if (best < 0)
            {
                return false;
            }
            Follow(view, ref seat, best, hold, now);
            return true;
        }

        private static LabelBox Clamp(LabelBox sky, Vector2 point, Vector2 size)
        {
            var reach = sky.Half - size / 2;
            return new LabelBox(Vector2.Clamp(point, sky.Center - reach, sky.Center + reach), size);
        }

        private static float Cost(Vector2 offset, Vector2 outward, int side, Hold hold, double now)
        {
            var keep = hold.Side == side ? now - hold.Since < 1 ? 1000 : 44 : 0;
            return offset.Length() - 0.7f * Vector2.Dot(offset, outward) - keep;
        }

        private Hold Previous(int key)
        {
            for (var i = 0; i < _previous; i++)
            {
                if (_last[i].Key == key)
                {
                    return _last[i];
                }
            }
            return new Hold { Key = key, Side = -1 };
        }

        private void Follow(LabelView view, ref LabelSeat seat, int side, Hold hold, double now)
        {
            if (hold.Side != side)
            {
                hold.From = hold.Side < 0 ? null : hold.Offset;
                hold.Side = side;
                hold.Since = now;
            }
            var t = (float)((now - hold.Since) / UiMotion.Middle);
            if (UiMotion.Reduced || t >= 1)
            {
                hold.From = null;
            }
            if (hold.From.HasValue)
            {
                var from = seat.Mark + hold.From.Value;
                var at = Vector2.Lerp(from, seat.Box.Center, t * t * (3 - 2 * t));
                var glide = new LabelBox(at, seat.Box.Half * 2);
                if (Free(view, glide))
                {
                    seat.Box = glide;
                }
                else
                {
                    hold.From = null;
                }
            }
            hold.Offset = seat.Box.Center - seat.Mark;
            _next[_count] = hold;
        }

        private bool Free(LabelView view, LabelBox box)
        {
            if (!view.Clear(box, Gap))
            {
                return false;
            }
            for (var i = 0; i < _count; i++)
            {
                if (box.Overlaps(_seats[i].Box, Gap))
                {
                    return false;
                }
            }
            for (var i = 0; i < _total; i++)
            {
                ref var mark = ref _marks[i];
                var delta = Vector2.Max(Vector2.Zero, Vector2.Abs(box.Center - mark.Seat.Mark) - box.Half);
                var space = mark.Seat.Radius + Gap;
                if (mark.Visible && delta.LengthSquared() < space * space)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
