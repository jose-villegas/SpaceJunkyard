using System;
using System.Numerics;

namespace SpaceJunkyard.Presentation
{
    internal readonly struct LabelBox
    {
        private static readonly Vector2[] Sides =
        {
            new(1, 0), new(-1, 0), new(0, -1), new(0, 1),
            new(1, -1), new(-1, -1), new(1, 1), new(-1, 1)
        };

        internal readonly Vector2 Center;
        internal readonly Vector2 Half;

        internal static ReadOnlySpan<Vector2> Around => Sides;

        internal LabelBox(Vector2 center, Vector2 size)
        {
            Center = center;
            Half = size / 2;
        }

        internal bool Same(LabelBox other) => Center == other.Center && Half == other.Half;

        internal bool Overlaps(LabelBox other, float gap = 0)
        {
            var space = Vector2.Abs(Center - other.Center) - Half - other.Half;
            return space.X < gap && space.Y < gap;
        }

        internal bool Fits(LabelBox other)
        {
            var reach = Vector2.Abs(Center - other.Center) + other.Half;
            return reach.X <= Half.X && reach.Y <= Half.Y;
        }

        // When the ship covers an apsis, keep the part of its leader up to the ship's near edge.
        internal Vector2 StopBefore(Vector2 start, Vector2 end)
        {
            if (!Crosses(start, end, 3))
            {
                return end;
            }
            var outside = Vector2.Abs(start - Center) - Half - new Vector2(3);
            var travel = Vector2.Max(Vector2.Abs(end - start), new Vector2(0.0001f));
            var entry = outside / travel;
            return Vector2.Lerp(start, end, Math.Clamp(Math.Max(entry.X, entry.Y), 0, 1));
        }

        internal bool Crosses(Vector2 start, Vector2 end, float gap)
        {
            // Separate on either box axis, then the segment's normal. This also handles a point.
            var half = (end - start) * 0.5f;
            var delta = Vector2.Abs(start + half - Center);
            var radius = Half + new Vector2(gap);
            if (delta.X > radius.X + Math.Abs(half.X) || delta.Y > radius.Y + Math.Abs(half.Y))
            {
                return false;
            }
            var normal = new Vector2(-half.Y, half.X);
            return Math.Abs(Vector2.Dot(start - Center, normal)) <= Vector2.Dot(radius, Vector2.Abs(normal));
        }
    }

    internal readonly struct LabelPointer
    {
        internal const float Radius = 14;
        internal readonly Vector2 Point;
        internal readonly Vector2 Direction;
        internal readonly bool Slashed;

        internal LabelPointer(Vector2 point, Vector2 direction, bool slashed)
        {
            Point = point;
            Direction = direction;
            Slashed = slashed;
        }
    }

