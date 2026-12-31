using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // Clay with a tab on top of its element, which runs from a place on to the right end. It is measured from the lower left corner, with
    // up as up. All corners are true circles of the one radius that the element has: three of its own, two of the tab, and the inner
    // curve between them. While a tab is lower than it will be, both curves at its left are smaller by the same share.
    internal readonly struct FaceShape : IEquatable<FaceShape>
    {
        // Between the two curves at the left of a whole tab, in points.
        internal const float Upright = 2;

        internal readonly float Start;
        internal readonly float Rise;

        internal FaceShape(float start, float rise)
        {
            (Start, Rise) = (start, rise);
        }

        internal float Bend(float corner) => corner * Mathf.Clamp01(Rise / (2 * corner + Upright));

        public bool Equals(FaceShape other) => Start == other.Start && Rise == other.Rise;

        // How far a point is outside the edge, negative inside, and the way straight out.
        internal float Edge(Vector2 body, float corner, Vector2 at, out Vector2 way)
        {
            var (bend, top) = (Bend(corner), body.y + Rise);
            if (at.x < Start - bend)
            {
                return Further(Corner(-at.x, at.y - body.y, corner, -1, 1, out var above), above,
                    Corner(-at.x, -at.y, corner, -1, -1, out var below), below, out way);
            }
            var right = Corner(at.x - body.x, at.y - top, corner, 1, 1, out var ahead);
            if (at.y > body.y + bend)
            {
                return Further(Corner(Start - at.x, at.y - top, bend, -1, 1, out var behind), behind, right, ahead, out way);
            }
            // Beside the inner curve, whose middle is outside.
            var inner = new Vector2(Start - bend, body.y + bend) - at;
            var length = inner.magnitude;
            var edge = Further(right, ahead, Corner(at.x - body.x, -at.y, corner, 1, -1, out var under), under, out way);
            return Further(edge, way, bend - length, length > 0 ? inner / length : new Vector2(-1, 1).normalized, out way);
        }

        // Of two edges that a face lies inside of, the nearer one counts.
        private static float Further(float one, Vector2 oneWay, float other, Vector2 otherWay, out Vector2 way)
        {
            way = one > other ? oneWay : otherWay;
            return Mathf.Max(one, other);
        }

        // Past two straight edges that meet in a round corner.
        private static float Corner(float across, float up, float round, float toSide, float toTop, out Vector2 way)
        {
            var past = new Vector2(across + round, up + round);
            if (past.x > 0 && past.y > 0)
            {
                var length = past.magnitude;
                way = new Vector2(past.x * toSide, past.y * toTop) / length;
                return length - round;
            }
            way = past.x > past.y ? new Vector2(toSide, 0) : new Vector2(0, toTop);
            return Mathf.Max(past.x, past.y) - round;
        }

        // As one line, for the moment in which there is no picture yet.
        internal void Outline(Painter2D painter, Vector2 body, float corner)
        {
            var bend = Bend(corner);
            painter.BeginPath();
            painter.MoveTo(new Vector2(0, body.y - corner));
            painter.ArcTo(Vector2.zero, new Vector2(corner, 0), corner);
            if (Rise > 0)
            {
                painter.ArcTo(new Vector2(Start, 0), new Vector2(Start, -Rise), bend);
                painter.ArcTo(new Vector2(Start, -Rise), new Vector2(body.x, -Rise), bend);
            }
            painter.ArcTo(new Vector2(body.x, -Rise), body, corner);
            painter.ArcTo(body, new Vector2(0, body.y), corner);
            painter.ArcTo(new Vector2(0, body.y), Vector2.zero, corner);
            painter.ClosePath();
        }
    }

    // Draws such a face with the one picture that its kind has for every size. Light and shadow at an edge depend only on how far away
    // it is and where it faces, so a curve of any radius, also one that bends inwards, finds its pixels at a corner of that picture.
    internal static partial class FacePictures
    {
        // Between two lines of the mesh around the curves at the left of a tab, in points. The curve then is off by 0.05 at most.
        private const float Mesh = 3;
        // A face is cut into this many parts each way: its rims and what is between them.
        private const int Parts = 3;
        private const int CellIndices = 6;

        private static Vertex[] _points = new Vertex[1024];
        private static float[] _edges = new float[1024];

        private static void Lay(MeshGenerationContext context, Picture picture, FaceShape shape, Vector2 element, float corner, float scale)
        {
            using var _ = Meshing.Auto();
            // Whole pixels, as any other face.
            var body = new Vector2(Mathf.Round(element.x * scale), Mathf.Round(element.y * scale)) / scale;
            var rise = Mathf.Round(shape.Rise * scale) / scale;
            shape = new FaceShape(shape.Start, rise);
            var hull = body + rise * Vector2.up;
            var (left, right, over) = (picture.Room.Left / scale, body.x + picture.Room.Right / scale, hull.y + picture.Room.Top / scale);
            var under = -picture.Room.Bottom / scale;
            if (rise <= 0)
            {
                Part(body, Rect.MinMaxRect(-left, under, right, over));
                return;
            }
            var from = new Vector2(Mathf.Min(shape.Start - shape.Bend(corner), shape.Start - left), body.y - corner);
            var to = new Vector2(shape.Start + corner, over);
            if (body.x - corner < to.x)
            {
                // Too narrow for a straight run between the curves.
                to.x = right;
            }
            Part(body, Rect.MinMaxRect(-left, under, from.x, over));
            Part(body, Rect.MinMaxRect(from.x, under, right, from.y));
            if (to.x < right)
            {
                Part(hull, Rect.MinMaxRect(to.x, from.y, right, over));
            }
            Curves(context, picture, shape, body, element.y, corner, scale, from, to);

            // What lies in an area of a plain face of this size, both from the lower left corner.
            void Part(Vector2 size, Rect area)
            {
                Cut(picture, new Layout(picture.Kind, size, picture.Corners, scale), Vector2.one);
                float page = picture.Page.width;
                for (var row = 0; row < Parts; row++)
                {
                    for (var column = 0; column < Parts; column++)
                    {
                        var (x, nextX) = (Mathf.Max(area.xMin, ToX[column] / scale), Mathf.Min(area.xMax, ToX[column + 1] / scale));
                        var (y, nextY) = (Mathf.Max(size.y - area.yMax, ToY[row] / scale), Mathf.Min(size.y - area.yMin, ToY[row + 1] / scale));
                        if (nextX > x && nextY > y)
                        {
                            var cut = Rect.MinMaxRect(picture.At.x + From(ToX, FromX, column, x), picture.At.y + From(ToY, FromY, row, y),
                                picture.At.x + From(ToX, FromX, column, nextX), picture.At.y + From(ToY, FromY, row, nextY));
                            Stamp(context, picture.Page, Rect.MinMaxRect(x, element.y - size.y + y, nextX, element.y - size.y + nextY),
                                new Rect(cut.position / page, cut.size / page), Color.white);
                        }
                    }
                }
            }

            float From(float[] cuts, float[] pixels, int part, float at)
            {
                return Mathf.Lerp(pixels[part], pixels[part + 1], Mathf.InverseLerp(cuts[part], cuts[part + 1], at * scale));
            }
        }

        private static void Curves(MeshGenerationContext context, Picture picture, FaceShape shape, Vector2 body, float bottom, float corner, float scale, Vector2 from, Vector2 to)
        {
            var (wide, high) = (Mathf.CeilToInt((to.x - from.x) / Mesh) + 1, Mathf.CeilToInt((to.y - from.y) / Mesh) + 1);
            if (_points.Length < wide * high)
            {
                (_points, _edges) = (new Vertex[wide * high], new float[wide * high]);
            }
            var (round, page) = (corner * scale, (float)picture.Page.width);
            var (near, far) = (new Vector2(picture.Room.Left, picture.Room.Top) + round * Vector2.one,
                new Vector2(picture.Room.Left, picture.Room.Top) + (Vector2)picture.Layout.Held - round * Vector2.one);
            var last = new Vector2(picture.At.width, picture.At.height) - 0.5f * Vector2.one;
            for (var i = 0; i < wide * high; i++)
            {
                var at = new Vector2(Mathf.Lerp(from.x, to.x, i % wide / (wide - 1f)), Mathf.Lerp(from.y, to.y, i / wide / (high - 1f)));
                var edge = shape.Edge(body, corner, at, out var way);
                var pixel = new Vector2(way.x < 0 ? near.x : far.x, way.y > 0 ? near.y : far.y)
                    + Mathf.Max(0, round + edge * scale) * new Vector2(way.x, -way.y);
                pixel = Vector2.Max(0.5f * Vector2.one, Vector2.Min(last, pixel));
                _edges[i] = edge;
                _points[i] = new Vertex
                {
                    position = new Vector3(at.x, bottom - at.y, Vertex.nearZ), tint = Color.white,
                    uv = new Vector2((picture.At.x + pixel.x) / page, 1 - (picture.At.y + pixel.y) / page)
                };
            }
            var cells = 0;
            for (var i = 0; i < (wide - 1) * (high - 1); i++)
            {
                cells += IsSeen(i) ? 1 : 0;
            }
            var mesh = context.Allocate(wide * high, CellIndices * cells, picture.Page);
            for (var i = 0; i < wide * high; i++)
            {
                mesh.SetNextVertex(_points[i]);
            }
            for (var i = 0; i < (wide - 1) * (high - 1); i++)
            {
                if (IsSeen(i))
                {
                    var (lower, upper) = (First(i), First(i) + wide);
                    Cell(mesh, upper, lower);
                }
            }

            int First(int cell) => cell / (wide - 1) * wide + cell % (wide - 1);

            // No shadow reaches farther than the inner curve is round.
            bool IsSeen(int cell)
            {
                var first = First(cell);
                return Mathf.Min(Mathf.Min(_edges[first], _edges[first + 1]), Mathf.Min(_edges[first + wide], _edges[first + wide + 1])) < corner;
            }
        }
    }
}
