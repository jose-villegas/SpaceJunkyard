using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Works out the picture of one surface, row by row and four pixels at a time: its shadow, and the face over it.
    [BurstCompile(FloatMode = FloatMode.Fast, CompileSynchronously = true)]
    internal struct FaceRows : IJobFor
    {
        // How far a face reaches into the one it is joined to, in points.
        private const float JoinedRoom = 6;

        internal const float CornerRadius = 14;
        internal const float CornerArm = 7.5f;
        internal const float CornerBend = 6.35f;
        internal const float CornerWidth = 2.28f;
        // Fits between the corners of the farthest target.
        internal const float RingRadius = 8;
        internal const float RingWidth = 1.8f;
        internal const float DotRadius = 2.2f;

        private readonly int _wide, _high;
        // Of the face in its picture, and its size, in pixels.
        private readonly float2 _from, _size;
        // Clockwise from the upper left.
        private readonly float4 _corners;
        // Points to a pixel.
        private readonly float _point;
        private readonly bool _grain;
        private readonly bool _joinedLeft, _joinedRight;
        // Red in the lowest byte. A texture begins at its lower edge.
        [WriteOnly, NativeDisableParallelForRestriction] private NativeArray<uint> _pixels;
        private FacePaint _paint;

        // The corners are in pixels.
        internal FaceRows(NativeArray<uint> pixels, in FacePaint paint, bool grain, Vector2Int picture, Vector2Int from, Vector2Int size, Vector4 corners, float scale)
        {
            (_pixels, _paint, _grain, _wide, _high, _point) = (pixels, paint, grain, picture.x, picture.y, 1 / scale);
            (_from, _size, _corners) = (new float2(from.x, from.y), new float2(size.x, size.y), corners);
            // A side with two square corners, opposite round ones, lies against something else, such as a tab on its panel. The clay
            // goes on there: no edge, no light and no shadow.
            var (left, right) = (corners.x + corners.w, corners.y + corners.z);
            (_joinedLeft, _joinedRight) = (left <= 0 && right > 0, right <= 0 && left > 0);
        }

        public void Execute(int row)
        {
            var y = row - _from.y + 0.5f;
            var isTop = y < _size.y / 2;
            var straight = _paint.Corner || _paint.Round.y > 0 ? default : Along(isTop ? -y : y - _size.y, isTop ? -1 : 1);
            var start = (_high - 1 - row) * _wide;
            for (var column = 0; column < _wide; column += 4)
            {
                var x = column - _from.x + new float4(0.5f, 1.5f, 2.5f, 3.5f);
                var four = _paint.Round.y > 0 ? Round(x, y) : _paint.Corner ? Corner(x, y) : Four(x, y, isTop, straight);
                if (column + 4 <= _wide)
                {
                    _pixels.ReinterpretStore(start + column, four);
                    continue;
                }
                for (var i = 0; i < _wide - column; i++)
                {
                    _pixels[start + column + i] = four[i];
                }
            }
        }

        // What all pixels of a row share where the upper or lower edge next to them is straight.
        private struct Row
        {
            internal float Distance, Cover;
            internal float4 Rest;
            internal float4x3 Over;
            internal uint4 Shadow;
        }

        private Row Along(float distance, float way)
        {
            var row = new Row { Distance = distance, Cover = math.saturate(0.5f - distance) };
            (row.Rest, row.Over) = row.Cover >= 1 ? _paint.Light(math.max(0, -distance * _point), 0, way) : default;
            row.Shadow = row.Cover <= 0 ? Blend(float4x3.zero, 0, _paint.Outside(math.max(0, distance * _point), 0, way)) : 0;
            return row;
        }

        private uint4 Four(float4 x, float y, bool isTop, in Row row)
        {
            // How far outside the edge each pixel lies, negative inside, and the direction straight out. Corners are circles.
            var isLeft = x < _size.x / 2;
            var radius = isTop ? math.select(_corners.y, _corners.x, isLeft) : math.select(_corners.z, _corners.w, isLeft);
            var joined = isLeft & _joinedLeft | !isLeft & _joinedRight;
            var fromX = math.select(math.select(x - _size.x, -x, isLeft) + radius, -1e6f, joined);
            var fromY = row.Distance + radius;
            if (math.all(fromX <= math.min(fromY, 0) & !joined))
            {
                if (row.Cover <= 0)
                {
                    return row.Shadow;
                }
                if (row.Cover >= 1)
                {
                    return Pack(Grained(Lit(x, y, row.Rest, row.Over), x, y), 1);
                }
            }
            var round = fromX > 0 & fromY > 0;
            var length = math.max(0.0001f, math.sqrt(fromX * fromX + fromY * fromY));
            var sideways = fromX > fromY;
            var distance = math.select(math.max(fromX, fromY), length, round) - radius;
            var wayX = math.select(1f, -1f, isLeft) * math.select(math.select(0, 1f, sideways), fromX / length, round);
            var wayY = (isTop ? -1 : 1) * math.select(math.select(1f, 0, sideways), fromY / length, round);

            // Its light and shadow end softly where it goes on in the other piece.
            var rim = math.select(1, math.saturate(math.select(_size.x - x, x, isLeft) * _point / JoinedRoom), joined);
            return Surface(x, y, distance, wayX, wayY, rim, joined & (x < 0 | x > _size.x));
        }

        // The nearest point of a bent roll lies on a quarter circle, a straight arm or a round end.
        // Reflect its geometry into each quadrant, then put the normal back in screen space before lighting it.
        private uint4 Corner(float4 x, float y)
        {
            var dx = (x - _size.x / 2) * _point;
            var dy = (y - _size.y / 2) * _point;
            var u = CornerRadius - math.abs(dx);
            var v = CornerRadius - math.abs(dy);
            var arc = math.max(u, v) < CornerBend;
            var length = math.sqrt((u - CornerBend) * (u - CornerBend) + (v - CornerBend) * (v - CornerBend));
            var radial = 1 - CornerBend / math.max(0.0001f, length);
            var nx = math.select(math.select(u, math.max(0, u - CornerArm), u > v), (u - CornerBend) * radial, arc);
            var ny = math.select(math.select(v, math.max(0, v - CornerArm), v >= u), (v - CornerBend) * radial, arc);
            var distance = math.sqrt(nx * nx + ny * ny);
            var inverse = -1 / math.max(distance, 0.75f);
            var width = CornerWidth * (1 - 0.13f * math.saturate(math.abs(u - v) / CornerArm));
            return Surface(x, y, (distance - width) / _point, nx * inverse * math.sign(dx), ny * inverse * math.sign(dy), 1, false);
        }

        private uint4 Round(float4 x, float y)
        {
            var dx = (x - _size.x / 2) * _point;
            var dy = (y - _size.y / 2) * _point;
            var length = math.sqrt(dx * dx + dy * dy);
            var from = length - _paint.Round.x;
            var distance = math.abs(from);
            // The way out of the roll. Along its middle there is none.
            var way = from / (math.max(length, 0.0001f) * math.max(distance, 0.75f));
            return Surface(x, y, (distance - _paint.Round.y) / _point, dx * way, dy * way, 1, false);
        }

        private uint4 Surface(float4 x, float y, float4 distance, float4 wayX, float4 wayY, float4 rim, bool4 hidden)
        {
            var cover = math.saturate(0.5f - distance);
            var inside = float4x3.zero;
            if (math.any(cover > 0))
            {
                var (rest, over) = _paint.Light(math.max(0, -distance * _point), wayX, wayY);
                rest = math.lerp(1, rest, rim);
                inside = Lit(x, y, rest, over * new float4x3(rim, rim, rim));
                cover = math.select(cover, 0, hidden);
                if (math.all(cover >= 1))
                {
                    return Pack(Grained(inside, x, y), 1);
                }
            }
            var under = _paint.Outside(math.max(0, distance * _point), wayX, wayY) * new float4x4(rim, rim, rim, rim);
            return math.select(Blend(inside, cover, under), Pack(Grained(inside, x, y), 1), cover >= 1);
        }

        private float4x3 Lit(float4 x, float y, float4 rest, in float4x3 over)
        {
            return _paint.Broad(x * _point, y * _point) * new float4x3(rest, rest, rest) + over;
        }

        // The face over the shadow, which is colour times alpha, in linear light.
        private static uint4 Blend(in float4x3 face, float4 cover, in float4x4 under)
        {
            var rest = 1 - cover;
            var alpha = cover + under.c3 * rest;
            if (math.all(alpha <= 0.0001f))
            {
                return 0;
            }
            var share = 1 / math.max(alpha, 0.0001f);
            var seen = new float4x3(Gamma((Linear(face.c0) * cover + under.c0 * rest) * share), Gamma((Linear(face.c1) * cover + under.c1 * rest) * share),
                Gamma((Linear(face.c2) * cover + under.c2 * rest) * share));
            return math.select(Pack(seen, alpha), 0, alpha <= 0.0001f);
        }

        // Less than one step of 255, so that long fades have no bands.
        private float4x3 Grained(in float4x3 colour, float4 x, float y)
        {
            var grain = _grain ? (math.frac(52.9829189f * math.frac(0.06711056f * x + 0.00583715f * y)) - 0.5f) / 255 : 0;
            return new float4x3(colour.c0 + grain, colour.c1 + grain, colour.c2 + grain);
        }

        private static uint4 Pack(in float4x3 colour, float4 alpha)
        {
            return Byte(colour.c0) | Byte(colour.c1) << 8 | Byte(colour.c2) << 16 | Byte(alpha) << 24;
        }

        private static uint4 Byte(float4 share) => (uint4)(math.saturate(share) * 255 + 0.5f);

        private static float4 Linear(float4 c)
        {
            return math.select(math.pow((math.max(c, 0) + 0.055f) / 1.055f, 2.4f), c / 12.92f, c <= 0.04045f);
        }

        private static float4 Gamma(float4 c)
        {
            return math.select(1.055f * math.pow(math.max(c, 0), 1 / 2.4f) - 0.055f, 12.92f * c, c <= 0.0031308f);
        }
    }
}
