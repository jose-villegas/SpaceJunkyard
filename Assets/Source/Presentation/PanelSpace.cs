using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // The space that the panels on one side of a set of wings pass through, from folded to open and under sunlight from
    // all around. Every open panel starts at the hinge, so it is enough to know how far they ever reach in each
    // direction. This is for showing the space. Whether a ship may launch is up to WingClearance.
    [BurstCompile]
    internal struct PanelSpace : IJob
    {
        // The directions lie on a square map, folded like an octahedron, with this many cells along each side.
        internal const int Cells = 48;
        internal const int Nodes = Cells + 1;
        // Clay this close to the space is about to touch it. The boosters of the first ship stay just beyond.
        internal const float Close = 0.12f;
        // Farthest that a panel gets from its hinge.
        private const float Farthest = 3.5f;
        // The map is coarse, so clay has to be a little way in to count as inside.
        internal const float Slack = 0.05f;
        private const int Suns = 128;
        private const int Moments = 40;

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
        }

        internal ClayField Clay;
        internal FixedList4096Bytes<ClayPiece> Wings;
        // The set of wings in hand, or -1 to look at all of them.
        internal int Held;
        // Kept between runs, with the direction that the Sun circles around as the mount sees it. Nothing else matters.
        internal NativeArray<float> Reach;
        internal NativeReference<float3> Pole;
        internal NativeReference<Finding> Found;
        internal NativeArray<Point> Surface;
        internal NativeArray<half> Map;

        public void Execute()
        {
            var found = new Finding { Side = -1 };
            var least = Close;
            var first = Held < 0 ? 0 : 2 * Held;
            var end = Held < 0 ? 2 * Wings.Length : first + 2;
            for (var side = first; side < end && !found.Inside; side++)
            {
                var mount = Mount(Wings[side / 2], side);
                if (Distance(mount.pos) > Farthest + Close)
                {
                    continue;
                }
                Measure(mount.rot);
                var gap = Gap(mount);
                if (gap < least)
                {
                    least = gap;
                    found = new Finding { Side = side, Inside = gap < 0 };
                }
            }
            Found.Value = found;
            if (found.Side >= 0)
            {
                var mount = Mount(Wings[found.Side / 2], found.Side);
                Measure(mount.rot);
                Draw(mount);
            }
        }

        // The hinge on one side and how the panels there are turned.
        internal static RigidTransform Mount(in ClayPiece wing, int side)
        {
            var turn = math.mul(wing.Rotation, quaternion.RotateY((side & 1) == 0 ? 0 : math.PI));
            return new RigidTransform(turn, wing.Center + math.rotate(turn, new float3(0, 0, ShipClay.HingeDistance)));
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

        // Tries every moment of unfolding under every Sun, and notes the farthest point in each direction.
        private void Measure(quaternion mount)
        {
            var pole = math.rotate(math.conjugate(mount), math.up());
            if (math.all(math.abs(pole - Pole.Value) < 0.001f))
            {
                return;
            }
            Pole.Value = pole;
            for (var i = 0; i < Reach.Length; i++)
            {
                Reach[i] = SolarLeaf.Size.y;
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
                        Note(new SolarLeaf { Index = leaf, Pitch = SolarLeaf.DefaultPitch }.Pose(deployment, tilt));
                    }
                }
            }
            for (var x = 0; x <= Cells; x++)
            {
                Join(x, 0, Cells - x, 0);
                Join(x, Cells, Cells - x, Cells);
                Join(0, x, 0, Cells - x);
                Join(Cells, x, Cells, Cells - x);
            }
            Smooth(true);
            Smooth(false);
        }

        private void Note(in Unity.Transforms.LocalTransform leaf)
        {
            for (var i = 0; i < 45; i++)
            {
                var corner = new float3(i % 9 / 4f - 1, (i & 1) * 2 - 1, i / 9 / 2f - 1);
                var point = leaf.Position + math.rotate(leaf.Rotation, corner * SolarLeaf.Size);
                var node = Node(point);
                Reach[node] = math.max(Reach[node], math.length(point));
            }
        }

        // Two places on the edge of the map that are the same direction.
        private void Join(int x, int y, int otherX, int otherY)
        {
            var (a, b) = (y * Nodes + x, otherY * Nodes + otherX);
            Reach[a] = Reach[b] = math.max(Reach[a], Reach[b]);
        }

        // Fills the gaps that the samples left, or rounds off the steps.
        private void Smooth(bool fill)
        {
            var before = new NativeArray<float>(Reach, Allocator.Temp);
            for (var i = 0; i < Reach.Length; i++)
            {
                var (x, y) = (i % Nodes, i / Nodes);
                var sides = new float4(before[Fold(x - 1, y)], before[Fold(x + 1, y)], before[Fold(x, y - 1)], before[Fold(x, y + 1)]);
                Reach[i] = fill ? math.max(before[i], math.csum(sides) / 4) : (before[i] + math.csum(sides) / 4) / 2;
            }
        }

        // How close the clay comes to the space, or how deep it is inside as a negative number. Steps outwards along
        // each direction, as far as there is nothing in the way.
        private float Gap(in RigidTransform mount)
        {
            var closest = float.MaxValue;
            var deepest = 0f;
            for (var i = 0; i < Reach.Length; i++)
            {
                var direction = math.rotate(mount.rot, Direction(i % Nodes, i / Nodes));
                var reach = Reach[i];
                for (var along = 0f; ;)
                {
                    var gap = Distance(mount.pos + direction * along);
                    closest = math.min(closest, math.max(gap, 0));
                    if (gap <= 0)
                    {
                        deepest = math.max(deepest, reach - along);
                    }
                    if (gap <= 0 || along >= reach)
                    {
                        break;
                    }
                    along = math.min(reach, along + math.max(gap, 0.04f));
                }
            }
            return deepest > Slack ? -deepest : closest;
        }

        private void Draw(in RigidTransform mount)
        {
            var closest = float.MaxValue;
            for (var i = 0; i < Reach.Length; i++)
            {
                var (x, y) = (i % Nodes, i / Nodes);
                var place = Direction(x, y) * Reach[i];
                var normal = math.cross(Place(x, y + 1) - Place(x, y - 1), Place(x + 1, y) - Place(x - 1, y));
                var beyond = math.max(0, Distance(math.transform(mount, place)));
                closest = math.min(closest, beyond);
                Surface[i] = new Point
                {
                    Place = place, Beyond = beyond,
                    Normal = math.normalizesafe(math.dot(normal, place) < 0 ? -normal : normal, math.up())
                };
                Map[i] = (half)Reach[i];
            }
            for (var i = 0; i < Surface.Length; i++)
            {
                var point = Surface[i];
                point.Beyond -= closest;
                Surface[i] = point;
            }
        }

        private float3 Place(int x, int y)
        {
            var node = Fold(x, y);
            return Direction(node % Nodes, node / Nodes) * Reach[node];
        }

        // With the hull come the details on it.
        private float Distance(float3 point)
        {
            var distance = Clay.Distance(point);
            return Clay.HasHull
                ? math.min(distance, math.min(ShipSolid.DeckBounds.Distance(point),
                    math.min(ShipSolid.FinBounds.Distance(point), ShipSolid.AntennaBounds.Distance(point))))
                : distance;
        }
    }
}
