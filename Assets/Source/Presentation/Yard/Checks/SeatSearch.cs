using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // The work behind Seat, for its jobs.
    internal struct SeatSearch
    {
        // The hull, the deck and the fin come after the pieces of the field. They always hold.
        internal const int Fixed = 3;
        // A place this much short of the depth is as good.
        private const float Close = 0.001f;
        // More than two depths can be off against each other.
        private const float Noise = 0.0005f;
        // Where a piece only grazes another, its deepest place is found to within this much.
        private const float Fine = 0.002f;
        // Where a piece cannot stay, this many more places on its way are tried.
        private const int More = 4;
        // The most steps and the longest way to a place where a piece may stay.
        private const int Steps = 12;
        private const float Farthest = 0.3f;
        // The same for one of many places. With this many pieces too deep hardly any can be left within reach, and most that can
        // are left in so few steps.
        private const int Crowd = 3;
        private const int FewSteps = 3;
        // On the way back to where the piece would have been, this many halves find the first place that will do.
        private const int Halves = 5;
        // The other side of what is in the way has to be this much nearer.
        private const float Nearer = 0.1f;
        // How far apart two places are that tell which way out is the shortest.
        private const float Slope = 0.04f;
        // Deep inside other clay no way out hides less than another by this much for each unit.
        private const float Flat = 0.1f;
        // After the first points it is clear for most pieces that no more than allowed is hidden. So few are off by less than this.
        private const int First = 64;
        private const float Off = 0.2f;

        // A place that is searched for hides this much less than it may. The same count can come out a last digit higher on the ship,
        // or on another device.
        internal const float Hair = 1e-5f;

        // How much of a piece may be hidden.
        private float _most;
        private int _steps;
        // With so many pieces too deep no more are looked for. Zero to find them all.
        private int _crowd;
        private ClayField _ship;
        private PartSet _attached;
        // Half the box around each piece, then those of the hull, the deck and the fin. Nothing turns in a search.
        private FixedList4096Bytes<float3> _halves;
        // How much of each of the first pieces was hidden before the ones after them came. Empty where nobody has counted that.
        private FixedList512Bytes<float> _cover;
        // How much of each piece a turn has hidden by now, where that is more than a move may. It may stay so. Empty if there is none.
        private FixedList512Bytes<float> _turned;
        // Kept, as it is asked for at every point and has to be turned first.
        private ShipSolid _fin;
        private ContactWork _work;

        internal SeatSearch(in ClayField ship, in PartSet attached, float room = 0, in FixedList512Bytes<float> cover = default,
            in FixedList512Bytes<float> turned = default)
        {
            _most = Seat.Most + Seat.Tolerance + room;
            _steps = Steps;
            _crowd = 0;
            _ship = ship;
            _attached = attached;
            _halves = default;
            _cover = cover;
            _turned = turned;
            _fin = ShipSolid.Fin;
            _work = default;
            for (var i = 0; i < ship.Pieces.Length + Fixed; i++)
            {
                _halves.Add(Solid(i).Extents());
            }
        }

        internal SeatPlace From(PartSet along, int piece, float3 start, float3 direction, float share)
        {
            along.Add(piece);
            var held = Solid(piece);
            held.Piece.Center = start;
            var way = Reach(held, ~along, direction, share);
            way = way < float.MaxValue ? way : Deepest(held, along, direction);
            if (way == float.MaxValue)
            {
                return new SeatPlace { Check = new SeatCheck { Undecided = _work.Undecided, Steps = _work.Steps } };
            }
            var place = Put(along, piece, start + way * direction);
            // Over an empty bowl, for example, it goes on until it holds. Too deep already, it would only get deeper.
            var (check, from) = (place.Check, 0f);
            for (var i = 0; i < More && !check.Valid && check.TooDeep.IsEmpty; i++)
            {
                from = Reach(held, _attached & ~along, direction, 0, false, from);
                if (from == float.MaxValue)
                {
                    break;
                }
                var next = Put(along, piece, start + from * direction);
                if (next.Valid)
                {
                    return next;
                }
                check = next.Check;
                from += Inwards(along, direction);
            }
            return place;
        }

        // For one of many places. Gives up early where there is little hope.
        internal SeatPlace SettleSoon(PartSet along, int piece, float3 away)
        {
            (_steps, _crowd) = (FewSteps, Crowd);
            return Settle(along, piece, away, default);
        }

        // Out of what it is too deep in by the shortest way, which is often to the side, and in where it does not hold. Held off
        // by this much before, it stays on that side of what is in its way until another is clearly nearer.
        internal SeatPlace Settle(PartSet along, int piece, float3 away, float3 off)
        {
            _most -= Hair;
            var home = Put(along, piece, _ship.Pieces[piece].Center);
            if (home.Valid || !home.Check.Outside.IsEmpty || IsCrowd(home.Check.TooDeep))
            {
                return home;
            }
            var place = Settle(along, piece, away, home, home);
            if (math.any(off != 0))
            {
                var same = Settle(along, piece, away, home, Put(along, piece, home.Center + off));
                var farther = math.distance(same.Center, home.Center) - math.distance(place.Center, home.Center);
                place = same.Valid && (!place.Valid || farther < Nearer) ? same : place;
            }
            return place.Valid ? place : home;
        }

        private readonly bool IsCrowd(PartSet deep)
        {
            return _crowd > 0 && deep.Count >= _crowd;
        }

        private SeatPlace Settle(PartSet along, int piece, float3 away, in SeatPlace home, SeatPlace place)
        {
            for (var i = 0; i < _steps && !place.Valid && place.Check.Outside.IsEmpty; i++)
            {
                // Never past the place, as no depth changes by more than the way.
                var center = place.Center + (place.Check.TooDeep.IsEmpty
                    ? Reach(Solid(piece), _attached & ~along, -away, 0, false) * -away
                    : Out(along, place.Check.TooDeep, away));
                if (!(math.distance(center, home.Center) < Farthest))
                {
                    return home;
                }
                place = Put(along, piece, center);
            }
            var no = home.Center;
            for (var i = 0; i < Halves && place.Valid; i++)
            {
                var next = Put(along, piece, (no + place.Center) / 2);
                (place, no) = next.Valid ? (next, no) : (place, next.Center);
            }
            return place;
        }

        // The way out for the one of these that is hidden the most.
        private float3 Out(PartSet along, PartSet pieces, float3 away)
        {
            var (hidden, worst) = (0f, 0);
            for (var i = pieces.Next(-1); i < _ship.Pieces.Length; i = pieces.Next(i))
            {
                var share = Hidden(i, along, default).x;
                (hidden, worst) = share > hidden ? (share, i) : (hidden, worst);
            }
            var way = new float3();
            for (var axis = 0; axis < 3; axis++)
            {
                var step = new float3();
                step[axis] = Slope;
                way[axis] = (hidden - Hidden(worst, along, step).x) / Slope;
            }
            var (excess, steep) = (hidden - Seat.Most, math.length(way));
            var far = steep > Flat ? excess / steep : excess * Solid(worst).Thickness();
            return (math.min(far, Farthest / 2) + Close) * (steep > Flat ? way / steep : away);
        }

        private SeatPlace Put(PartSet along, int piece, float3 center)
        {
            var place = new SeatPlace { Found = true, Center = center };
            var before = _ship.Pieces[piece].Center;
            for (var i = along.Next(-1); i < _ship.Pieces.Length; i = along.Next(i))
            {
                _ship.Pieces.ElementAt(i).Center += place.Center - before;
            }
            // Not a sum, so that the piece is checked just where it is put.
            _ship.Pieces.ElementAt(piece).Center = place.Center;
            var bodies = new FixedList512Bytes<PartSet>();
            bodies.Add(along);
            place.Check = Check(bodies);
            return place;
        }

        // How far on all of them are in the build area. Endless if one is on its way out.
        private float Inwards(PartSet along, float3 direction)
        {
            var way = 0f;
            for (var i = along.Next(-1); i < _ship.Pieces.Length; i = along.Next(i))
            {
                var center = _ship.Pieces[i].Center;
                var over = math.abs(center) - ShipBlueprint.Reach;
                var speed = -math.sign(center) * direction;
                way = math.max(way, math.cmax(math.select(0, math.select(float.MaxValue, over / speed, speed > 0), over > 0)));
            }
            return way < float.MaxValue ? way + Fine : way;
        }

        internal SeatCheck Check(in FixedList512Bytes<PartSet> bodies)
        {
            var check = new SeatCheck();
            var moved = new PartSet();
            foreach (var body in bodies)
            {
                moved |= body;
            }
            foreach (var body in bodies)
            {
                for (var i = body.Next(-1); i < _ship.Pieces.Length; i = body.Next(i))
                {
                    if (math.any(math.abs(_ship.Pieces[i].Center) > ShipBlueprint.Reach))
                    {
                        check.Outside.Add(i);
                    }
                }
                check.TooDeep |= TooDeep(body);
            }
            check.Apart = moved & ~Hold(bodies, _attached & ~moved);
            check.Undecided = _work.Undecided;
            check.Steps = _work.Steps;
            return check;
        }

        // The shortest way, but no shorter than this one, to where the piece sits as deep in one of these or in the hull as
        // wanted. Not filled, only where it holds.
        private float Reach(in ShipSolid held, PartSet others, float3 direction, float share, bool filled = true, float from = 0)
        {
            var nearest = float.MaxValue;
            for (var i = 0; i < _ship.Pieces.Length + Fixed; i++)
            {
                if (i < _ship.Pieces.Length && !others.Contains(i) || !Crosses(held, Solid(i), direction, out var span) ||
                    span.x >= nearest)
                {
                    continue;
                }
                var line = new Line { Held = held, Other = Solid(i), Direction = direction, Filled = filled };
                var thickness = math.min(held.Thickness(), line.Other.Thickness());
                // A little more than the least, as the way ends a little short.
                var wanted = math.min(math.max(share * thickness, Seat.Least + 2 * Close), thickness);
                while (line.Next(out span))
                {
                    span.x = math.max(span.x, from);
                    nearest = span.x < math.min(span.y, nearest) ? math.min(nearest, Reach(line, span, wanted)) : nearest;
                }
            }
            return nearest;
        }

        // Along a straight way the depth grows ever more slowly, so going on as it grew over the last step never leads past
        // the depth that is wanted.
        private float Reach(in Line line, float2 span, float wanted)
        {
            var (at, slope) = (span.x, 1f);
            var depth = line.Depth(at, ref _work);
            for (var i = 0; i < 48 && depth < wanted - Close; i++)
            {
                var step = (wanted - depth) / slope;
                var next = at + step < span.y ? line.Depth(at + step, ref _work) : float.MinValue;
                slope = math.min((next - depth + Noise) / step, 1);
                if (slope <= 0)
                {
                    return float.MaxValue;
                }
                (at, depth) = (at + step, next);
            }
            return depth < wanted - Close ? float.MaxValue : at;
        }

        // The way to the deepest place, if the piece holds there.
        private float Deepest(in ShipSolid held, PartSet along, float3 direction)
        {
            var best = new float2(float.MaxValue, Seat.Least);
            for (var i = 0; i < _ship.Pieces.Length + Fixed; i++)
            {
                if (along.Contains(i) || !Crosses(held, Solid(i), direction, out var span))
                {
                    continue;
                }
                var line = new Line { Held = held, Other = Solid(i), Direction = direction, Filled = true };
                while (line.Next(out span))
                {
                    best = Deepest(line, span, best);
                }
            }
            return best.x;
        }

        // Closes in on the deepest place by the golden ratio, as long as it may still be deeper than the best so far.
        private float2 Deepest(in Line line, float2 span, float2 best)
        {
            const float golden = 0.618034f;
            var width = span.y - span.x;
            var (left, right) = (span.y - golden * width, span.x + golden * width);
            var depths = new float2(line.Depth(left, ref _work), line.Depth(right, ref _work));
            // No depth changes by more than the way.
            while (width > Fine && math.cmax(depths) + width > best.y)
            {
                width *= golden;
                if (depths.x > depths.y)
                {
                    span.y = right;
                    (right, left) = (left, span.y - golden * width);
                    depths = new float2(line.Depth(left, ref _work), depths.x);
                }
                else
                {
                    span.x = left;
                    (left, right) = (right, span.x + golden * width);
                    depths = new float2(depths.y, line.Depth(right, ref _work));
                }
            }
            var deepest = depths.x > depths.y ? new float2(left, depths.x) : new float2(right, depths.y);
            return deepest.y > best.y ? deepest : best;
        }

        // The pieces of a body that other clay hides too much of, and those that the body itself goes over that far. One that was
        // hidden before does not count.
        internal PartSet TooDeep(PartSet body)
        {
            var deep = new PartSet();
            for (var i = body.Next(-1); i < _ship.Pieces.Length; i = body.Next(i))
            {
                var most = Most(i);
                if (Hidden(i, body, default, most, most).x > most)
                {
                    deep.Add(i);
                }
            }
            for (var i = 0; i < _ship.Pieces.Length && !IsCrowd(deep); i++)
            {
                if (body.Contains(i) || !IsNear(i, body) || StaysInSight(i))
                {
                    continue;
                }
                var most = Most(i);
                var hidden = Hidden(i, body, default, most);
                if (hidden.x > math.max(most, hidden.y + Seat.Tolerance))
                {
                    deep.Add(i);
                }
            }
            return deep;
        }

        private float Most(int piece)
        {
            return piece < _turned.Length ? math.max(_most, _turned.ElementAt(piece)) : _most;
        }

        // How much of each piece is hidden, for searches with more pieces after these.
        internal FixedList512Bytes<float> Cover()
        {
            var cover = new FixedList512Bytes<float>();
            for (var i = 0; i < _ship.Pieces.Length; i++)
            {
                cover.Add(Hidden(i, default, default).x);
            }
            return cover;
        }

        // Whether what was hidden before and all that has come since cannot be too much together. No more than that is hidden, and
        // so most pieces need no look at what else is around them.
        private bool StaysInSight(int piece)
        {
            if (piece >= _cover.Length)
            {
                return false;
            }
            var left = _most - _cover.ElementAt(piece);
            var near = new FixedList4096Bytes<NearSolid>();
            for (var i = _cover.Length; i < _ship.Pieces.Length; i++)
            {
                AddNear(ref near, piece, i, 0, 0);
            }
            return Count(Solid(piece), ref near, 0, left).x <= left;
        }

        private bool IsNear(int piece, PartSet body)
        {
            for (var i = body.Next(-1); i < _ship.Pieces.Length; i = body.Next(i))
            {
                if (IsNear(piece, i, 0))
                {
                    return true;
                }
            }
            return false;
        }

        // Whether the boxes of two pieces meet with one of them moved so far.
        private bool IsNear(int piece, int other, float3 shift)
        {
            return math.all(math.abs(Center(piece) - Center(other) + shift) < _halves.ElementAt(piece) + _halves.ElementAt(other));
        }

        private float3 Center(int index)
        {
            return index < _ship.Pieces.Length ? _ship.Pieces.ElementAt(index).Center : Solid(index).Piece.Center;
        }

        // How much of a piece is in other clay with this body moved so far, and how much would be without the body. Pieces that
        // move as one do not hide each other. Counting ends early where it is clear that no more than most is hidden, or more than
        // enough.
        internal float2 Hidden(int piece, PartSet body, float3 shift, float most = 0, float enough = 1)
        {
            var moves = body.Contains(piece);
            var solid = Solid(piece);
            solid.Piece.Center += moves ? shift : 0;
            var near = new FixedList4096Bytes<NearSolid>();
            AddNear(ref near, piece, body, false, moves ? shift : 0, 0);
            var still = near.Length;
            if (!moves)
            {
                AddNear(ref near, piece, body, true, 0, shift);
            }
            return Count(solid, ref near, still, most, enough);
        }

        // How much of a solid is in these, and in the first of them alone.
        private float2 Count(in ShipSolid solid, ref FixedList4096Bytes<NearSolid> near, int first, float most, float enough = 1)
        {
            ref readonly var row = ref PartTable.Row(solid.Piece.Part);
            var (hidden, seen, turn) = (new float2(0), 0f, new float3x3(solid.Piece.Rotation));
            for (var i = 0; i < row.Points && near.Length > 0 && seen < (1 - most) * row.Points && hidden.x <= enough * row.Points; i++)
            {
                var point = solid.Piece.Center + math.mul(turn, PartTable.Point(row.FirstPoint + i));
                var distance = Distance(point, ref near, first, row.Grain);
                var share = new float2(ClayMass.Share(distance.x, row.Grain), ClayMass.Share(distance.y, row.Grain));
                (hidden, seen) = (hidden + share, seen + 1 - share.x);
                if (i == First - 1 && hidden.x < (most - Off) * First)
                {
                    break;
                }
            }
            return hidden / math.max(row.Points, 1);
        }

        // From the nearest of these, and of the first of them, but no more than a grain. Deep in one of them no other counts.
        private float2 Distance(float3 point, ref FixedList4096Bytes<NearSolid> near, int first, float grain)
        {
            var distance = new float2(grain);
            for (var i = 0; i < near.Length && distance.x > -grain / 2; i++)
            {
                ref var other = ref near.ElementAt(i);
                if (math.any(math.abs(point - other.Center) > other.Half))
                {
                    continue;
                }
                var solid = Solid(other.Index);
                solid.Piece.Center = other.Center;
                var next = solid.Distance(point);
                distance = math.min(distance, new float2(next, i < first ? next : grain));
                if (next <= -grain / 2 && i < first)
                {
                    // It hides the next point too, most of the time, so that one asks it first.
                    (near.ElementAt(0), near.ElementAt(i)) = (near.ElementAt(i), near.ElementAt(0));
                }
            }
            return distance;
        }

        // The pieces of the body, or all others, that come near this one, with it or with them moved so far.
        private void AddNear(ref FixedList4096Bytes<NearSolid> near, int piece, PartSet body, bool ofBody, float3 shift, float3 theirs)
        {
            for (var i = _ship.Pieces.Length + Fixed - 1; i >= 0; i--)
            {
                if (i != piece && (i < _ship.Pieces.Length && body.Contains(i)) == ofBody)
                {
                    AddNear(ref near, piece, i, shift, theirs);
                }
            }
        }

        private void AddNear(ref FixedList4096Bytes<NearSolid> near, int piece, int other, float3 shift, float3 theirs)
        {
            if (IsNear(piece, other, shift - theirs))
            {
                var grain = PartTable.Row(_ship.Pieces.ElementAt(piece).Part).Grain;
                near.Add(new NearSolid { Index = other, Center = Center(other) + theirs, Half = _halves.ElementAt(other) + grain / 2 });
            }
        }

        // Whether more of one of these, all too deep, is hidden than before the body moved. Slack is only for what is deeper than any
        // turn leads. For all others it would add up from stroke to stroke.
        internal bool IsDeeper(SeatSearch before, PartSet body, PartSet deep, float slack)
        {
            for (var i = deep.Next(-1); i < _ship.Pieces.Length; i = deep.Next(i))
            {
                var home = before.Hidden(i, body, default).x;
                if (Hidden(i, body, default).x > math.max(Most(i), home + (home > Seat.Deepest ? slack : 0)))
                {
                    return true;
                }
            }
            return false;
        }

        // Adds the bodies that hold on to these pieces or to the hull, directly or through each other.
        private PartSet Hold(in FixedList512Bytes<PartSet> bodies, PartSet on)
        {
            PartSet before;
            do
            {
                before = on;
                foreach (var body in bodies)
                {
                    on |= (body & ~on).IsEmpty || !Holds(body, on) ? default : body;
                }
            }
            while (on != before);
            return on;
        }

        private bool Holds(PartSet body, PartSet on)
        {
            for (var i = body.Next(-1); i < _ship.Pieces.Length; i = body.Next(i))
            {
                var solid = Solid(i);
                var extents = solid.Extents();
                for (var j = 0; j < _ship.Pieces.Length + Fixed; j++)
                {
                    var other = Solid(j);
                    if ((j >= _ship.Pieces.Length || on.Contains(j)) && Near(solid, extents, other) &&
                        Shares(solid, other, Seat.Least, false))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private bool Shares(in ShipSolid a, in ShipSolid b, float depth, bool filled)
        {
            var (countA, countB) = filled ? (a.FilledParts(), b.FilledParts()) : (a.Parts(), b.Parts());
            for (var i = 0; i < countA; i++)
            {
                var part = filled ? a.FilledPart(i) : a.Part(i);
                for (var j = 0; j < countB && !part.Hollow; j++)
                {
                    var next = filled ? b.FilledPart(j) : b.Part(j);
                    if (!next.Hollow && SolidPart.Share(part, a.Piece, next, b.Piece, depth, ref _work))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private ShipSolid Solid(int index)
        {
            return (index - _ship.Pieces.Length) switch
            {
                0 => ShipSolid.Hull,
                1 => ShipSolid.Deck,
                2 => _fin,
                _ => new ShipSolid { Piece = _ship.Pieces[index] }
            };
        }

        private static bool Near(in ShipSolid a, float3 extents, in ShipSolid b)
        {
            return math.all(math.abs(a.Piece.Center - b.Piece.Center) < extents + b.Extents());
        }

        private static bool Crosses(in ShipSolid held, in ShipSolid other, float3 direction, out float2 span)
        {
            return Crosses(other.Piece.Center - held.Piece.Center, held.Extents() + other.Extents(), direction, out span);
        }

        // From where to where on its way the middle of one box is in another.
        private static bool Crosses(float3 middle, float3 half, float3 direction, out float2 span)
        {
            var still = direction == 0;
            var speed = math.select(direction, 1, still);
            var (one, other) = ((middle - half) / speed, (middle + half) / speed);
            var enters = math.select(math.min(one, other), float.MinValue, still);
            var leaves = math.select(math.max(one, other), float.MaxValue, still);
            span = new float2(math.max(math.cmax(enters), 0), math.cmin(leaves));
            return span.x < span.y && !math.any(still & math.abs(middle) >= half);
        }

        // Small enough for a list of all that a ship can have, however close they stand.
        internal struct NearSolid
        {
            internal int Index;
            internal float3 Center;
            // Of the box around it. No point outside of it is hidden by this one.
            internal float3 Half;
        }

        // The way of a piece past another one, by pairs of their parts.
        private struct Line
        {
            internal ShipSolid Held;
            internal ShipSolid Other;
            internal float3 Direction;
            // With their bowls and dips full.
            internal bool Filled;
            private SolidPart _a;
            private SolidPart _b;
            private int _next;

            // The next two parts whose boxes meet on the way, and from where to where they do.
            internal bool Next(out float2 span)
            {
                span = default;
                var (all, count) = Filled ? (Held.FilledParts(), Other.FilledParts()) : (Held.Parts(), Other.Parts());
                while (_next < all * count)
                {
                    var (a, b) = (_next / count, _next % count);
                    (_a, _b) = Filled ? (Held.FilledPart(a), Other.FilledPart(b)) : (Held.Part(a), Other.Part(b));
                    _next++;
                    if (_a.Hollow || _b.Hollow)
                    {
                        continue;
                    }
                    var middle = Other.Piece.Center + math.rotate(Other.Piece.Rotation, _b.Center) -
                        Held.Piece.Center - math.rotate(Held.Piece.Rotation, _a.Center);
                    if (Crosses(middle, _a.Extents(Held.Piece.Rotation) + _b.Extents(Other.Piece.Rotation), Direction, out span))
                    {
                        return true;
                    }
                }
                return false;
            }

            internal readonly float Depth(float at, ref ContactWork work)
            {
                var place = Held.Piece;
                place.Center += at * Direction;
                return SolidPart.Depth(_a, place, _b, Other.Piece, ref work);
            }
        }
    }
}
