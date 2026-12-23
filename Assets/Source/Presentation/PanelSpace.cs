using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // Finds the side of a set of wings whose panels hit something, or are about to, and the space that they pass through
    // from folded to open under sunlight from all around. Whether they hit is up to WingClearance, as at launch. The space
    // is a coarse map, which only tells what is close to it and what to draw: every open panel starts at the hinge, so it
    // is enough to know how far they ever reach in each direction.
    [BurstCompile]
    internal struct PanelSpace : IJob
    {
        // The directions lie on a square map, folded like an octahedron, with this many cells along each side.
        internal const int Cells = 48;
        internal const int Nodes = Cells + 1;
        internal const int Count = Nodes * Nodes;
        // Clay this close to the space is about to touch it. The boosters of the first ship stay just beyond.
        internal const float Close = 0.12f;
        // Maps kept for wings that are mounted at different angles.
        internal const int Slots = 8;
        // Distance calculations after which a look goes on another time, and what stands for making one map. The last side
        // it began is always finished.
        internal const int Enough = 30000;
        private const int Mapping = 20000;
        // No panel gets farther from its hinge.
        private const float Farthest = 3.5f;
        private const int Suns = 128;
        private const int Moments = 40;
        // Radius of the clay that is marked around a contact which the map has little or nothing of, and the farthest
        // clay that belongs to one.
        private const float Patch = 0.25f;
        private const float Beside = 0.6f;
        // Two for every set of wings that fits the list.
        private const int Sides = 256;

        // What one step of a look does. Hits are quick to rule out, so they come before how close the space is.
        private enum Step
        {
            Both,
            Hit,
            Near,
            None
        }

        internal struct Point
        {
            // From the hinge, turned like the mount.
            internal float3 Place;
            internal float3 Normal;
            // How much farther from the clay than the closest point.
            internal float Beyond;
        }

        internal struct Finding
        {
            // Two for each set of wings, or -1 if nothing comes close to any.
            internal int Side;
            internal bool Inside;
            // Where the look goes on, or -1 once it is done.
            internal int Next;
            internal int Work;
            internal int Steps;
            // The surface and the map were drawn in this run, or earlier in this look.
            internal bool Fresh;
            internal bool Drawn;
            // A round place to mark besides what lies inside the map, seen like the space. Its radius can be zero.
            internal float4 Spot;
            // Tells the maps apart.
            internal float3 Pole;
            internal float Gap;
            internal float3 Contact;
        }

        internal ClayField Clay;
        internal FixedList4096Bytes<ClayPiece> Wings;
        // The set of wings or the piece of clay in hand, or -1. With neither, looks for whatever the launch check found.
        internal int HeldWing;
        internal int HeldPiece;
        // Looked at first, so that the picture does not jump between sides. Can be -1.
        internal int Shown;
        // Where to go on, or zero for a new look.
        internal int Next;
        // A contact was shown, so no side has waited yet.
        internal bool Anew;
        // A contact shows, so there is time to look for others.
        internal bool Marked;
        // One map after another. Kept between runs, like the direction that the Sun circles around as each map's mount sees
        // it, on which nothing but the map depends, and when it was last used.
        internal NativeArray<float> Reach;
        internal NativeArray<float4> Poles;
        // Only for making a map.
        internal NativeArray<float> Before;
        internal NativeReference<Finding> Found;
        internal NativeArray<Point> Surface;
        internal NativeArray<half> Map;
        // The steps of this look, and for each side how many looks have begun since it had its turn.
        private NativeArray<int2> _steps;
        private NativeArray<int> _waited;

        internal PanelSpace(Allocator allocator) : this()
        {
            HeldWing = HeldPiece = Shown = -1;
            Reach = new NativeArray<float>(Slots * Count, allocator);
            Poles = new NativeArray<float4>(Slots, allocator);
            Before = new NativeArray<float>(Count, allocator);
            Found = new NativeReference<Finding>(allocator);
            Surface = new NativeArray<Point>(Count, allocator);
            Map = new NativeArray<half>(Count, allocator);
            _steps = new NativeArray<int2>(2 * Sides, allocator);
            _waited = new NativeArray<int>(Sides, allocator);
        }

        // Once this job is done with them, without waiting for it.
        internal void Dispose(JobHandle job)
        {
            Reach.Dispose(job);
            Poles.Dispose(job);
            Before.Dispose(job);
            Found.Dispose(job);
            Surface.Dispose(job);
            Map.Dispose(job);
            _steps.Dispose(job);
            _waited.Dispose(job);
        }

        public void Execute()
        {
            var front = 0;
            var found = Next > 0 ? Found.Value : new Finding { Side = -1, Gap = Close, Steps = Plan(out front) };
            found.Work = 0;
            found.Fresh = false;
            var next = Next;
            // A new look always comes to a side that waited, however much the ones in front of it cost.
            for (; next < found.Steps && !found.Inside && (found.Work < Enough || (Next == 0 && next <= front)); next++)
            {
                if (_steps[next].y != (int)Step.None)
                {
                    Judge(_steps[next].x, (Step)_steps[next].y, ref found);
                }
            }
            if (!Marked && Next == 0 && found.Inside && next <= front && front < found.Steps && (HeldWing >= 0 || HeldPiece >= 0))
            {
                Pass(_steps[front].x, ref found);
            }
            found.Next = found.Inside || next == found.Steps ? -1 : next;
            if (found.Next < 0 && !found.Inside)
            {
                // Every side had its turn.
                Wait(true);
            }
            // Before the end only what is shown already, or would be the first to show.
            if (found.Side >= 0 && (found.Next < 0 || (!found.Drawn && (Shown < 0 || Shown == found.Side))))
            {
                Draw(ref found);
                found.Fresh = found.Drawn = true;
            }
            Found.Value = found;
        }

        // The hinge on one side and how the panels there are turned.
        internal static RigidTransform Mount(in ClayPiece wing, int side)
        {
            var turn = math.mul(wing.Rotation, quaternion.RotateY((side & 1) == 0 ? 0 : math.PI));
            return new RigidTransform(turn, wing.Center + math.rotate(turn, new float3(0, 0, ShipClay.HingeDistance)));
        }

        // The side that shows and the one closest to the part in hand get all their steps first. A look about a part that
        // never rests is soon dropped for a newer one, so after these two comes the side that waited the longest. Each has
        // its turn after at most as many looks as there are sides within reach.
        private int Plan(out int front)
        {
            Wait(Anew);
            var order = Order(out front);
            var steps = 0;
            var full = HeldPiece < 0 ? order.Length : front;
            for (var i = 0; i < order.Length; i++)
            {
                _steps[steps++] = new int2((int)order[i].z, (int)(i < full ? Step.Both : Step.Hit));
            }
            for (var i = full; i < order.Length; i++)
            {
                _steps[steps++] = new int2((int)order[i].z, (int)Step.Near);
            }
            return steps;
        }

        private void Wait(bool over)
        {
            for (var i = 0; i < Sides; i++)
            {
                _waited[i] = over ? 0 : _waited[i] + 1;
            }
        }

        // The sides that the part in hand can reach, or all of them. Each comes after how long it waited and how far it is.
        // Counts those that are in front whether they waited or not.
        private readonly FixedList4096Bytes<float3> Order(out int front)
        {
            var order = new FixedList4096Bytes<float3>();
            var closest = new float2(float.MaxValue, -1);
            var first = math.max(2 * HeldWing, 0);
            var end = HeldWing < 0 ? 2 * Wings.Length : first + 2;
            for (var side = first; side < end; side++)
            {
                var far = 0f;
                if (HeldPiece >= 0)
                {
                    var piece = Clay.Pieces[HeldPiece];
                    far = piece.Distance(Mount(Wings[side / 2], side).pos) - Clay.Margin(piece);
                    if (far > Farthest + Close)
                    {
                        continue;
                    }
                    closest = far < closest.x ? new float2(far, side) : closest;
                }
                order.Add(new float3(_waited[side], far, side));
            }
            front = 0;
            for (var i = 0; i < order.Length; i++)
            {
                var next = order[i];
                if (next.z == Shown || next.z == closest.y)
                {
                    next.x = next.z == Shown ? float.PositiveInfinity : float.MaxValue;
                    front++;
                }
                var at = i;
                for (; at > 0 && (order[at - 1].x < next.x || (order[at - 1].x == next.x && order[at - 1].y > next.y)); at--)
                {
                    order[at] = order[at - 1];
                }
                order[at] = next;
            }
            return order;
        }

        private void Judge(int side, Step step, ref Finding found)
        {
            var mount = Mount(Wings[side / 2], side);
            // Only what is near makes a difference, down to the last bit.
            var clay = Clay.Near(mount.pos, Farthest);
            var rest = Clay;
            if (HeldPiece >= 0)
            {
                rest.Pieces.RemoveAt(HeldPiece);
                rest = rest.Near(mount.pos, Farthest);
            }
            var contact = float3.zero;
            var hits = step != Step.Near && Hits(clay, side, ref found, out contact);
            var gap = float.MaxValue;
            _waited[side] = step == Step.Near ? _waited[side] : 0;
            if (hits && HeldPiece >= 0 && Hits(rest, side, ref found, out _))
            {
                // Another part is in the way there already.
                gap = Gap(clay, rest, mount, ref found);
                hits = gap < Close;
                Skip(side, found.Steps);
            }
            else if (!hits && step != Step.Hit && (HeldWing >= 0 || HeldPiece >= 0))
            {
                // After a refusal only the hit matters.
                gap = Gap(clay, rest, mount, ref found);
            }
            if (hits)
            {
                (found.Side, found.Inside, found.Contact) = (side, true, contact);
            }
            else if (gap < found.Gap)
            {
                (found.Side, found.Gap) = (side, gap);
            }
        }

        // A hit ended the look before the side that waited the longest had its turn. It has it now, because the answer may be
        // dropped. If it is hit too it keeps its place, to show as soon as the other one is clear.
        private void Pass(int side, ref Finding found)
        {
            var waited = _waited[side];
            var other = new Finding { Side = -1, Gap = Close, Steps = found.Steps };
            Judge(side, Step.Hit, ref other);
            found.Work += other.Work;
            _waited[side] = other.Inside ? waited : 0;
        }

        // How close this side is has been measured already.
        private void Skip(int side, int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                if (_steps[i].x == side && _steps[i].y == (int)Step.Near)
                {
                    _steps[i] = new int2(side, (int)Step.None);
                }
            }
        }

        // What the launch check says about this side.
        private readonly bool Hits(in ClayField clay, int side, ref Finding found, out float3 contact)
        {
            var clearance = new WingClearance { Field = clay };
            for (var i = 0; i < Wings.Length; i++)
            {
                clearance.Wings.Add(Wings[i]);
            }
            var hits = clearance.Hits(side);
            contact = clearance.Contact;
            found.Work += clearance.Work;
            return hits;
        }

        // How close the space comes to the clay, or only to what the piece in hand adds, its seams included.
        private float Gap(ClayField clay, ClayField rest, in RigidTransform mount, ref Finding found)
        {
            var map = Measure(mount.rot, ref found);
            var closest = float.MaxValue;
            for (var i = 0; i < Count; i++)
            {
                var point = math.transform(mount, Direction(i % Nodes, i / Nodes) * Reach[map + i]);
                var gap = math.max(HeldPiece < 0 ? Distance(clay, point) : clay.Distance(point), 0);
                if (gap < math.min(closest, Close) && (HeldPiece < 0 || rest.Distance(point) > gap + ClayField.Rounding))
                {
                    closest = gap;
                }
            }
            found.Work += Count;
            return closest;
        }

        internal static float3 Direction(int x, int y)
        {
            var at = new float2(x, y) * 2 / Cells - 1;
            var up = 1 - math.csum(math.abs(at));
            at = up < 0 ? (1 - math.abs(at.yx)) * Sign(at) : at;
            return math.normalize(new float3(at.x, up, at.y));
        }

        private static int Node(float3 direction)
        {
            direction /= math.csum(math.abs(direction));
            var at = direction.y < 0 ? (1 - math.abs(direction.zx)) * Sign(direction.xz) : direction.xz;
            var node = (int2)math.round((at + 1) / 2 * Cells);
            return node.y * Nodes + node.x;
        }

        // Past the edge the map goes on at the mirrored place on the same edge.
        private static int Fold(int x, int y)
        {
            if (x < 0 || x > Cells)
            {
                x = x < 0 ? -x : 2 * Cells - x;
                y = Cells - y;
            }
            if (y < 0 || y > Cells)
            {
                y = y < 0 ? -y : 2 * Cells - y;
                x = Cells - x;
            }
            return y * Nodes + x;
        }

        private static float2 Sign(float2 value)
        {
            return math.select(-1f, 1f, value >= 0);
        }

        // Where the map for this mount begins. Without one, tries every moment of unfolding under every Sun, and notes the
        // farthest point in each direction, in place of the map that was not used for the longest time.
        private int Measure(quaternion mount, ref Finding found)
        {
            var pole = math.rotate(math.conjugate(mount), math.up());
            var oldest = 0;
            var now = 0f;
            for (var i = 0; i < Slots; i++)
            {
                now = math.max(now, Poles[i].w + 1);
                oldest = Poles[i].w < Poles[oldest].w ? i : oldest;
            }
            for (var i = 0; i < Slots; i++)
            {
                if (math.all(math.abs(pole - Poles[i].xyz) < 0.001f))
                {
                    Poles[i] = new float4(Poles[i].xyz, now);
                    return i * Count;
                }
            }
            Poles[oldest] = new float4(pole, now);
            found.Work += Mapping;
            var map = Reach.GetSubArray(oldest * Count, Count);
            for (var i = 0; i < Count; i++)
            {
                map[i] = SolarLeaf.Size.y;
            }
            for (var i = 0; i <= Moments; i++)
            {
                var deployment = (float)i / Moments;
                var suns = deployment <= SolarAim.TiltStart ? 1 : Suns;
                for (var j = 0; j < suns; j++)
                {
                    math.sincos(2 * math.PI * j / suns, out var x, out var z);
                    var light = math.rotate(math.conjugate(mount), new float3(x, 0, z));
                    var tilt = SolarAim.Tilt(light, deployment);
                    for (var leaf = 0; leaf < SolarLeaf.Count; leaf++)
                    {
                        Note(map, new SolarLeaf { Index = leaf, Pitch = SolarLeaf.DefaultPitch }.Pose(deployment, tilt));
                    }
                }
            }
            for (var x = 0; x <= Cells; x++)
            {
                Join(map, x, 0, Cells - x, 0);
                Join(map, x, Cells, Cells - x, Cells);
                Join(map, 0, x, 0, Cells - x);
                Join(map, Cells, x, Cells, Cells - x);
            }
            Smooth(map, true);
            Smooth(map, false);
            return oldest * Count;
        }

        private static void Note(NativeArray<float> map, in Unity.Transforms.LocalTransform leaf)
        {
            for (var i = 0; i < 45; i++)
            {
                var corner = new float3(i % 9 / 4f - 1, (i & 1) * 2 - 1, i / 9 / 2f - 1);
                var point = leaf.Position + math.rotate(leaf.Rotation, corner * SolarLeaf.Size);
                var node = Node(point);
                map[node] = math.max(map[node], math.length(point));
            }
        }

        // Two places on the edge of the map that are the same direction.
        private static void Join(NativeArray<float> map, int x, int y, int otherX, int otherY)
        {
            var (a, b) = (y * Nodes + x, otherY * Nodes + otherX);
            map[a] = map[b] = math.max(map[a], map[b]);
        }

        // Fills the gaps that the samples left, or rounds off the steps.
        private void Smooth(NativeArray<float> map, bool fill)
        {
            Before.CopyFrom(map);
            for (var i = 0; i < Count; i++)
            {
                var (x, y) = (i % Nodes, i / Nodes);
                var sides = new float4(Before[Fold(x - 1, y)], Before[Fold(x + 1, y)], Before[Fold(x, y - 1)], Before[Fold(x, y + 1)]);
                map[i] = fill ? math.max(Before[i], math.csum(sides) / 4) : (Before[i] + math.csum(sides) / 4) / 2;
            }
        }

        private void Draw(ref Finding found)
        {
            var mount = Mount(Wings[found.Side / 2], found.Side);
            var map = Measure(mount.rot, ref found);
            found.Pole = math.rotate(math.conjugate(mount.rot), math.up());
            // The space shows around the part in hand, or around the whole ship.
            var clay = HeldPiece < 0 ? Clay.Near(mount.pos, Farthest) : ClayField.Lone(Clay.Pieces[HeldPiece]);
            var closest = float.MaxValue;
            var deepest = float.MaxValue;
            for (var i = 0; i < Count; i++)
            {
                var (x, y) = (i % Nodes, i / Nodes);
                var place = Direction(x, y) * Reach[map + i];
                var normal = math.cross(Place(map, x, y + 1) - Place(map, x, y - 1), Place(map, x + 1, y) - Place(map, x - 1, y));
                var point = math.transform(mount, place);
                deepest = math.min(deepest, clay.Distance(point));
                var beyond = math.max(0, Distance(clay, point));
                closest = math.min(closest, beyond);
                Surface[i] = new Point
                {
                    Place = place, Beyond = beyond,
                    Normal = math.normalizesafe(math.dot(normal, place) < 0 ? -normal : normal, math.up())
                };
                Map[i] = (half)Reach[map + i];
            }
            for (var i = 0; i < Count; i++)
            {
                var point = Surface[i];
                point.Beyond -= closest;
                Surface[i] = point;
            }
            found.Work += Count;
            found.Spot = 0;
            if (found.Inside)
            {
                // Every hit gets a mark, however slight. It shrinks to nothing as the map takes over.
                var beside = math.abs(Clay.Distance(found.Contact));
                var radius = beside < Beside ? (beside + Patch) * (1 - math.smoothstep(0.05f, 0.15f, -deepest)) : 0;
                found.Spot = new float4(math.transform(math.inverse(mount), found.Contact), radius);
            }
        }

        private readonly float3 Place(int map, int x, int y)
        {
            var node = Fold(x, y);
            return Direction(node % Nodes, node / Nodes) * Reach[map + node];
        }

        // With the hull come the details on it.
        private static float Distance(ClayField clay, float3 point)
        {
            var distance = clay.Distance(point);
            return clay.HasHull
                ? math.min(distance, math.min(ShipSolid.DeckBounds.Distance(point),
                    math.min(ShipSolid.FinBounds.Distance(point), ShipSolid.AntennaBounds.Distance(point))))
                : distance;
        }
    }
}