    // Camera coordinates: right, down, forward. Screen distances and focal length are in panel points.
    internal readonly ref struct LabelView
    {
        private readonly Vector2 _center;
        private readonly float _focal;
        private readonly float _usualDepth;
        private readonly ReadOnlySpan<LabelBox> _panels;
        private readonly ReadOnlySpan<LabelBox> _protected;
        private readonly ReadOnlySpan<(Vector3 Center, float Radius)> _balls;
        internal readonly LabelBox Sky;

        internal LabelView(LabelBox sky, Vector2 center, float focal, float usualDepth,
            ReadOnlySpan<LabelBox> panels, ReadOnlySpan<LabelBox> protect,
            ReadOnlySpan<(Vector3 Center, float Radius)> balls)
        {
            Sky = sky;
            _center = center;
            _focal = focal;
            _usualDepth = usualDepth;
            _panels = panels;
            _protected = protect;
            _balls = balls;
        }

        internal float Scale(float depth)
        {
            return Math.Clamp(_usualDepth / depth, 11f / 13, 16f / 13);
        }

        internal bool Clear(LabelBox box, float gap)
        {
            return Sky.Fits(box) && ClearOf(box, _panels, gap) && ClearOf(box, _protected, gap);
        }

        internal bool CanPointTo(LabelSeat seat) => ClearLine(_panels, seat.Bead, seat.Mark);

        internal bool ClearTip(Vector2 start, Vector2 end) => ClearLine(_protected, start, end) && ClearLine(_panels, start, end);

        internal static bool ClearLine(ReadOnlySpan<LabelBox> panels, Vector2 start, Vector2 end)
        {
            foreach (var panel in panels)
            {
                if (panel.Crosses(start, end, 1))
                {
                    return false;
                }
            }
            return true;
        }

        internal bool Covers(Vector3 center, float radius, Vector2 mark, float padding)
        {
            if (center.Z <= 0)
            {
                return false;
            }
            var at = Project(center);
            var focal = MathF.Sqrt(_focal * _focal + Vector2.DistanceSquared(at, _center));
            var reach = padding + radius * focal / Math.Max(0.001f, center.Z - radius);
            return Vector2.DistanceSquared(at, mark) <= reach * reach;
        }

        internal bool Visible(Vector3 point, out Vector2 mark, out int blocker)
        {
            blocker = -1;
            mark = Project(point);
            if (point.Z <= 0)
            {
                return false;
            }
            blocker = FirstHit(point);
            var middle = new LabelBox(mark, default);
            return blocker < 0 && Sky.Fits(middle) && ClearOf(middle, _panels, 0);
        }

        internal LabelPointer? Pointer(Vector3 point, Vector2 mark, int blocker)
        {
            if (blocker >= 0 && TryLimb(point, blocker, out var limb) && FitsPointer(limb.Point))
            {
                return limb;
            }
            var direction = Unit(point.Z > 0 ? mark - Sky.Center : new Vector2(point.X, point.Y));
            var reach = Sky.Half - new Vector2(LabelPointer.Radius);
            var limit = Vector2.Abs(reach / direction);
            // A side panel can be the edge of the free sky. Stay on the ray back towards the middle.
            var edge = Math.Min(limit.X, limit.Y);
            for (var distance = edge; distance > 0; distance -= 6)
            {
                var at = Sky.Center + direction * distance;
                if (FitsPointer(at))
                {
                    return Arrow(at);
                }
            }
            // The ship can fill the gap on this ray. Slide along a free edge.
            var nearest = float.PositiveInfinity;
            var where = default(Vector2);
            var aim = point.Z > 0 && Sky.Fits(new LabelBox(mark, default)) ? mark : Sky.Center + direction * edge;
            FindEdge(_panels, direction, aim, ref nearest, ref where);
            FindEdge(_protected, direction, aim, ref nearest, ref where);
            if (float.IsPositiveInfinity(nearest))
            {
                return null;
            }
            return Arrow(where);

            // The free spot can be farther from the middle than the target behind a panel.
            LabelPointer Arrow(Vector2 at) => new(at, point.Z > 0 ? Unit(mark - at) : direction, blocker >= 0);
        }

        private void FindEdge(ReadOnlySpan<LabelBox> boxes, Vector2 direction, Vector2 aim,
            ref float nearest, ref Vector2 where)
        {
            foreach (var box in boxes)
            {
                var half = box.Half + new Vector2(LabelPointer.Radius + 7);
                // On a compact phone every corner can be under another panel or beyond the screen.
                foreach (var side in LabelBox.Around)
                {
                    var at = box.Center + half * side;
                    var cost = Vector2.DistanceSquared(at, aim);
                    // Prefer the target's half of the sky unless the fleet and map fill it.
                    if (Vector2.Dot(at - Sky.Center, direction) <= 0)
                    {
                        cost += 4 * Sky.Half.LengthSquared();
                    }
                    if (cost < nearest && FitsPointer(at))
                    {
                        nearest = cost;
                        where = at;
                    }
                }
            }
        }

        private static bool ClearOf(LabelBox box, ReadOnlySpan<LabelBox> others, float gap)
        {
            foreach (var other in others)
            {
                if (box.Overlaps(other, gap))
                {
                    return false;
                }
            }
            return true;
        }

        private static Vector2 Unit(Vector2 direction)
        {
            return direction.LengthSquared() > 0 ? Vector2.Normalize(direction) : Vector2.UnitX;
        }

        internal Vector2 Project(Vector3 point)
        {
            return _center + new Vector2(point.X, point.Y) * (_focal / Math.Max(0.0001f, point.Z));
        }

        private bool FitsPointer(Vector2 point)
        {
            return Clear(new LabelBox(point, new Vector2(2 * LabelPointer.Radius)), 6);
        }

        private int FirstHit(Vector3 point)
        {
            var distance = point.Length();
            var ray = point / distance;
            var first = -1;
            for (var i = 0; i < _balls.Length; i++)
            {
                var (center, radius) = _balls[i];
                var along = Vector3.Dot(center, ray);
                var chord = radius * radius - (center - along * ray).LengthSquared();
                if (chord <= 0)
                {
                    continue;
                }
                var half = MathF.Sqrt(chord);
                if (along + half > 0 && along - half < distance)
                {
                    first = i;
                    distance = along - half;
                }
            }
            return first;
        }

        private bool TryLimb(Vector3 point, int blocker, out LabelPointer pointer)
        {
            pointer = default;
            var (center, radius) = _balls[blocker];
            if (center.Z <= 0 || center.LengthSquared() <= radius * radius)
            {
                return false;
            }
            // Project the tangent in the plane through the eye, the centre and the hidden mark.
            var axis = Vector3.Normalize(center);
            var across = point - Vector3.Dot(point, axis) * axis;
            var side = across.LengthSquared() > 1e-8f ? across : Vector3.Cross(Vector3.UnitY, axis);
            var tangent = axis * MathF.Sqrt(center.LengthSquared() - radius * radius) + Vector3.Normalize(side) * radius;
            if (tangent.Z <= 0)
            {
                return false;
            }
            var edge = Project(tangent);
            var outward = Unit(edge - Project(center));
            pointer = new LabelPointer(edge + outward * (LabelPointer.Radius + 6), -outward, true);
            return true;
        }
    }
}
