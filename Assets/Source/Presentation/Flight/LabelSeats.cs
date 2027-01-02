using System;
using System.Numerics;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;

namespace SpaceJunkyard.Presentation.Flight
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
        // The number stays on its side of the sign as long as it has room there.
        internal bool KeepSide;
    }

    internal struct LabelSeat
    {
        internal const float CornerStroke = 4;
        // The line of Pe or Ap ends here, at the edge of their dot.
        internal const float DotEdge = 2;
        // So far from its point the line of a flame has lost its dot.
        private const float DotGone = 6;
        internal int Key;
        internal LabelSign First;
        internal LabelSign Second;
        internal int? Number;
        internal int Places;
        internal Vector2 Mark;
        internal float Radius;
        internal float Scale;
        internal bool Arrow;
        internal LabelWay Way;
        internal bool KeepSide;
        // The point of the Pe or Ap that a flame has taken, and how far its line has moved over to it.
        internal Vector2 Letters;
        internal float LettersShare;
        // How far from its point the line of a flame ends: nothing in a closed ring, then at the edge of an open one or of the ship.
        internal float Stop;
        internal LabelBox Box;

        internal readonly bool IsClock => First == LabelSign.Timer || Second == LabelSign.Timer;
        // A clock at its own point, alone or beside Pe or Ap. Its line ends in the middle of the ring, not at an edge.
        internal readonly bool InRing => First == LabelSign.Timer || Second == LabelSign.Timer && (First == LabelSign.Pe || First == LabelSign.Ap);
        internal readonly bool OnlyLetters => Second == LabelSign.None && (First == LabelSign.Pe || First == LabelSign.Ap);
        internal readonly float TailStart => Second == LabelSign.None
            ? BeadWidth(First) / 2
            : BeadWidth(First) + 1 + BeadWidth(Second) / 2;

        internal bool Left;
        internal float Opacity;
        internal float Fold;
        internal readonly Vector2 Bead => Box.Center - BeadOffset(Box.Half);

        internal void FollowMark(Vector2 mark)
        {
            Box = new LabelBox(Box.Center + mark - Mark, Box.Half * 2);
            Letters += mark - Mark;
            Mark = mark;
        }

        // Always to the first sign: it runs on the circle, and tip and line come out of it.
        internal readonly Vector2 BeadOffset(Vector2 half)
        {
            var head = BeadWidth(First) / 2 * Scale;
            return new Vector2(Left ? head - half.X : half.X - head, 0);
        }

        internal readonly Vector2 LeaderEnd(bool corners, float markScale = 1)
        {
            if (InRing)
            {
                return Mark;
            }
            var delta = Bead - Mark;
            // A diagonal hits a square farther out than it would hit a ring. Allow for both strokes.
            var distance = corners ? Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)) : delta.Length();
            var stop = (corners ? Radius + CornerStroke : Radius) * markScale;
            return distance <= stop ? Bead : Mark + delta * (stop / distance);
        }

        // Where the line is drawn to, and how much of its dot it has there. Pe and Ap are dots already.
        internal readonly Vector2 LineEnd(bool corners, float markScale, out float dot)
        {
            var flame = First == LabelSign.Flame || Second == LabelSign.Flame;
            var own = flame ? Towards(Stop) : LeaderEnd(corners, markScale);
            var closed = Math.Max(0, 1 - Stop / DotGone);
            dot = OnlyLetters ? 0 : (1 - LettersShare) * closed;
            // The dot of the letters lies in an open ring or on the ship, where no line should go.
            var share = LettersShare * closed;
            if (share == 0)
            {
                return own;
            }
            var other = this;
            other.Mark = Letters;
            other.Radius = DotEdge;
            return Vector2.Lerp(own, other.LeaderEnd(false, markScale), share);
        }

        private readonly Vector2 Towards(float stop)
        {
            var line = Bead - Mark;
            return line.Length() > stop ? Mark + stop / Math.Max(stop, line.Length()) * line : Bead;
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

        internal const float Gap = LabelCircle.Gap;
        private const float FullOutward = 40;
        private const float LeastOutward = 0.1f;
        // How much farther out a label looks where panels or other labels are in the way. Only squeezed between panels it goes on.
        private const float NearbyReach = 34;
        private const float FoldCost = 0.35f;
        // More than any turn, but less than to lie over the ship.
        private const float SideCost = 5;
        // More than any turn: at the same distance sky always comes before the ship.
        private const float ShipCost = 20;
        // It comes down from the ship only when there is this much more sky than it needs.
        private const float ShipMargin = 12;
        // So long a nearer place has to stay free before a label that went farther out comes in to it.
        private const float ComeInAfter = 0.3f;
        private const float DirectionRoom = 18;
        // A label that already stands too close may still leave.
        private const int StepsToLeave = 2;
        private const float WayGap = 2;
        private const float LettersRoom = 10;
        private const float JoinedMargin = 4;
        private const float ScaleTravel = 5f / 13;
        private static readonly float[] Steps = { 0, 15, 34, 56, 84, 112, 144, 165 };
        private readonly Mark[] _marks;
        private readonly LabelSeat[] _seats;
        private readonly LabelSeat[] _goals;
        private readonly LabelCircle[] _circles;
        private readonly bool[] _placed;
        private readonly LabelFold[] _folds;
        private readonly LabelSign[] _firsts;
        private readonly float[] _scales;
        private readonly (LabelPresence Share, Vector2 Offset)[] _letters;
        private readonly (Vector2 Point, Vector2 Offset, bool Arrow)[] _anchors;
        private readonly bool?[] _inView;
        // Where each one rests: over the ship, how much farther out than usual, and how long there has been room farther in.
        private readonly (bool OverShip, float Extra, float Free)[] _rests;
        private readonly int[] _keys;
        private int _count;
        private int _total;
        private double? _last;
        private bool _clockJoined;
        // The best place that a label cannot turn to without crossing another one.
        private (float Cost, float Extra, LabelSeat Seat) _beyond;
        private float _seconds;
        private (Vector2 Here, Vector2 There)? _directions;

        internal LabelPointer? Pointer { get; private set; }
        internal bool Moving { get; private set; }
        internal ReadOnlySpan<LabelSeat> Goals => _goals.AsSpan(0, _count);

        internal LabelSeats(int capacity)
        {
            _marks = new Mark[capacity];
            _seats = new LabelSeat[capacity];
            _goals = new LabelSeat[capacity];
            _circles = new LabelCircle[capacity];
            _placed = new bool[capacity];
            _folds = new LabelFold[capacity];
            _firsts = new LabelSign[capacity];
            _scales = new float[capacity];
            _letters = new (LabelPresence, Vector2)[capacity];
            _anchors = new (Vector2, Vector2, bool)[capacity];
            _inView = new bool?[capacity];
            _rests = new (bool, float, float)[capacity];
            _keys = new int[capacity];
            Array.Fill(_keys, -1);
        }

        internal void Reset()
        {
            Array.Clear(_circles, 0, _circles.Length);
            Array.Clear(_placed, 0, _placed.Length);
            Array.Clear(_folds, 0, _folds.Length);
            Array.Clear(_scales, 0, _scales.Length);
            Array.Clear(_inView, 0, _inView.Length);
            Array.Clear(_rests, 0, _rests.Length);
            Array.Fill(_keys, -1);
            Pointer = null;
            Moving = false;
            _last = null;
            _clockJoined = false;
        }

        internal void ForgetSeat(int key)
        {
            var slot = Array.IndexOf(_keys, key);
            if (slot >= 0)
            {
                _circles[slot] = default;
                _folds[slot] = default;
                _scales[slot] = 0;
                _rests[slot] = default;
            }
        }

        internal ReadOnlySpan<LabelSeat> Place(LabelView view, ReadOnlySpan<LabelCandidate> candidates,
            int limit, double now, (Vector2 Here, Vector2 There)? directions = null, float frame = float.PositiveInfinity)
        {
            var seconds = _last.HasValue ? Math.Min(frame, (float)(now - _last.Value)) : 0;
            _last = now;
            _seconds = seconds;
            _count = 0;
            Pointer = null;
            Moving = false;
            _directions = directions;
            Sort(candidates);
            Project(view);
            Join();
            for (var i = 0; i < _total && _count < limit; i++)
            {
                ref var mark = ref _marks[i];
                if (mark.Visible && !mark.Joined && TryPlace(view, ref mark))
                {
                    _goals[_count] = mark.Seat;
                    _rests[Slot(mark.Seat.Key)].OverShip = OverShip(view, mark.Seat);
                    _seats[_count++] = Follow(mark.Seat, seconds);
                }
            }
            for (var i = 0; i < _placed.Length; i++)
            {
                // A joined clock gives up its seat. Its angle is forgotten once it is gone from view, see ForgetSeat.
                _placed[i] = false;
            }
            var shown = _seats.AsSpan(0, _count);
            foreach (var seat in shown)
            {
                _placed[Slot(seat.Key)] = true;
            }
            return shown;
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
                var slot = Slot(item.Key);
                mark.Visible = view.Visible(item.Point, out var point, _inView[slot] == false);
                _inView[slot] = mark.Visible;
                var seat = new LabelSeat
                {
                    Key = item.Key, Mark = point, Radius = item.Radius, First = item.Sign, Number = item.Number, KeepSide = item.KeepSide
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
                    Pointer = view.Pointer(item.Point, point);
                    if (Pointer.HasValue)
                    {
                        mark.Visible = true;
                        seat.Mark = Pointer.Value.Point;
                        seat.Radius = LabelPointer.Radius;
                        seat.Arrow = true;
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
            _clockJoined = target >= 0 && (!meeting.Visible || AtCorners(meeting.Seat, _marks[target].Seat));
            if (_clockJoined)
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

        // So near that no line reaches it past the corners or the arrow, see ClearMarks. A little farther out before the clock leaves again.
        private bool AtCorners(LabelSeat meeting, LabelSeat target)
        {
            var offset = Vector2.Abs(meeting.Mark - target.Mark);
            var room = target.Radius + LabelCircle.Gap + (_clockJoined ? JoinedMargin : 0);
            return Math.Max(offset.X, offset.Y) <= room;
        }

        // They leave a little farther out than they join, so that a trembling distance changes nothing.
        private void JoinLetters(ref Mark timed)
        {
            var slot = Slot(timed.Candidate.Key);
            for (var i = 0; i < _total; i++)
            {
                ref var mark = ref _marks[i];
                var sign = mark.Candidate.Sign;
                var room = LettersRoom + (_scales[slot] > 0 && _firsts[slot] == sign ? JoinedMargin : 0);
                if (!mark.Visible || mark.Joined || (sign != LabelSign.Pe && sign != LabelSign.Ap) ||
                    Vector2.DistanceSquared(mark.Seat.Mark, timed.Seat.Mark) >= room * room)
                {
                    continue;
                }
                mark.Joined = true;
                if (!timed.Joined)
                {
                    timed.Seat.Second = timed.Seat.First;
                    timed.Seat.First = sign;
                    timed.Seat.Letters = mark.Seat.Mark;
                }
                return;
            }
        }

        private bool TryPlace(LabelView view, ref Mark mark)
        {
            if (Choose(view, ref mark))
            {
                return true;
            }
            if (!mark.Candidate.MayPoint)
            {
                return false;
            }
            if (mark.Seat.Second == LabelSign.Timer)
            {
                // The map still shows the time when only the target fits between panels.
                mark.Seat.Second = LabelSign.None;
                mark.Seat.Number = null;
                mark.Seat.Places = 0;
                if (Choose(view, ref mark))
                {
                    return true;
                }
            }
            Pointer = view.Pointer(mark.Candidate.Point, mark.Seat.Mark);
            if (Pointer is not { } arrow)
            {
                return false;
            }
            mark.Seat.Mark = arrow.Point;
            mark.Seat.Radius = LabelPointer.Radius;
            mark.Seat.Arrow = true;
            mark.Seat.Scale = 1;
            return Choose(view, ref mark);
        }

        private int Slot(int key)
        {
            var found = Array.IndexOf(_keys, key);
            if (found >= 0)
            {
                return found;
            }
            var free = Array.IndexOf(_keys, -1);
            if (free < 0)
            {
                for (free = 0; free < _keys.Length - 1 && _placed[free]; free++)
                {
                }
            }
            _keys[free] = key;
            _circles[free] = default;
            _folds[free] = default;
            _placed[free] = false;
            _scales[free] = 0;
            _inView[free] = null;
            _rests[free] = default;
            return free;
        }

        private bool Choose(LabelView view, ref Mark mark)
        {
            var essential = mark.Candidate.MayPoint || mark.Seat.InRing;
            var wish = mark.Candidate.Outward;
            if (Pointer.HasValue && mark.Candidate.MayPoint)
            {
                wish = view.Sky.Center - mark.Seat.Mark;
            }
            else if (mark.Seat.InRing || wish.LengthSquared() == 0)
            {
                wish = -Vector2.UnitY;
            }
            var angle = LabelCircle.Direction(wish);
            var weight = mark.Seat.InRing ? 2 : Math.Clamp(wish.Length() / FullOutward, LeastOutward, 1);
            ref var rest = ref _rests[Slot(mark.Seat.Key)];
            var near = mark.Seat;
            if (!Search(view, ref near, angle, weight, essential, 0, out var extra))
            {
                return false;
            }
            rest.Free = extra < rest.Extra ? rest.Free + _seconds : 0;
            if (rest.Free > 0 && rest.Free < ComeInAfter &&
                Search(view, ref mark.Seat, angle, weight, essential, rest.Extra, out var still) && still == rest.Extra)
            {
                Moving = true;
                return true;
            }
            (mark.Seat, rest.Extra, rest.Free) = (near, extra, 0);
            return true;
        }

        private bool Search(LabelView view, ref LabelSeat seat, float wish, float weight, bool essential, float least, out float found)
        {
            return Within(view, ref seat, wish, weight, false, least, out found) ||
                essential && Within(view, ref seat, wish, weight, true, least, out found);
        }

        // The nearest distance with a place, but none nearer than the least.
        private bool Within(LabelView view, ref LabelSeat seat, float wish, float weight, bool underPanel, float least, out float found)
        {
            var half = seat.Size() / 2;
            var slot = Slot(seat.Key);
            _beyond.Cost = float.PositiveInfinity;
            foreach (var extra in Steps)
            {
                var beyond = !float.IsPositiveInfinity(_beyond.Cost);
                if (extra > NearbyReach && (!underPanel || beyond))
                {
                    break;
                }
                if (extra >= least && AtDistance(view, ref seat, wish, weight, slot, underPanel, half, extra))
                {
                    found = extra;
                    return true;
                }
            }
            found = _beyond.Extra;
            if (float.IsPositiveInfinity(_beyond.Cost))
            {
                return false;
            }
            seat = _beyond.Seat;
            return true;
        }

        private bool AtDistance(LabelView view, ref LabelSeat seat, float wish, float weight, int slot,
            bool underPanel, Vector2 half, float extra)
        {
            var score = float.PositiveInfinity;
            var best = seat;
            for (var i = 0; i < LabelCircle.Angles; i++)
            {
                var angle = LabelCircle.At(wish, i);
                var cost = _circles[slot].Cost(angle, wish, weight);
                if (cost >= score)
                {
                    continue;
                }
                var ray = LabelCircle.Ray(angle);
                Candidate(view, seat, half, extra, underPanel, angle, ray.X < -LeastOutward, cost, ref score, ref best);
                if (seat.Number.HasValue)
                {
                    Candidate(view, seat, half, extra, underPanel, angle, ray.X >= -LeastOutward, cost + FoldCost, ref score, ref best);
                }
            }
            seat = best;
            return !float.IsPositiveInfinity(score);
        }

        private void Candidate(LabelView view, LabelSeat seat, Vector2 half, float extra, bool underPanel, float angle,
            bool left, float cost, ref float bestCost, ref LabelSeat best)
        {
            if (cost >= bestCost)
            {
                return;
            }
            var slot = Slot(seat.Key);
            if (seat.KeepSide && _scales[slot] > 0 && left != _folds[slot].Left)
            {
                cost += SideCost;
            }
            var ray = LabelCircle.Ray(angle);
            // Leaning towards its point, it needs a line steep enough not to run behind its own second sign or number.
            if (left == ray.X > 0 && MathF.Abs(ray.Y) * LabelSeat.BeadWidth(seat.First) * seat.Scale < MathF.Abs(ray.X) * half.Y * 2)
            {
                return;
            }
            seat.Left = left;
            var corners = IsTarget(seat) && !seat.Arrow;
            var distance = Reach(seat, ray, corners) + extra;
            seat.Box = new LabelBox(seat.Mark + ray * distance + seat.BeadOffset(half), half * 2);
            if (OverShip(view, seat))
            {
                cost += ShipCost;
            }
            if (cost >= bestCost || !Free(view, seat, corners, underPanel))
            {
                return;
            }
            seat.Way = Way(view, seat, angle, distance, out var detour);
            if (seat.Way == LabelWay.Unseen)
            {
                // Rather a place farther out that it can turn to.
                if (cost + extra < _beyond.Cost)
                {
                    (_beyond.Cost, _beyond.Extra, _beyond.Seat) = (cost + extra, extra, seat);
                }
            }
            else if (cost + detour < bestCost)
            {
                (bestCost, best) = (cost + detour, seat);
            }
        }

        private bool OverShip(LabelView view, LabelSeat seat)
        {
            return view.OverShip(seat.Box, _rests[Slot(seat.Key)].OverShip ? LabelCircle.Gap + ShipMargin : LabelCircle.Gap);
        }

        private LabelWay Way(LabelView view, LabelSeat seat, float angle, float distance, out float detour)
        {
            detour = 0;
            ref var circle = ref _circles[Slot(seat.Key)];
            if (_count == 0 || !circle.Ready || UiMotion.Reduced)
            {
                return LabelWay.Short;
            }
            var turn = LabelCircle.Difference(angle, circle.Angle);
            if (ClearWay(view, seat, turn, distance, false))
            {
                return LabelWay.Short;
            }
            detour = LabelCircle.Detour(turn);
            return ClearWay(view, seat, LabelCircle.LongWay(turn), distance, true) ? LabelWay.Long : LabelWay.Unseen;
        }

        // Past the labels before it. The long way also keeps clear of the panels.
        private bool ClearWay(LabelView view, LabelSeat seat, float turn, float distance, bool everything)
        {
            var slot = Slot(seat.Key);
            var from = _circles[slot].Angle;
            var near = _circles[slot].Distance;
            var half = seat.Box.Half;
            var steps = (int)MathF.Ceiling(MathF.Abs(turn) / LabelCircle.At(0, 1));
            var clear = false;
            for (var i = 0; i < steps; i++)
            {
                var share = (float)i / steps;
                var bead = seat.Mark + LabelCircle.Ray(from + turn * share) * (near + (distance - near) * share);
                var box = new LabelBox(bead + seat.BeadOffset(half), half * 2);
                var free = ClearLabels(box, bead, seat.Mark, WayGap) && (!everything || view.Clear(box, 0));
                if (!free && (clear || i > StepsToLeave))
                {
                    return false;
                }
                clear |= free;
            }
            return true;
        }

        private LabelSeat Follow(LabelSeat seat, float seconds)
        {
            var slot = Slot(seat.Key);
            ref var circle = ref _circles[slot];
            var offset = seat.Bead - seat.Mark;
            var previousSeat = _anchors[slot];
            var switching = _scales[slot] > 0 && previousSeat.Arrow != seat.Arrow;
            var carried = previousSeat.Offset;
            if (switching)
            {
                var shift = previousSeat.Point - seat.Mark;
                carried += shift;
                circle.Rebase(shift);
            }
            var previous = _scales[slot];
            var goal = seat.Scale;
            var step = ScaleTravel * LabelPresence.Step(seconds);
            seat.Scale = _scales[slot] = previous == 0 ? goal : previous + Math.Clamp(goal - previous, -step, step);
            var at = circle.Follow(LabelCircle.Direction(offset), offset.Length(), seconds, UiMotion.Reduced, way: seat.Way);
            at = FitShown(seat, at, carried, previous > 0, seconds);
            _anchors[slot] = (seat.Mark, at, seat.Arrow);
            ref var fold = ref _folds[slot];
            // Another first sign has come: the rest folds out beside it instead of jumping there.
            var renamed = previous > 0 && _firsts[slot] != seat.First;
            if (renamed)
            {
                fold.Close();
            }
            _firsts[slot] = seat.First;
            seat.Fold = fold.Follow(seat.Left, renamed ? 0 : seconds, UiMotion.Reduced);
            seat.Left = fold.Left;
            var size = seat.Size();
            seat.Box = new LabelBox(seat.Mark + at + seat.BeadOffset(size / 2), size);
            seat.Opacity = circle.Opacity;
            FollowLetters(ref seat, ref _letters[slot], seconds, previous == 0 || UiMotion.Reduced);
            Moving |= circle.Moving || fold.Moving || seat.Scale != goal;
            return seat;
        }

        private void FollowLetters(ref LabelSeat seat, ref (LabelPresence Share, Vector2 Offset) letters, float seconds, bool snap)
        {
            var taken = seat.Second == LabelSign.Flame;
            if (taken)
            {
                letters.Offset = seat.Letters - seat.Mark;
            }
            letters.Share.Follow(taken, seconds, snap);
            seat.Letters = seat.Mark + letters.Offset;
            seat.LettersShare = letters.Share.Amount;
            Moving |= letters.Share.Moving;
        }

        private Vector2 FitShown(LabelSeat seat, Vector2 at, Vector2 previous, bool ready, float seconds)
        {
            var target = IsTarget(seat);
            if (at.LengthSquared() > 0)
            {
                var ray = Vector2.Normalize(at);
                at = ray * Math.Max(at.Length(), Reach(seat, ray, target && !seat.Arrow));
            }
            var step = at - previous;
            var budget = LabelCircle.Travel(seconds);
            if (target && ready && !UiMotion.Reduced && step.LengthSquared() > budget * budget)
            {
                // The new mark can demand more clearance than the bead can reach in this frame.
                Moving = true;
                return previous + Vector2.Normalize(step) * budget;
            }
            return at;
        }

        private bool IsTarget(LabelSeat seat) => seat.Key == _marks[0].Candidate.Key && _marks[0].Candidate.MayPoint;

        private static float Reach(LabelSeat seat, Vector2 ray, bool corners)
        {
            var edge = corners ? LabelCircle.Edge(ray, new Vector2(seat.Radius + LabelSeat.CornerStroke)) : seat.Radius;
            return edge + 1 + (LabelCircle.Tip + LabelCircle.Line) * seat.Scale;
        }

        private bool Free(LabelView view, LabelSeat seat, bool corners, bool underPanel)
        {
            var box = seat.Box;
            if (!view.Clear(box, LabelCircle.Gap) || !underPanel && !view.CanPointTo(seat) || seat.OnlyLetters && view.OverRing(box, LabelCircle.Gap))
            {
                return false;
            }
            var start = seat.Bead;
            var stop = seat.LeaderEnd(corners);
            return ClearLabels(box, start, stop, LabelCircle.Gap) && ClearMarks(seat, start, stop) && !CoversDirections(box);
        }

        private bool ClearLabels(LabelBox box, Vector2 start, Vector2 stop, float gap)
        {
            for (var i = 0; i < _count; i++)
            {
                var other = _goals[i];
                if (box.Overlaps(other.Box, gap) || other.Box.Crosses(start, stop, 1) || box.Crosses(other.Bead, other.Mark, 1))
                {
                    return false;
                }
            }
            return true;
        }

        private bool ClearMarks(LabelSeat seat, Vector2 start, Vector2 stop)
        {
            for (var i = 0; i < _total; i++)
            {
                var mark = _marks[i];
                if (!mark.Visible)
                {
                    continue;
                }
                // At the ship the label of the flame stays beyond the hull. That is no reason for others to keep away from it.
                var others = mark.Candidate.Sign == LabelSign.Flame && mark.Candidate.Key != seat.Key;
                var space = (others ? Math.Min(mark.Seat.Radius, MeetingRing.Edge) : mark.Seat.Radius) + LabelCircle.Gap;
                var delta = Vector2.Max(Vector2.Zero, Vector2.Abs(seat.Box.Center - mark.Seat.Mark) - seat.Box.Half);
                if (delta.LengthSquared() < space * space || mark.Candidate.MayPoint && mark.Candidate.Key != seat.Key &&
                    new LabelBox(mark.Seat.Mark, new Vector2(2 * space)).Crosses(start, stop, 0))
                {
                    return false;
                }
            }
            return true;
        }

        private bool CoversDirections(LabelBox box)
        {
            return _directions is { } pair && (box.Overlaps(new LabelBox(pair.Here, new Vector2(DirectionRoom))) ||
                box.Overlaps(new LabelBox(pair.There, new Vector2(DirectionRoom))));
        }
    }
}
