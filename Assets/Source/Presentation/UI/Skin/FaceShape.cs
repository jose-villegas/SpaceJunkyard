using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // Clay with a tab on top of its element, which runs from a place on to the right end. It is measured from the lower left corner, with
    // up as up. All curves are true circles of the one radius that the element has: three corners of its own, and at the left of the tab
    // two that meet above its start. While the tab is low they only turn less, so the edge has no step at any height.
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

        // How far a tab may rise that is only so wide, or its left curve would run into its right corner.
        internal static float Highest(float width, float corner)
        {
            var side = Mathf.Clamp01(width / corner - 1);
            return 2 * corner * (1 - Mathf.Sqrt(1 - side * side)) + Mathf.Clamp(width - 2 * corner, 0, Upright);
        }

        // How far each of the two curves goes sideways from where they meet, and up.
        private Vector2 Curve(float corner)
        {
            var up = Mathf.Min(Rise / 2, corner);
            return new Vector2(Mathf.Sqrt(up * (2 * corner - up)), up);
        }

        public bool Equals(FaceShape other) => Start == other.Start && Rise == other.Rise;

        // How far a point is outside the edge, negative inside, and the way straight out.
        internal float Edge(Vector2 body, float corner, Vector2 at, out Vector2 way)
        {
            var (reach, top) = (Curve(corner).x, body.y + Rise);
            // The middles of the curve that bends inwards, which is outside, and of the one that bends outwards.
            var (inner, outer) = (new Vector2(Start - reach, body.y + corner), new Vector2(Start + reach, top - corner));
            if (at.x <= inner.x)
            {
                return Further(Corner(-at.x, at.y - body.y, corner, -1, 1, out var above), above,
                    Corner(-at.x, -at.y, corner, -1, -1, out var below), below, out way);
            }
            var right = Further(Corner(at.x - body.x, at.y - top, corner, 1, 1, out var ahead), ahead,
                Corner(at.x - body.x, -at.y, corner, 1, -1, out var under), under, out way);
            if (at.x >= outer.x)
            {
                return right;
            }
            var (line, past) = (outer - inner, at - inner);
            if (at.y > inner.y && at.y < outer.y)
            {
                return Further(right, way, Start - at.x, Vector2.left, out way);
            }
            // Both curves meet on the line between their middles.
            var isOuter = line.x * past.y > line.y * past.x;
            var from = isOuter ? at - outer : inner - at;
            var length = from.magnitude;
            return Further(right, way, isOuter ? length - corner : corner - length, length > 0 ? from / length : new Vector2(-1, 1).normalized, out way);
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

        // The line along which both curves of a tab meet runs from this far before its start, below, to as far behind it, above.
        internal float Cross(float corner)
        {
            var curve = Curve(corner);
            return curve.x - corner * curve.y / curve.x;
        }

        // As one line, for the moment in which there is no picture yet.
        internal void Outline(Painter2D painter, Vector2 body, float corner)
        {
            painter.BeginPath();
            painter.MoveTo(new Vector2(0, body.y - corner));
            painter.ArcTo(Vector2.zero, new Vector2(corner, 0), corner);
            if (Rise > 0)
            {
                var cross = Cross(corner);
                painter.ArcTo(new Vector2(Start - cross, 0), new Vector2(Start + cross, -Rise), corner);
                painter.ArcTo(new Vector2(Start + cross, -Rise), new Vector2(body.x, -Rise), corner);
            }
            painter.ArcTo(new Vector2(body.x, -Rise), body, corner);
            painter.ArcTo(body, new Vector2(0, body.y), corner);
            painter.ArcTo(new Vector2(0, body.y), Vector2.zero, corner);
            painter.ClosePath();
        }
    }
}
