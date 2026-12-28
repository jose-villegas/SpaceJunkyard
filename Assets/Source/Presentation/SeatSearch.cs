using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // The work behind Seat, for its jobs.
    internal struct SeatSearch
    {
        // The hull, the deck and the fin come after the pieces of the field. They always hold.
        private const int Fixed = 3;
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
        // On the way back to where the piece would have been, this many halves find the first place that will do.
        private const int Halves = 5;
        // The other side of what is in the way has to be this much nearer.
        private const float Nearer = 0.1f;
        // How far apart two places are that tell which way out is the shortest.
        private const float Slope = 0.02f;

        private ClayField _ship;
        private PartSet _attached;
        private ContactWork _work;

        internal SeatSearch(in ClayField ship, in PartSet attached)
        {
            _ship = ship;
            _attached = attached;
            _work = default;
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

        // Out of what it is too deep in by the shortest way, which is often to the side, and in where it does not hold. Held off
        // by this much before, it stays on that side of what is in its way until another is clearly nearer.
        internal SeatPlace Settle(PartSet along, int piece, float3 away, float3 off)
        {
            var home = Put(along, piece, _ship.Pieces[piece].Center);
            if (home.Valid || !home.Check.Outside.IsEmpty)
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

        private SeatPlace Settle(PartSet along, int piece, float3 away, in SeatPlace home, SeatPlace place)
        {
            for (var i = 0; i < Steps && !place.Valid && place.Check.Outside.IsEmpty; i++)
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

        // The way out for the one of these that is the most too deep.
        private float3 Out(PartSet along, PartSet pieces, float3 away)
        {
            var (most, one, other) = (0f, 0, 0);
            for (var i = pieces.Next(-1); i < _ship.Pieces.Length; i = pieces.Next(i))
            {
                var solid = Solid(i);
                var extents = solid.Extents();
                for (var j = 0; j < _ship.Pieces.Length + Fixed; j++)
                {
                    var next = Solid(j);
                    if (!along.Contains(j) && Near(solid, extents, next))
                    {
                        var excess = Filled(solid, next) - Seat.Most * math.min(solid.Thickness(), next.Thickness());
                        (most, one, other) = excess > most ? (excess, i, j) : (most, one, other);
                    }
                }
            }
            var way = new float3();
            for (var axis = 0; axis < 3 && most > 0; axis++)
            {
                var step = new float3();
                step[axis] = Slope;
                var (more, less) = (Solid(one), Solid(one));
                more.Piece.Center += step;
                less.Piece.Center -= step;
                way[axis] = Filled(less, Solid(other)) - Filled(more, Solid(other));
            }
            return (most + Close) * math.normalizesafe(way, away);
        }

        private float Filled(in ShipSolid a, in ShipSolid b)
        {
            var depth = 0f;
            var line = new Line { Held = a, Other = b, Filled = true };
            while (line.Next(out _))
            {
                depth = math.max(depth, line.Depth(0, ref _work));
            }
            return depth;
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
                    if (IsTooDeep(i, body))
                    {
                        check.TooDeep.Add(i);
                    }
                }
            }
            check.Apart = moved & ~Hold(bodies, _attached & ~moved);
            check.Undecided = _work.Undecided;
            check.Steps = _work.Steps;
            return check;
        }

        // All pieces, each for itself. Returns those that are too deep: of two it is the suspect, or else the later one. Out come
        // the pairs that hold each other.
        internal PartSet Meet(in PartSet suspects, out NativeList<int2> holds)
        {
            var deep = new PartSet();
            var pairs = Pairs();
            holds = new NativeList<int2>(pairs.Length, Allocator.Temp);
            foreach (var pair in pairs)
            {
                var (one, other) = (Solid(pair.x), Solid(pair.y));
                if (Shares(one, other, Seat.Least, false))
                {
                    holds.Add(pair);
                }
                if (!deep.Contains(pair.x) && !deep.Contains(pair.y) && TooDeep(one, other))
                {
                    var first = pair.y >= _ship.Pieces.Length || suspects.Contains(pair.x) && !suspects.Contains(pair.y);
                    deep.Add(first ? pair.x : pair.y);
                }
            }
            return deep;
        }

        // All pieces whose boxes meet each other or the hull, each two once and the earlier one first.
        private NativeList<int2> Pairs()
        {
            var count = _ship.Pieces.Length;
            var pairs = new NativeList<int2>(8 * count, Allocator.Temp);
            var boxes = new NativeArray<float3x2>(count + Fixed, Allocator.Temp);
            for (var i = 0; i < boxes.Length; i++)
            {
                boxes[i] = new float3x2(Solid(i).Piece.Center, Solid(i).Extents());
            }
            for (var i = 0; i < count; i++)
            {
                for (var j = i + 1; j < boxes.Length; j++)
                {
                    if (math.all(math.abs(boxes[i].c0 - boxes[j].c0) < boxes[i].c1 + boxes[j].c1))
                    {
                        pairs.Add(new int2(i, j));
                    }
                }
            }
            return pairs;
        }

        // The pieces that hold on to the hull, directly or through each other but not through these.
        internal static PartSet Hold(in NativeList<int2> holds, int count, in PartSet without)
        {
            var on = new PartSet();
            for (var i = 0; i < Fixed; i++)
            {
                on.Add(count + i);
            }
            PartSet before;
            do
            {
                before = on;
                foreach (var pair in holds)
                {
                    if ((on.Contains(pair.x) || on.Contains(pair.y)) && !without.Contains(pair.x) && !without.Contains(pair.y))
                    {
                        on.Add(pair.x);
                        on.Add(pair.y);
                    }
                }
            }
            while (on != before);
            return on;
        }

        // The middle of the thickest clay that a piece from outside of the field shares with it, and how thick that is.
        internal float4 Shared(in ShipSolid held)
        {
            var best = new float4(0);
            var extents = held.Extents();
            for (var i = 0; i < _ship.Pieces.Length + Fixed; i++)
            {
                var other = Solid(i);
                for (var j = 0; j < held.FilledParts() && Near(held, extents, other); j++)
                {
                    for (var k = 0; k < other.FilledParts(); k++)
                    {
                        var (a, b) = (held.FilledPart(j), other.FilledPart(k));
                        var depth = SolidPart.Depth(a, held.Piece, b, other.Piece, ref _work);
                        best = depth > best.w
                            ? new float4(SolidPart.Middle(a, held.Piece, b, other.Piece, depth, ref _work), depth) : best;
                    }
                }
            }
            return best;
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
                var wanted = math.min(math.max(share * thickness, Seat.Least + 2 * Close), Seat.Most * thickness);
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

        private bool IsTooDeep(int piece, PartSet body)
        {
            var solid = Solid(piece);
            var extents = solid.Extents();
            for (var i = 0; i < _ship.Pieces.Length + Fixed; i++)
            {
                var other = Solid(i);
                if (!body.Contains(i) && Near(solid, extents, other) && TooDeep(solid, other))
                {
                    return true;
                }
            }
            return false;
        }

        private bool TooDeep(in ShipSolid a, in ShipSolid b)
        {
            return Shares(a, b, (Seat.Most + Seat.Tolerance) * math.min(a.Thickness(), b.Thickness()), true);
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
                2 => ShipSolid.Fin,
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
