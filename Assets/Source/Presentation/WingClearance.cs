using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // Follows every panel from folded to open under sunlight from all around the orbit. Steep mounts whip the panels
    // round within a fraction of a degree, so fixed steps would miss that. Instead, a range of poses is done once the
    // panel is farther from everything than it can move within the range. Otherwise the range is split.
    internal struct WingClearance
    {
        // Ranges that move a panel less than this are not split again.
        private const float Finest = 0.05f;
        private const float Quarter = math.PI / 2;

        internal ClayField Field;
        internal FixedList512Bytes<ClayPiece> Wings;

        internal readonly bool Blocked()
        {
            for (var i = 0; i < 2 * Wings.Length; i++)
            {
                if (HitsShip(new Stack(Wings[i / 2], i), i / 2))
                {
                    return true;
                }
            }
            for (var i = 0; i < 2 * Wings.Length; i++)
            {
                for (var j = 2 * (i / 2 + 1); j < 2 * Wings.Length; j++)
                {
                    if (Tangles(new Stack(Wings[i / 2], i), new Stack(Wings[j / 2], j)))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private readonly bool HitsShip(in Stack stack, int wing)
        {
            var room = Distance(stack.Hinge, wing);
            var leaves = 0;
            for (var i = 0; i < SolarLeaf.Count; i++)
            {
                leaves |= Stack.Reach(i) > room ? 1 << i : 0;
            }
            var ranges = Start(leaves, stack.Level, stack.Level);
            while (ranges.Length > 0)
            {
                var range = Pop(ref ranges);
                var drift = stack.Drift(range);
                var pose = stack.At(range.Middle);
                var open = 0;
                for (var i = 0; i < SolarLeaf.Count; i++)
                {
                    if ((range.Open >> i & 1) == 0)
                    {
                        continue;
                    }
                    var travel = Stack.Travel(i, drift);
                    var gap = Clearance(stack.Leaf(i, pose), wing, math.csum(travel));
                    if (gap < 0)
                    {
                        return true;
                    }
                    open |= Unsettled(gap, travel) ? 1 << i : 0;
                }
                Split(ref ranges, range, open, drift);
            }
            return false;
        }

        private static bool Tangles(in Stack a, in Stack b)
        {
            var apart = math.distance(a.Hinge, b.Hinge);
            var pairs = 0;
            for (var i = 0; i < SolarLeaf.Count * SolarLeaf.Count; i++)
            {
                pairs |= Stack.Reach(i / SolarLeaf.Count) + Stack.Reach(i % SolarLeaf.Count) > apart ? 1 << i : 0;
            }
            var ranges = Start(pairs, a.Level, b.Level);
            while (ranges.Length > 0)
            {
                var range = Pop(ref ranges);
                var driftA = a.Drift(range);
                var driftB = b.Drift(range);
                var poseA = a.At(range.Middle);
                var poseB = b.At(range.Middle);
                var open = 0;
                for (var i = 0; i < SolarLeaf.Count * SolarLeaf.Count; i++)
                {
                    if ((range.Open >> i & 1) == 0)
                    {
                        continue;
                    }
                    var travel = Stack.Travel(i / SolarLeaf.Count, driftA) + Stack.Travel(i % SolarLeaf.Count, driftB);
                    var gap = Clearance(a.Leaf(i / SolarLeaf.Count, poseA), b.Leaf(i % SolarLeaf.Count, poseB),
                        math.csum(travel));
                    if (gap < 0)
                    {
                        return true;
                    }
                    open |= Unsettled(gap, travel) ? 1 << i : 0;
                }
                Split(ref ranges, range, open, driftA + driftB);
            }
            return false;
        }

        // The stack ignores the Sun until it starts to tilt. After that, cut the orbit where either tilt turns around.
        private static FixedList4096Bytes<Range> Start(int open, float first, float second)
        {
            var ranges = new FixedList4096Bytes<Range>();
            if (open == 0)
            {
                return ranges;
            }
            ranges.Add(new Range { Deployment = new float2(0, SolarAim.TiltStart), Sun = first, Open = open });
            var offset = math.fmod(math.fmod(second - first, Quarter) + Quarter, Quarter);
            for (var i = 0; i < 4; i++)
            {
                var start = first + i * Quarter;
                var range = new Range { Deployment = new float2(SolarAim.TiltStart, 1), Open = open };
                range.Sun = new float2(start + offset, start + Quarter);
                ranges.Add(range);
                if (offset > 0)
                {
                    range.Sun = new float2(start, start + offset);
                    ranges.Add(range);
                }
            }
            return ranges;
        }

        private static Range Pop(ref FixedList4096Bytes<Range> ranges)
        {
            var range = ranges[^1];
            ranges.Length--;
            return range;
        }

        private static bool Unsettled(float gap, float2 travel)
        {
            var total = math.csum(travel);
            return gap < total && total > Finest;
        }

        // Halve whichever of the two moves the panels more.
        private static void Split(ref FixedList4096Bytes<Range> ranges, in Range range, int open, float3 drift)
        {
            if (open == 0)
            {
                return;
            }
            var travel = Stack.Travel(SolarLeaf.Count - 1, drift);
            var low = range;
            var high = range;
            low.Open = high.Open = open;
            if (travel.x >= travel.y)
            {
                low.Deployment.y = high.Deployment.x = range.Middle.x;
            }
            else
            {
                low.Sun.y = high.Sun.x = range.Middle.y;
            }
            ranges.Add(low);
            ranges.Add(high);
        }

        private readonly float Clearance(in ClayPiece leaf, int wing, float enough)
        {
            var gap = Distance(leaf.Center, wing) - math.length(SolarLeaf.Size.xz);
            if (gap > enough)
            {
                return gap;
            }
            gap = float.MaxValue;
            for (var i = 0; i < 15 && gap >= 0; i++)
            {
                gap = math.min(gap, Distance(Sample(leaf, i), wing));
            }
            return gap;
        }

        private static float Clearance(in ClayPiece a, in ClayPiece b, float enough)
        {
            var gap = math.distance(a.Center, b.Center) - 2 * math.length(SolarLeaf.Size);
            if (gap > enough)
            {
                return gap;
            }
            gap = float.MaxValue;
            for (var i = 0; i < 15 && gap >= 0; i++)
            {
                gap = math.min(gap, ClayPiece.RoundedBlock(a.Local(Sample(b, i)), SolarLeaf.Size, 0));
                gap = math.min(gap, ClayPiece.RoundedBlock(b.Local(Sample(a, i)), SolarLeaf.Size, 0));
            }
            return gap;
        }

        // Three rows of five points over the middle of the panel, out to its edges.
        private static float3 Sample(in ClayPiece leaf, int index)
        {
            var place = new float3(0.5f * (index % 5 - 2), 0, index / 5 - 1);
            return leaf.Center + math.rotate(leaf.Rotation, place * SolarLeaf.Size);
        }

        // To everything that stays put, except the wing's own arms.
        private readonly float Distance(float3 point, int wing)
        {
            var distance = math.min(math.min(Field.Distance(point), ShipSolid.DeckBounds.Distance(point)),
                math.min(ShipSolid.FinBounds.Distance(point), ShipSolid.AntennaBounds.Distance(point)));
            for (var i = 0; i < Wings.Length; i++)
            {
                if (i != wing)
                {
                    distance = math.min(distance, ShipSolid.Spar(Wings[i], 1).Distance(point));
                    distance = math.min(distance, ShipSolid.Spar(Wings[i], -1).Distance(point));
                }
            }
            return distance;
        }

        // Poses still to check, as low and high deployment and Sun angle, with one bit for each open panel or pair.
        private struct Range
        {
            internal float2 Deployment;
            internal float2 Sun;
            internal int Open;

            internal readonly float2 Middle => new(math.csum(Deployment) / 2, math.csum(Sun) / 2);
        }

        private struct Pose
        {
            internal float Deployment;
            internal quaternion Tilt;
        }

        // The four pleats on one side, which turn about a shared hinge.
        private readonly struct Stack
        {
            // Closest that a mount may come to lying exactly in the Sun's path, where the panels flip in no time.
            private const float Flip = 0.001f;

            internal readonly float3 Hinge;
            internal readonly quaternion Mount;
            // Sun angle at which the panels tilt least. They tilt most half a turn later.
            internal readonly float Level;

            internal Stack(in ClayPiece wing, int side)
            {
                var turn = quaternion.RotateY((side & 1) == 0 ? 0 : math.PI);
                Hinge = wing.Center + math.rotate(math.mul(wing.Rotation, turn), new float3(0, 0, ShipClay.HingeDistance));
                Mount = math.mul(wing.Rotation, turn);
                var pole = math.rotate(math.conjugate(Mount), math.up());
                if (math.abs(pole.y) < Flip)
                {
                    var axis = math.normalize(math.cross(math.up(), pole));
                    Mount = math.mul(Mount, quaternion.AxisAngle(axis, 2 * Flip));
                }
                var up = math.rotate(Mount, math.up());
                Level = math.atan2(up.x, up.z);
            }

            internal static float Reach(int leaf)
            {
                return math.length(new float2(Length(leaf) + SolarLeaf.Size.z, SolarLeaf.Size.x));
            }

            // Farthest that the panel moves from the middle of a range, through unfolding and through sunlight.
            internal static float2 Travel(int leaf, float3 drift)
            {
                return new float2((Length(leaf) + SolarLeaf.Size.z) * drift.x + Reach(leaf) * drift.y, Reach(leaf) * drift.z);
            }

            // Angles turned from the middle of a range: at the folds, by the tilt's share and by the Sun.
            internal float3 Drift(in Range range)
            {
                var middle = range.Middle;
                var fold = SolarLeaf.FoldAngle(middle.x);
                var folding = math.max(SolarLeaf.FoldAngle(range.Deployment.x) - fold,
                    fold - SolarLeaf.FoldAngle(range.Deployment.y));
                var low = SolarAim.TiltShare(range.Deployment.x);
                var high = SolarAim.TiltShare(range.Deployment.y);
                if (high == 0)
                {
                    return new float3(folding, 0, 0);
                }
                var share = SolarAim.TiltShare(middle.x);
                var light = Light(middle.y);
                var from = Light(range.Sun.x);
                var to = Light(range.Sun.y);
                var tilt = Lean(light);
                // Between the cuts both the tilt and its heading only ever change one way.
                var least = low * math.min(Lean(from), Lean(to));
                var most = high * math.max(Lean(from), Lean(to));
                var sharing = math.max(high - share, share - low) * tilt;
                var leaning = math.max(most - share * tilt, share * tilt - least);
                var heading = math.max(Between(light.xz, from.xz), Between(light.xz, to.xz));
                var total = leaning + 2 * math.sin(math.min(most, math.PI) / 2) * heading;
                return new float3(folding, sharing, math.max(0, total - sharing));
            }

            internal Pose At(float2 moment)
            {
                return new Pose { Deployment = moment.x, Tilt = SolarAim.Tilt(Light(moment.y), moment.x) };
            }

            internal ClayPiece Leaf(int index, in Pose pose)
            {
                var place = new SolarLeaf { Index = index, Pitch = SolarLeaf.DefaultPitch }.Pose(pose.Deployment, pose.Tilt);
                return new ClayPiece
                {
                    Center = Hinge + math.rotate(Mount, place.Position), Rotation = math.mul(Mount, place.Rotation)
                };
            }

            private static float Length(int leaf)
            {
                return SolarLeaf.DefaultPitch * (leaf + 0.5f);
            }

            private static float Lean(float3 light)
            {
                return math.acos(math.clamp(light.y, -1, 1));
            }

            private static float Between(float2 a, float2 b)
            {
                return math.abs(math.atan2(a.x * b.y - a.y * b.x, math.dot(a, b)));
            }

            private float3 Light(float angle)
            {
                math.sincos(angle, out var x, out var z);
                return math.rotate(math.conjugate(Mount), new float3(x, 0, z));
            }
        }
    }
}
