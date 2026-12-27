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
        internal int Places;
    }

    internal struct LabelSeat
    {
        internal int Key;
        internal LabelSign First;
        internal LabelSign Second;
        internal int? Number;
        internal int Places;
        internal Vector2 Mark;
        internal float Radius;
        internal float Scale;
        internal LabelBox Box;

        internal readonly bool IsClock => First == LabelSign.Timer || Second == LabelSign.Timer;
        internal readonly float TailStart => Second == LabelSign.None
            ? BeadWidth(First) / 2
            : BeadWidth(First) + 1 + BeadWidth(Second) / 2;

        internal readonly Vector2 Bead
        {
            get
            {
                var first = Box.Center - BeadOffset(Box.Half);
                first.X = TipOrigin(first.X, Mark.X, BeadWidth(First) * Scale, 21 * Scale);
                if (Second == LabelSign.None)
                {
                    return first;
                }
                var last = TipOrigin(Box.Center.X - Box.Half.X + TailStart * Scale, Mark.X, BeadWidth(Second) * Scale, 21 * Scale);
                return Mark.X > (first.X + last) / 2 ? new Vector2(last, first.Y) : first;
            }
        }

        // On a long bead, point from the nearer round end or straight out of the middle.
        internal static float TipOrigin(float center, float mark, float width, float height)
        {
            var reach = Math.Max(0, (width - height) / 2);
            return Math.Clamp(mark, center - reach, center + reach);
        }

        internal readonly Vector2 BeadOffset(Vector2 half)
        {
            return new Vector2(half.X - BeadWidth(First) * Scale / 2, 0);
        }

        internal readonly Vector2 LeaderEnd(bool corners)
        {
            var delta = Bead - Mark;
            // A diagonal hits a square farther out than it would hit a ring. Allow for both strokes.
            var distance = corners ? Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)) : delta.Length();
            var stop = corners ? Radius + 4 : Radius;
            return distance <= stop ? Bead : Mark + delta * (stop / distance);
        }

        internal readonly LabelNumber Kind
        {
            get
            {
                var sign = Second == LabelSign.None ? First : Second;
                return sign == LabelSign.Timer || sign == LabelSign.Flame ? LabelNumber.Seconds : LabelNumber.Tenths;
            }
        }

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
                // Gap, separator and end padding stay fixed through a carry.
                width += 4 + 3 + 7 + 8 * (Places + (Kind == LabelNumber.Seconds ? 2 : 1));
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

            internal void Start(int side, double now)
            {
                From = Side < 0 || UiMotion.Reduced ? null : Offset;
                Side = side;
                Since = now;
            }
        }

        private const float Gap = 6;
        private const double HoldTime = 1;
        private const float StepLimit = 24;
        private const double FadeOut = UiMotion.Middle / 2;
        private const double FadePause = 0.5;
        private static readonly float[] Steps = { 0, 15, 34, 56, 84, 112, 144 };
        // Offsets in one octant around the bead. Try nearby places only if its path is cut off.
        private static readonly Vector2[] Detours = { new(4, 0), new(4, 4), new(14, 0), new(14, 14), new(22, 0), new(22, 4), new(21, 11) };
        private readonly Mark[] _marks;
        private readonly LabelSeat[] _seats;
        private Hold[] _last;
        private Hold[] _next;
        private int _count;
        private int _previous;
        private int _total;
        private Hold _target = new() { Side = -1 };
        private double _lastMove;
        private Vector2? _leaving;
        private double _returnAt = double.NegativeInfinity;
        private (Vector2 Here, Vector2 There)? _directions;

        internal LabelPointer? Pointer { get; private set; }
        internal bool Gliding { get; private set; }
        internal float TargetOpacity { get; private set; } = 1;
        internal double RecheckAt { get; private set; } = double.PositiveInfinity;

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
            ResetTarget();
            Pointer = null;
            Gliding = false;
        }

        internal ReadOnlySpan<LabelSeat> Place(LabelView view, ReadOnlySpan<LabelCandidate> candidates,
            int limit, double now, (Vector2 Here, Vector2 There)? directions = null)
        {
            (_last, _next) = (_next, _last);
            _previous = _count;
            _count = 0;
            Pointer = null;
            Gliding = false;
            Sort(candidates);
            Project(view);
            Join();
            for (var i = 0; i < _total && _count < limit; i++)
            {
                ref var mark = ref _marks[i];
                if (mark.Visible && !mark.Joined && Choose(view, ref mark, now))
                {
                    _seats[_count++] = mark.Seat;
                }
            }
            // Reserve the radial places first so moving the target never costs another sign its place.
            if (_count > 0 && _marks[0].Candidate.MayPoint && _seats[0].Key == _marks[0].Candidate.Key && !Pointer.HasValue)
            {
                _directions = directions;
                PlaceTarget(view, now);
            }
            else
            {
                ResetTarget();
            }
            return _seats.AsSpan(0, _count);
        }

        private void ResetTarget()
        {
            _target = new Hold { Side = -1 };
            _leaving = null;
            _returnAt = double.NegativeInfinity;
            TargetOpacity = 1;
            RecheckAt = double.PositiveInfinity;
        }

        private void PlaceTarget(LabelView view, double now)
        {
            ref var seat = ref _seats[0];
            var up = LabelBox.Around.Length;
            var side = _target.Side;
            var above = TargetBox(view, seat, up);
            if (!above.HasValue)
            {
                RecheckAt = double.PositiveInfinity;
            }
            else if (side >= 0 && side != up)
            {
                RecheckAt = Math.Min(RecheckAt, now + HoldTime);
            }
            if (above.HasValue && (side < 0 || side == up || now >= RecheckAt))
            {
                seat.Box = above.Value;
                side = up;
                RecheckAt = double.PositiveInfinity;
            }
            else if (side >= 0 && side != up && !_leaving.HasValue && TargetBox(view, seat, side, 15) is LabelBox kept)
            {
                seat.Box = kept;
            }
            else
            {
                side = NearestSide(view, ref seat);
            }
            MoveTarget(view, ref seat, side, now);
        }

        private int NearestSide(LabelView view, ref LabelSeat seat)
        {
            // A radial seat can itself be above, or become so when a clamped label clears an edge.
            // Keep it as a last resort, but never let it end the hold.
            var side = _next[0].Side;
            var nearest = side == LabelBox.Around.Length || Above(seat, seat.Box) || CoversDirection(seat.Box)
                ? float.PositiveInfinity : SideCost(view, seat);
            for (var i = 0; i < LabelBox.Around.Length; i++)
            {
                if (LabelBox.Around[i] == -Vector2.UnitY || TargetBox(view, seat, i) is not LabelBox box)
                {
                    continue;
                }
                var test = seat;
                test.Box = box;
                var distance = SideCost(view, test);
                if (distance + 1 < nearest)
                {
                    nearest = distance;
                    side = i;
                    seat = test;
                }
            }
            if (Above(seat, seat.Box) && !double.IsPositiveInfinity(RecheckAt))
            {
                // In a narrow strip between panels there may be room only a little to one side.
                seat.Box = Slide(view, seat, seat.Box.Center, seat.Box.Center + _target.Offset);
            }
            return side == LabelBox.Around.Length ? LabelBox.Around.IndexOf(-Vector2.UnitY) : side;
        }

        private float SideCost(LabelView view, LabelSeat seat)
        {
            var cost = Vector2.DistanceSquared(seat.Bead, seat.Mark);
            if (!_leaving.HasValue)
            {
                return cost;
            }
            // Leave room to turn before the edge closes the gap.
            var room = view.Sky.Half - seat.Box.Half - Vector2.Abs(seat.Box.Center - view.Sky.Center);
            return cost + Vector2.Max(Vector2.Zero, new Vector2(2 * StepLimit) - room).LengthSquared();
        }

        private static bool Above(LabelSeat seat, LabelBox box)
        {
            var offset = box.Center - seat.BeadOffset(box.Half) - seat.Mark;
            return offset.Y < 0 && Math.Abs(offset.X) < 1;
        }

        private LabelBox? TargetBox(LabelView view, LabelSeat seat, int side, float extraLimit = 34)
        {
            var half = seat.Box.Half;
            var up = side == LabelBox.Around.Length;
            foreach (var extra in Steps)
            {
                if (extra > extraLimit)
                {
                    break;
                }
                var offset = Offset(side, half + new Vector2(seat.Radius + Gap + 1 + extra), seat.BeadOffset(half));
                var box = up ? new LabelBox(seat.Mark + offset, half * 2) :
                    Clamp(view.Sky, seat.Mark + offset, half * 2);
                if ((up || !Above(seat, box)) && Free(view, box, true))
                {
                    return box;
                }
            }
            return null;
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
                if (item.Number is int value)
                {
                    var parts = LabelDigits.Split(value, seat.Kind);
                    seat.Places = LabelDigits.Reserve(item.Places, parts.Thousands, parts.Whole);
                }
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
                seat.Places = meeting.Seat.Places;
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

        private bool Choose(LabelView view, ref Mark mark, double now)
        {
            ref var seat = ref mark.Seat;
            var outward = mark.Candidate.Outward;
            var essential = mark.Candidate.MayPoint || mark.Candidate.Sign == LabelSign.Timer;
            if (outward.LengthSquared() > 0)
            {
                outward = Vector2.Normalize(outward);
            }
            var hold = Previous(seat.Key);
            var size = seat.Size();
            var bead = seat.BeadOffset(size / 2);
            var sides = LabelBox.Around;
            var best = -1;
            var score = float.PositiveInfinity;
            foreach (var extra in Steps)
            {
                // Only reach around a wide panel if the target or its clock would otherwise disappear.
                if (best >= 0 || extra > 56 && !essential)
                {
                    break;
                }
                var reach = size / 2 + new Vector2(seat.Radius + Gap + 1 + extra);
                for (var side = 0; side < sides.Length + 2; side++)
                {
                    var offset = Offset(side, reach, bead);
                    var box = Clamp(view.Sky, seat.Mark + offset, size);
                    var cost = Cost(box.Center - bead - seat.Mark, outward, side, hold, now);
                    if (cost < score && Free(view, box))
                    {
                        best = side;
                        score = cost;
                        seat.Box = box;
                    }
                }
            }
            if (best < 0 && essential)
            {
                best = BesidePanel(view, ref seat, size);
            }
            if (best < 0)
            {
                return false;
            }
            Follow(view, ref seat, best, ref hold, now);
            _next[_count] = hold;
            // A panel can cut the line even when the dot just clears its edge. Keep shared clocks.
            return mark.Candidate.Sign is not (LabelSign.Pe or LabelSign.Ap) || view.CanPointTo(seat);
        }

        private static Vector2 Offset(int side, Vector2 reach, Vector2 bead)
        {
            // Above and below, try aligning either the whole label or just its first bead.
            var sides = LabelBox.Around;
            return side < sides.Length ? sides[side] * reach :
                new Vector2(bead.X, side == sides.Length ? -reach.Y : reach.Y);
        }

        // A wide panel can leave only a narrow strip between the ship and the edge of the screen.
        private int BesidePanel(LabelView view, ref LabelSeat seat, Vector2 size)
        {
            var best = -1;
            var distance = float.PositiveInfinity;
            for (var side = 0; side < 4; side++)
            {
                var axis = LabelBox.Around[side];
                var across = new Vector2(axis.Y, axis.X);
                for (var offset = -64; offset <= 64; offset += 16)
                {
                    for (var step = 32; step <= 208; step += 16)
                    {
                        var box = Clamp(view.Sky, seat.Mark + axis * step + across * offset, size);
                        var cost = Vector2.DistanceSquared(seat.Mark, box.Center);
                        if (cost < distance && Free(view, box))
                        {
                            distance = cost;
                            best = side;
                            seat.Box = box;
                            break;
                        }
                    }
                }
            }
            return best >= 0 ? best : TightFit(view, ref seat, size);
        }

        // A joined clock can fit between panels only by using the spare point beyond Gap.
        private int TightFit(LabelView view, ref LabelSeat seat, Vector2 size)
        {
            var reach = size / 2 + new Vector2(seat.Radius + Gap + 0.05f);
            for (var side = 0; side < 4; side++)
            {
                var box = Clamp(view.Sky, seat.Mark + LabelBox.Around[side] * reach, size);
                if (Free(view, box))
                {
                    seat.Box = box;
                    return side;
                }
            }
            return -1;
        }

        private static LabelBox Clamp(LabelBox sky, Vector2 point, Vector2 size)
        {
            var reach = sky.Half - size / 2;
            return new LabelBox(Vector2.Clamp(point, sky.Center - reach, sky.Center + reach), size);
        }

        private static float Cost(Vector2 offset, Vector2 outward, int side, Hold hold, double now)
        {
            var keep = hold.Side == side ? now - hold.Since < HoldTime ? 1000 : 44 : 0;
            var distance = offset.Length();
            return distance + Math.Max(0, distance - 35) * 2 - 0.7f * Vector2.Dot(offset, outward) - keep;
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

        private void Follow(LabelView view, ref LabelSeat seat, int side, ref Hold hold, double now)
        {
            if (hold.Side != side)
            {
                hold.Start(side, now);
            }
            var t = (float)((now - hold.Since) / UiMotion.Middle);
            if (UiMotion.Reduced || t >= 1)
            {
                hold.From = null;
            }
            if (hold.From.HasValue)
            {
                var from = seat.Mark + hold.From.Value;
                var glide = new LabelBox(Vector2.Lerp(from, seat.Box.Center, Ease(t)), seat.Box.Half * 2);
                if (Free(view, glide))
                {
                    seat.Box = glide;
                    Gliding = true;
                }
                else
                {
                    hold.From = null;
                }
            }
            hold.Offset = seat.Box.Center - seat.Mark;
        }

        private static float Ease(float t) => t * t * (3 - 2 * t);

        private void MoveTarget(LabelView view, ref LabelSeat seat, int side, double now)
        {
            // Hold the first bead, even as the clock joins it or leaves.
            var origin = seat.Mark + seat.BeadOffset(seat.Box.Half);
            var last = origin + _target.Offset;
            if (_target.Side != side || !_target.From.HasValue && Vector2.DistanceSquared(last, seat.Box.Center) > 100)
            {
                _target.Start(side, now);
            }
            var returning = TargetOpacity < 1;
            TargetOpacity = Math.Clamp((float)((now - _returnAt) / UiMotion.Short), 0, 1);
            if (_leaving.HasValue)
            {
                Fade(view, ref seat, now);
            }
            else if (_target.From is Vector2 offset && !UiMotion.Reduced)
            {
                Advance(view, ref seat, now, origin + offset, last, returning);
            }
            else
            {
                _target.From = null;
            }
            Gliding |= TargetOpacity < 1;
            _target.Offset = seat.Box.Center - origin;
            _lastMove = now;
        }

        private void Advance(LabelView view, ref LabelSeat seat, double now, Vector2 from, Vector2 last, bool returning)
        {
            var t = Math.Min(1, (float)((now - _target.Since) / UiMotion.Middle));
            var aim = RoundTarget(seat, from, Ease(t));
            // A long frame can legitimately span most of the turn.
            var step = Math.Max(StepLimit, (float)(now - _lastMove) * 150 / UiMotion.Middle);
            var next = new LabelBox(aim, seat.Box.Half * 2);
            var blocked = Vector2.DistanceSquared(aim, last) > step * step || !CanGlide(view, seat, next);
            if (blocked)
            {
                next = Slide(view, seat, last, seat.Box.Center);
            }
            if (next.Center == seat.Box.Center || t >= 1 && Vector2.DistanceSquared(last, seat.Box.Center) <= StepLimit * StepLimit)
            {
                _target.From = null;
                return;
            }
            if (blocked && !CanGlide(view, seat, next))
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
            Gliding = true;
            seat.Box = next;
        }

        private void Displaced(Vector2 last, Vector2 destination, double now, bool returning)
        {
            // Nothing nearby can hold the old picture. Keep the end time of a fade already in progress.
            _target.From = null;
            if (Vector2.DistanceSquared(last, destination) > StepLimit * StepLimit)
            {
                if (!returning)
                {
                    _returnAt = now;
                }
                TargetOpacity = 0;
            }
        }

        private bool ShouldFade(LabelSeat seat, LabelBox next, double now)
        {
            var gap = Vector2.DistanceSquared(next.Center, seat.Box.Center);
            var visibleFor = now - _returnAt - UiMotion.Short;
            if (gap <= StepLimit * StepLimit)
            {
                return false;
            }
            var origin = seat.Mark + seat.BeadOffset(seat.Box.Half);
            var distance = Vector2.Distance(next.Center, origin);
            var far = distance > 60 && distance > Vector2.Distance(seat.Box.Center, origin) + StepLimit;
            return visibleFor >= FadePause && (far || now - _target.Since > UiMotion.Long);
        }

        private void Fade(LabelView view, ref LabelSeat seat, double now)
        {
            // Hold the old picture still while it leaves. Use the live free seat at the invisible frame.
            _target.From = null;
            var old = new LabelBox(_leaving.Value + seat.BeadOffset(seat.Box.Half), seat.Box.Half * 2);
            var progress = (float)(1 - (_returnAt - now) / FadeOut);
            if (progress < 1 && CanGlide(view, seat, old))
            {
                seat.Box = old;
                TargetOpacity = 1 - Ease(progress);
                Gliding = true;
                return;
            }
            _leaving = null;
            _returnAt = Math.Min(_returnAt, now);
            TargetOpacity = now - _returnAt >= UiMotion.Short ? 1 : 0;
        }

        // Sweep around the rectangle a label must leave clear for the target, including when coming from below.
        private static Vector2 RoundTarget(LabelSeat seat, Vector2 from, float t)
        {
            if (t <= 0 || t >= 1)
            {
                return t <= 0 ? from : seat.Box.Center;
            }
            var reach = seat.Box.Half + new Vector2(seat.Radius + Gap + 1);
            var start = (from - seat.Mark) / reach;
            var end = (seat.Box.Center - seat.Mark) / reach;
            var angle = MathF.Atan2(start.Y, start.X);
            var sweep = MathF.Atan2(start.X * end.Y - start.Y * end.X, Vector2.Dot(start, end));
            var turn = angle + sweep * t;
            var way = new Vector2(MathF.Cos(turn), MathF.Sin(turn));
            return seat.Mark + reach * way * ((Extent(start) * (1 - t) + Extent(end) * t) / Extent(way));

            static float Extent(Vector2 v) => Math.Max(Math.Abs(v.X), Math.Abs(v.Y));
        }

        private bool CanGlide(LabelView view, LabelSeat seat, LabelBox box)
        {
            return (double.IsPositiveInfinity(RecheckAt) || !Above(seat, box)) && Free(view, box, true);
        }

        private LabelBox Slide(LabelView view, LabelSeat seat, Vector2 last, Vector2 aim)
        {
            var size = seat.Box.Half * 2;
            var best = new LabelBox(last, size);
            var distance = CanGlide(view, seat, best) ? Vector2.DistanceSquared(aim, last) : float.PositiveInfinity;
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
                var box = Clamp(screen.Sky, last + by, size);
                var cost = Vector2.DistanceSquared(aim, box.Center);
                // A joining clock can push the whole box back from the edge by more than the step.
                if (cost < distance && Vector2.DistanceSquared(last, box.Center) <= StepLimit * StepLimit &&
                    CanGlide(screen, seat, box))
                {
                    distance = cost;
                    best = box;
                }
            }
        }

        private bool CoversDirection(LabelBox box)
        {
            return _directions is { } pair && (box.Overlaps(new LabelBox(pair.Here, new Vector2(18))) ||
                box.Overlaps(new LabelBox(pair.There, new Vector2(18))));
        }

        private bool ClearTarget(LabelView view, LabelBox box)
        {
            var seat = _seats[0];
            seat.Box = box;
            var start = seat.Bead;
            var stop = seat.LeaderEnd(true);
            if (CoversDirection(box) || !view.ClearTip(start, stop))
            {
                return false;
            }
            for (var i = 1; i < _count; i++)
            {
                var other = _seats[i];
                if (other.Box.Crosses(start, stop, 1) || box.Crosses(other.Bead, other.LeaderEnd(false), 1))
                {
                    return false;
                }
            }
            return true;
        }

        private bool Free(LabelView view, LabelBox box, bool target = false)
        {
            if (!view.Clear(box, Gap))
            {
                return false;
            }
            for (var i = target ? 1 : 0; i < _count; i++)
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
            return !target || ClearTarget(view, box);
        }
    }
}
