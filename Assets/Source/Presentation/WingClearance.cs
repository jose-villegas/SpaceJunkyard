using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // Follows every panel from folded to open under sunlight from all around the orbit. Steep mounts whip the panels
    // round within a fraction of a degree, so fixed steps would miss that. Instead, a range of poses is done once the
    // panel is farther from everything than it can move within the range. Otherwise the range is split.
    // Each stack against the ship, then each pair of stacks, is a task of its own that may run on any thread.
    internal struct WingClearance
    {
        // Ranges that move a panel less than this are not split again.
        private const float Finest = 0.05f;
        private const float Quarter = math.PI / 2;
        // Allows for rounding when stacks are compared as a whole.
        private const float Touch = 0.001f;

        // A point in a panel that hits the ship. Means something only once Hits found one.
        internal float3 Contact;
        internal ClayField Field;
        internal FixedList4096Bytes<ClayPiece> Wings;
        // Distance calculations so far. Unlike time, this is the same on every device.
        internal int Work;

        // Every stack, then every pair of stacks on different wings.
        internal readonly int Tasks
        {
            get
            {
                var stacks = 2 * Wings.Length;
                var tasks = stacks;
                for (var i = 0; i < stacks; i++)
                {
                    tasks += stacks - 2 * (i / 2 + 1);
                }
                return tasks;
            }
        }

        internal bool Blocked()
        {
            for (var task = 0; task < Tasks; task++)
            {
                if (Blocks(task))
                {
                    return true;
                }
            }
            return false;
        }

        // Whether this task finds panels that hit something. Adds what it took to the work.
        internal bool Blocks(int task)
        {
            var stacks = 2 * Wings.Length;
            if (task < stacks)
            {
                return HitsShip(new Stack(Wings[task / 2], task), task / 2);
            }
            task -= stacks;
            for (var i = 0; i < stacks; i++)
            {
                var first = 2 * (i / 2 + 1);
                if (task < stacks - first)
                {
                    var j = first + task;
                    return Tangles(new Stack(Wings[i / 2], i), new Stack(Wings[j / 2], j));
                }
                task -= stacks - first;
            }
            return false;
        }

        private bool HitsShip(in Stack stack, int wing)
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
                    var travel = math.csum(Stack.Travel(i, drift));
                    var gap = Clearance(stack.Leaf(i, pose), wing, travel);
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

        // Whether the panels on one side hit the ship or the arms of other wings. The first half of Blocked, for that side.
        internal bool Hits(int side)
        {
            return HitsShip(new Stack(Wings[side / 2], side), side / 2);
        }

        private bool Tangles(in Stack a, in Stack b)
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
                var unlike = a.Unlike(b, range);
                var turn = driftA.y + driftA.z;
                Work++;
                if (StayApart(a, b, range, poseA, turn, unlike.x))
                {
                    continue;
                }
                var open = 0;
                for (var i = 0; i < SolarLeaf.Count * SolarLeaf.Count; i++)
                {
                    if ((range.Open >> i & 1) == 0)
                    {
                        continue;
                    }
                    var travel = Travel(i / SolarLeaf.Count, i % SolarLeaf.Count, driftA, driftB, apart, unlike);
                    var gap = Clearance(a.Leaf(i / SolarLeaf.Count, poseA), b.Leaf(i % SolarLeaf.Count, poseB), travel);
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

        private static bool Unsettled(float gap, float travel)
        {
            return gap < travel && travel > Finest;
        }

        // Farthest that a panel of the second stack moves as seen from a panel of the first.
        private static float Travel(int i, int j, float3 driftA, float3 driftB, float apart, float2 unlike)
        {
            var separate = math.csum(Stack.Travel(i, driftA) + Stack.Travel(j, driftB));
            // Both stacks unfold and follow the Sun together, so the second mostly just circles the first. Neighbouring
            // pleats also fold against each other.
            var circling = apart * math.csum(driftA) + unlike.y * Stack.Reach(j);
            var folding = 2 * (unlike.x * Stack.Reach(j) + SolarLeaf.DefaultPitch * math.abs(i - j) +
                ((i ^ j) & 1) * math.length(SolarLeaf.Size.yz));
            return math.min(separate, circling + driftA.x * folding);
        }

        // True if the stacks stay side by side, or one above the other, through the whole range. Side by side, the
        // folds do not matter.
        private static bool StayApart(in Stack a, in Stack b, in Range range, in Pose pose, float turn, float unlike)
        {
            var across = b.Hinge - a.Hinge;
            var local = math.abs(math.rotate(math.conjugate(math.mul(a.Mount, pose.Tilt)), across));
            var slack = Touch + unlike * (Stack.Reach(SolarLeaf.Count - 1) + SolarLeaf.Size.y);
            var height = SolarLeaf.Size.z * math.sin(SolarLeaf.FoldAngle(range.Deployment.x)) + SolarLeaf.Size.y;
            return Least(local.x, local.yz, turn) > 2 * SolarLeaf.Size.x + slack ||
                Least(local.y, local.xz, turn) > 2 * height + slack;
        }

        // Shortest that the first side of a triangle gets when its slope turns this far either way.
        private static float Least(float along, float2 rest, float turn)
        {
            var slope = math.atan2(math.length(rest), along) + turn;
            return math.length(new float3(along, rest)) * math.cos(math.min(slope, Quarter));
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

        // Halves the panel until each piece is clear, or too small to matter. Zero if the range has to be split anyway.
        private float Clearance(in ClayPiece leaf, int wing, float enough)
        {
            var half = SolarLeaf.Size.xz - SolarLeaf.Size.y;
            // In the last ranges only contact counts.
            var last = enough <= Finest;
            var clear = last ? 0 : enough;
            Work++;
            var middle = Distance(leaf.Center, wing);
            var gap = middle - math.length(half);
            if (gap > clear || middle < clear)
            {
                Contact = leaf.Center;
                return middle < 0 ? middle : math.max(gap, 0);
            }
            var smallest = math.max(Finest, 1.5f * enough);
            // Middle and half size of each piece. Three side by side are almost square. The middle one has been looked at
            // already, so it comes last.
            half.x /= 3;
            var open = new FixedList512Bytes<float4>();
            open.Add(new float4(0, 0, half));
            open.Add(new float4(-2 * half.x, 0, half));
            open.Add(new float4(2 * half.x, 0, half));
            gap = float.MaxValue;
            while (open.Length > 0)
            {
                var piece = open[^1];
                open.Length--;
                Work++;
                var point = leaf.Center + math.rotate(leaf.Rotation, new float3(piece.x, 0, piece.y));
                var distance = Distance(point, wing);
                var radius = math.length(piece.zw);
                if (distance < 0)
                {
                    Contact = point;
                    return distance;
                }
                if (distance - radius > clear)
                {
                    gap = math.min(gap, distance - radius);
                    continue;
                }
                if (!last && (distance < enough || radius < smallest))
                {
                    return 0;
                }
                if (radius >= smallest)
                {
                    var step = piece.z >= piece.w ? new float2(piece.z / 2, 0) : new float2(0, piece.w / 2);
                    open.Add(new float4(piece.xy - step, piece.zw - step));
                    open.Add(new float4(piece.xy + step, piece.zw - step));
                }
            }
            return gap;
        }

        private float Clearance(in ClayPiece a, in ClayPiece b, float enough)
        {
            Work++;
            var gap = math.distance(a.Center, b.Center) - 2 * math.length(SolarLeaf.Size);
            if (gap > enough)
            {
                return gap;
            }
            // Most panels have a face that the other stays in front of, which settles it without sampling.
            Work += 2;
            gap = math.max(InFront(a, b), InFront(b, a));
            if (gap > 0)
            {
                return gap;
            }
            gap = float.MaxValue;
            for (var i = 0; i < 15 && gap >= 0; i++)
            {
                Work += 2;
                gap = math.min(gap, ClayPiece.RoundedBlock(a.Local(Sample(b, i)), SolarLeaf.Size, 0));
                gap = math.min(gap, ClayPiece.RoundedBlock(b.Local(Sample(a, i)), SolarLeaf.Size, 0));
            }
            return gap;
        }

        // Farthest that one panel lies in front of any face of the other. Negative if it reaches behind them all.
        private static float InFront(in ClayPiece panel, in ClayPiece other)
        {
            var turn = new float3x3(math.mul(math.conjugate(panel.Rotation), other.Rotation));
            var reach = math.abs(turn.c0) * SolarLeaf.Size.x + math.abs(turn.c1) * SolarLeaf.Size.y +
                math.abs(turn.c2) * SolarLeaf.Size.z;
            return math.cmax(math.abs(panel.Local(other.Center)) - SolarLeaf.Size - reach);
        }

        // Three rows of five points over the middle of the panel, out to its edges.
        private static float3 Sample(in ClayPiece leaf, int index)
        {
            var place = new float3(0.5f * (index % 5 - 2), 0, index / 5 - 1);
            return leaf.Center + math.rotate(leaf.Rotation, place * SolarLeaf.Size);
        }

        // From a panel around this point to everything that stays put, except the wing's own arms. Panels have a round rim
        // as thick as they are. The roomy boxes leave space for that already.
        private readonly float Distance(float3 point, int wing)
        {
            var boxes = math.min(ShipSolid.DeckBounds.Distance(point),
                math.min(ShipSolid.FinBounds.Distance(point), ShipSolid.AntennaBounds.Distance(point)));
            var distance = Field.Distance(point);
            for (var i = 0; i < Wings.Length; i++)
            {
                if (i != wing)
                {
                    distance = math.min(distance, ShipSolid.Spar(Wings[i], 1).Distance(point));
                    distance = math.min(distance, ShipSolid.Spar(Wings[i], -1).Distance(point));
                }
            }
            return math.min(distance - SolarLeaf.Size.y, boxes);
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

            // Most that the tilted stacks can differ in rotation at any one moment in the range, and most that this
            // difference can change from the middle of the range.
            internal float2 Unlike(in Stack other, in Range range)
            {
                var turn = math.mul(math.conjugate(Mount), other.Mount).value;
                var apart = 2 * math.atan2(math.length(turn.xyz), math.abs(turn.w));
                var share = SolarAim.TiltShare(range.Deployment.y);
                if (share == 0)
                {
                    return new float2(apart, 0);
                }
                var leans = new float2(Lean(Light(range.Sun.x)), Lean(Light(range.Sun.y)));
                var most = math.cmax(leans);
                var steep = math.cmin(math.sin(leans)) - apart;
                if (steep <= 0)
                {
                    // Too close to straight up or down, the two may tilt towards opposite sides.
                    return math.PI * new float2(1, 2);
                }
                var heading = math.asin(math.sin(apart) / (steep + apart));
                var unlike = apart * (1 + share) + 2 * math.sin(share * most / 2) * heading;
                // Both turn at speeds that depend smoothly on their mounts, so the speeds differ by at most the angle
                // between the mounts times the steepest slope. The slope grows as the light nears straight up or down.
                var slope = 1 / steep;
                var middle = range.Middle;
                var shared = SolarAim.TiltShare(middle.x);
                var sharing = math.max(share - shared, shared - SolarAim.TiltShare(range.Deployment.x));
                var change = (1 + math.PI * slope) * sharing +
                    slope * (3 * share + 3 + 5 * slope) * (range.Sun.y - middle.y);
                return new float2(unlike, math.min(2 * unlike, apart * change));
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
