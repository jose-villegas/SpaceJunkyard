using System;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation
{
    // Lets a design from the yard replace the authored clay of this ship.
    internal sealed class ClayShipAuthoring : MonoBehaviour
    {
        [SerializeField, Tooltip("Scale and heading for blueprint poses.")] private Transform _frame;
        [SerializeField, Tooltip("Removed when a design arrives.")] private Transform[] _replaced = Array.Empty<Transform>();
        [SerializeField] private GameObject _shell;
        [SerializeField] private GameObject _wings;
        [SerializeField] private GameObject _plume;
        [SerializeField, Tooltip("Nozzle position along a booster.")] private float _nozzleX = 1.05f;

        private sealed class Baker : Baker<ClayShipAuthoring>
        {
            public override void Bake(ClayShipAuthoring authoring)
            {
                var ship = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(ship, new ClayShip
                {
                    Frame = GetEntity(authoring._frame, TransformUsageFlags.Dynamic),
                    Shell = GetEntity(authoring._shell, TransformUsageFlags.Dynamic),
                    Wings = GetEntity(authoring._wings, TransformUsageFlags.Dynamic),
                    Plume = GetEntity(authoring._plume,
                        TransformUsageFlags.Dynamic | TransformUsageFlags.NonUniformScale),
                    WingRoot = ShipClay.WingRoot(authoring._wings),
                    NozzleX = authoring._nozzleX
                });
                var replaced = AddBuffer<ReplacedClay>(ship);
                foreach (var root in authoring._replaced)
                {
                    foreach (var child in GetComponentsInChildren<Transform>(root))
                    {
                        replaced.Add(new ReplacedClay { Value = GetEntity(child, TransformUsageFlags.None) });
                    }
                }
            }
        }
    }

    internal struct ClayShip : IComponentData
    {
        public Entity Frame;
        public Entity Shell;
        public Entity Wings;
        public Entity Plume;
        public float3 WingRoot;
        public float NozzleX;
    }

    internal struct ReplacedClay : IBufferElementData
    {
        public Entity Value;
    }

    // Travels with a ShipLaunch: the clay exactly as the yard last showed it.
    internal struct YardClay : IComponentData
    {
        public UnityObjectRef<Mesh> Mesh;
    }

    // The modules that move or burn, so the clay mesh alone cannot show them.
    internal struct YardPart : IBufferElementData
    {
        public bool Wings;
        public float3 Position;
        public quaternion Rotation;
    }

    // Outlives its ship so the mesh can be released after the scene unloads.
    internal struct OwnedClay : ICleanupComponentData
    {
        public UnityObjectRef<Mesh> Mesh;
        public BatchMeshID Id;
    }

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(ShipLaunchSystem))]
    internal partial class ClayShipSystem : SystemBase
    {
        private EntitiesGraphicsSystem _graphics;
        private EntityQuery _abandoned;
        private EntityQuery _launched;

        internal static void Send(EntityManager manager, in ShipLaunch launch, ShipBlueprint blueprint, Mesh clay)
        {
            // A launch that never reached its ship still owns a mesh.
            using (var waiting = manager.CreateEntityQuery(typeof(YardClay)))
            {
                using var meshes = waiting.ToComponentDataArray<YardClay>(Allocator.Temp);
                foreach (var unused in meshes)
                {
                    CoreUtils.Destroy(unused.Mesh.Value);
                }
            }
            // The yard closes before the ship exists. Nothing else keeps the mesh loaded in between.
            clay.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var request = ShipLaunch.Request(manager, launch);
            manager.AddComponentData(request, new YardClay { Mesh = clay });
            var parts = manager.AddBuffer<YardPart>(request);
            foreach (var part in blueprint.Parts)
            {
                if (part.Id is ShipClay.Wings or ShipClay.Booster)
                {
                    var mount = ShipClay.Mount(part);
                    parts.Add(new YardPart
                    {
                        Wings = part.Id == ShipClay.Wings, Position = mount.Center, Rotation = mount.Rotation
                    });
                }
            }
        }

        protected override void OnCreate()
        {
            _graphics = World.GetOrCreateSystemManaged<EntitiesGraphicsSystem>();
            _abandoned = SystemAPI.QueryBuilder().WithAll<OwnedClay>().WithNone<RenderBounds>().Build();
            _launched = SystemAPI.QueryBuilder().WithAll<ShipLaunch, YardClay, YardPart>().Build();
            RequireAnyForUpdate(_abandoned, _launched);
        }

        protected override void OnUpdate()
        {
            ReleaseAbandoned();
            if (_launched.IsEmpty)
            {
                return;
            }
            var request = _launched.GetSingletonEntity();
            var ship = SystemAPI.GetComponent<ShipLaunch>(request).Ship;
            if (ship != Entity.Null)
            {
                Dress(ship, request);
                EntityManager.DestroyEntity(request);
            }
        }

        protected override void OnDestroy()
        {
            // The renderer is going away as well, so only the meshes are left to free.
            foreach (var clay in SystemAPI.Query<RefRO<OwnedClay>>())
            {
                CoreUtils.Destroy(clay.ValueRO.Mesh.Value);
            }
            foreach (var clay in SystemAPI.Query<RefRO<YardClay>>())
            {
                CoreUtils.Destroy(clay.ValueRO.Mesh.Value);
            }
        }

        private void ReleaseAbandoned()
        {
            if (_abandoned.IsEmpty)
            {
                return;
            }
            using (var meshes = _abandoned.ToComponentDataArray<OwnedClay>(Allocator.Temp))
            {
                foreach (var clay in meshes)
                {
                    _graphics.UnregisterMesh(clay.Id);
                    CoreUtils.Destroy(clay.Mesh.Value);
                }
            }
            EntityManager.RemoveComponent<OwnedClay>(_abandoned);
        }

        private void Dress(Entity ship, Entity request)
        {
            var rig = SystemAPI.GetComponent<ClayShip>(ship);
            using var old = SystemAPI.GetBuffer<ReplacedClay>(ship).Reinterpret<Entity>().ToNativeArray(Allocator.Temp);
            EntityManager.DestroyEntity(old);
            SystemAPI.GetBuffer<ReplacedClay>(ship).Clear();

            AddShell(rig, SystemAPI.GetComponent<YardClay>(request).Mesh);
            using var parts = SystemAPI.GetBuffer<YardPart>(request).ToNativeArray(Allocator.Temp);
            using var plumes = new NativeList<ExhaustPlume>(parts.Length, Allocator.Temp);
            foreach (var part in parts)
            {
                var pose = LocalTransform.FromPositionRotation(part.Position, part.Rotation);
                if (part.Wings)
                {
                    AddWings(ship, rig, pose);
                }
                else
                {
                    plumes.Add(new ExhaustPlume { Flame = Attach(rig.Plume, rig.Frame, pose), NozzleX = rig.NozzleX });
                }
            }
            var exhaust = SystemAPI.GetBuffer<ExhaustPlume>(ship);
            exhaust.Clear();
            exhaust.AddRange(plumes.AsArray());
        }

        private void AddShell(in ClayShip rig, UnityObjectRef<Mesh> clay)
        {
            var shell = Attach(rig.Shell, rig.Frame, LocalTransform.Identity);
            var id = _graphics.RegisterMesh(clay.Value);
            EntityManager.AddComponentData(shell, new OwnedClay { Mesh = clay, Id = id });
            var look = SystemAPI.GetComponent<MaterialMeshInfo>(shell);
            look.MeshID = id;
            SystemAPI.SetComponent(shell, look);
            SystemAPI.SetComponent(shell, new RenderBounds { Value = clay.Value.bounds.ToAABB() });
        }

        private void AddWings(Entity ship, in ClayShip rig, in LocalTransform pose)
        {
            // The prefab is modelled around the hull. Hang it from the point where the module attaches.
            var wings = Attach(rig.Wings, rig.Frame, pose.Translate(-math.rotate(pose.Rotation, rig.WingRoot)));
            var mount = math.mul(SystemAPI.GetComponent<LocalTransform>(rig.Frame).Rotation, pose.Rotation);
            foreach (var entry in SystemAPI.GetBuffer<LinkedEntityGroup>(wings))
            {
                if (SystemAPI.HasComponent<SolarLeaf>(entry.Value))
                {
                    var leaf = SystemAPI.GetComponentRW<SolarLeaf>(entry.Value);
                    leaf.ValueRW.Ship = ship;
                    leaf.ValueRW.Mount = math.mul(mount, leaf.ValueRO.Mount);
                }
            }
        }

        private Entity Attach(Entity prefab, Entity frame, in LocalTransform pose)
        {
            var part = EntityManager.Instantiate(prefab);
            EntityManager.AddComponentData(part, new Parent { Value = frame });
            EntityManager.SetComponentData(part, pose);
            return part;
        }
    }
}
