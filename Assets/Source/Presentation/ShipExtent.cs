using SpaceJunkyard.Tools.Camera;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;

namespace SpaceJunkyard.Presentation
{
    // How far the selected ship's rendered parts reach from its centre, for the flight camera. Zero without a ship.
    internal struct ShipExtent : IComponentData
    {
        public Entity Ship;
        public float Radius;
    }

    [UpdateInGroup(typeof(TransformSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(LocalToWorldSystem))]
    [UpdateBefore(typeof(CameraTrackerSystem))]
    internal partial struct ShipExtentSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.EntityManager.CreateSingleton<ShipExtent>();
            state.RequireForUpdate<ShipSelection>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.HasSingleton<RefitBay>())
            {
                // The yard covers the flight. The first frame back measures the refitted ship.
                return;
            }
            var ship = SystemAPI.GetSingleton<ShipSelection>().Resolve(state.EntityManager);
            var extent = new ShipExtent { Ship = ship };
            if (ship != Entity.Null)
            {
                // Read on this thread, for the camera that moves before the frame is drawn.
                state.CompleteDependency();
                extent.Radius = Measure(ref state, ship);
            }
            SystemAPI.SetSingleton(extent);
        }

        // Flames grow and shrink with every burn, so they do not count. Unfolding wings do.
        private float Measure(ref SystemState state, Entity ship)
        {
            var transforms = SystemAPI.GetComponentLookup<LocalToWorld>(true);
            var bounds = SystemAPI.GetComponentLookup<RenderBounds>(true);
            var hidden = SystemAPI.GetComponentLookup<Disabled>(true);
            var children = SystemAPI.GetBufferLookup<Child>(true);
            var toShip = math.inverse(transforms[ship].Value);
            var flames = new NativeList<Entity>(4, Allocator.Temp);
            if (SystemAPI.GetBufferLookup<ExhaustPlume>(true).TryGetBuffer(ship, out var plumes))
            {
                foreach (var plume in plumes)
                {
                    flames.Add(plume.Flame);
                }
            }
            var open = new NativeList<Entity>(32, Allocator.Temp);
            open.Add(ship);
            var radius = 0f;
            while (open.Length > 0)
            {
                var entity = open[open.Length - 1];
                open.RemoveAt(open.Length - 1);
                if (flames.Contains(entity) || hidden.HasComponent(entity))
                {
                    continue;
                }
                if (bounds.TryGetComponent(entity, out var box) && transforms.TryGetComponent(entity, out var world))
                {
                    radius = math.max(radius, Farthest(math.mul(toShip, world.Value), box.Value));
                }
                if (children.TryGetBuffer(entity, out var below))
                {
                    open.AddRange(below.Reinterpret<Entity>().AsNativeArray());
                }
            }
            return radius;
        }

        // The corners of the part's own box, which turn with it, stay closer than those of a box around it in the ship.
        private static float Farthest(float4x4 toShip, AABB box)
        {
            var farthest = 0f;
            for (var corner = 0; corner < 8; corner++)
            {
                var side = new float3(corner & 1, (corner >> 1) & 1, (corner >> 2) & 1) * 2 - 1;
                farthest = math.max(farthest, math.lengthsq(math.transform(toShip, box.Center + side * box.Extents)));
            }
            return math.sqrt(farthest);
        }
    }
}
