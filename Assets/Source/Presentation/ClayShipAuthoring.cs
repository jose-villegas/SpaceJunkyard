using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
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
        [SerializeField, Tooltip("Where the plume is modelled to leave a nozzle, along x.")] private float _nozzleX = 1.05f;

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

    // Everything the next design takes off.
    internal struct ReplacedClay : IBufferElementData
    {
        public Entity Value;
    }

    // Travels with a launch or a refit: the clay exactly as the yard last showed it, and the picture of a new design.
    internal struct YardClay : IComponentData
    {
        public UnityObjectRef<Mesh> Mesh;
        public UnityObjectRef<Texture2D> Picture;

        internal readonly void Destroy()
        {
            CoreUtils.Destroy(Mesh.Value);
            CoreUtils.Destroy(Picture.Value);
        }
    }

    // The clay of a ship that is there already, as after loading.
    internal struct LoadedClay : IComponentData
    {
        public Entity Ship;
    }

    // Outlives its ship so the mesh can be released after the scene unloads. Paint knows where this ship's pieces are.
    internal struct OwnedClay : ICleanupComponentData
    {
        public UnityObjectRef<Mesh> Mesh;
        public BatchMeshID Id;
        public UnityObjectRef<Material> Paint;
        public BatchMaterialID PaintId;

        internal readonly void Release(EntitiesGraphicsSystem graphics)
        {
            graphics.UnregisterMesh(Id);
            graphics.UnregisterMaterial(PaintId);
            Destroy();
        }

        // The renderer is going away as well, so only the objects are left to free.
        internal readonly void Destroy()
        {
            CoreUtils.Destroy(Mesh.Value);
            if (Paint.Value != null)
            {
                CoreUtils.Destroy(Paint.Value.GetTexture(ClayBrushes.Property));
                CoreUtils.Destroy(Paint.Value);
            }
        }
    }

    // Puts the lighter clay on ships that left the yard before it was made. Whatever is left when the world goes is
    // finished then, so nothing is lost on the workers.
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(EntitiesGraphicsSystem))]
    internal partial class ClayDeliverySystem : SystemBase
    {
        protected override void OnUpdate()
        {
            ClaySurface.Deliver(false);
        }

        protected override void OnDestroy()
        {
            ClaySurface.Deliver(true);
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(ShipLaunchSystem))]
    internal partial class ClayShipSystem : SystemBase
    {
        // By the number of the design, for as long as a ship is built to it.
        private readonly Dictionary<int, Texture2D> _pictures = new();
        private EntitiesGraphicsSystem _graphics;
        private EntityQuery _abandoned;
        private EntityQuery _designs;
        private EntityQuery _ships;

        internal static void Send(EntityManager manager, in ShipLaunch launch, ShipBlueprint blueprint, Mesh clay,
            Texture2D picture = null)
        {
            manager.World.GetExistingSystemManaged<GameLoadSystem>()?.Cancel();
            // A launch that never reached its ship still owns a mesh.
            using (var waiting = manager.CreateEntityQuery(typeof(YardClay)))
            {
                using var meshes = waiting.ToComponentDataArray<YardClay>(Allocator.Temp);
                foreach (var unused in meshes)
                {
                    unused.Destroy();
                }
            }
            Pack(manager, ShipLaunch.Request(manager, launch), blueprint, launch.Specs, clay, picture);
        }

        // The habitat may refuse, so the yard owns the mesh until the request is accepted.
        internal static Entity Send(EntityManager manager, in ShipRefit refit, ShipBlueprint blueprint, Mesh clay,
            Texture2D picture = null)
        {
            var request = ShipRefit.Request(manager, refit);
            Pack(manager, request, blueprint, refit.Specs, clay, picture);
            return request;
        }

        // One more ship like this one, in a copy of its clay.
        internal static Entity SendTwin(EntityManager manager, Entity model, StationId station, int agreed)
        {
            var request = ShipLaunch.RequestTwin(manager, model, station, agreed);
            if (TryGetClay(manager, model, out var worn))
            {
                var clay = UnityEngine.Object.Instantiate(worn);
                clay.hideFlags = HideFlags.DontUnloadUnusedAsset;
                manager.AddComponentData(request, new YardClay { Mesh = clay });
            }
            return request;
        }

        // Without it a ship cannot be copied: a request that brings no clay would wait for ever.
        internal static bool TryGetClay(EntityManager manager, Entity ship, out Mesh clay)
        {
            clay = null;
            if (manager.HasBuffer<ReplacedClay>(ship))
            {
                foreach (var piece in manager.GetBuffer<ReplacedClay>(ship, true))
                {
                    if (manager.HasComponent<OwnedClay>(piece.Value))
                    {
                        clay = manager.GetComponentData<OwnedClay>(piece.Value).Mesh.Value;
                        break;
                    }
                }
            }
            return clay != null;
        }

        // The ship has its design but none of its clay. It wears it from the same step on.
        internal static void Fit(EntityManager manager, Entity ship, Mesh clay, Texture2D picture)
        {
            var request = manager.CreateEntity();
            manager.AddComponentData(request, new LoadedClay { Ship = ship });
            manager.AddComponentData(request, new YardClay { Mesh = clay, Picture = picture });
            ShipDesign.Copy(manager, ship, request);
        }

        // A refused ship leaves nothing behind.
        internal static void Drop(EntityManager manager, Entity request)
        {
            if (manager.HasComponent<YardClay>(request))
            {
                manager.GetComponentData<YardClay>(request).Destroy();
            }
            manager.DestroyEntity(request);
        }

        // Paid clay belongs to its request, then to the ship that wears it.
        internal static bool Owns(EntityManager manager, UnityObjectRef<Mesh> clay)
        {
            using var shells = manager.CreateEntityQuery(typeof(OwnedClay));
            using var worn = shells.ToComponentDataArray<OwnedClay>(Allocator.Temp);
            foreach (var shell in worn)
            {
                if (shell.Mesh.Equals(clay))
                {
                    return true;
                }
            }
            using var requests = manager.CreateEntityQuery(typeof(YardClay));
            using var waiting = requests.ToEntityArray(Allocator.Temp);
            foreach (var request in waiting)
            {
                var paid = !manager.HasComponent<ShipRefit>(request) ||
                    manager.GetComponentData<ShipRefit>(request).Accepted;
                if (paid && manager.GetComponentData<YardClay>(request).Mesh.Equals(clay))
                {
                    return true;
                }
            }
            return false;
        }

        // Null for a design that was never photographed.
        internal Texture2D Picture(int design)
        {
            return _pictures.TryGetValue(design, out var picture) ? picture : null;
        }

        protected override void OnCreate()
        {
            _graphics = World.GetOrCreateSystemManaged<EntitiesGraphicsSystem>();
            _abandoned = SystemAPI.QueryBuilder().WithAll<OwnedClay>().WithNone<RenderBounds>().Build();
            _designs = SystemAPI.QueryBuilder().WithAll<YardClay, DesignPart>().Build();
            _ships = SystemAPI.QueryBuilder().WithAll<ShipNumber, ShipDesign>().Build();
            RequireAnyForUpdate(_abandoned, _designs);
        }

        protected override void OnUpdate()
        {
            ReleaseAbandoned();
            if (_designs.IsEmpty)
            {
                return;
            }
            using var requests = _designs.ToEntityArray(Allocator.Temp);
            foreach (var request in requests)
            {
                Deliver(request);
            }
        }

        private void Deliver(Entity request)
        {
            var ship = Customer(request);
            if (ship == Entity.Null)
            {
                return;
            }
            if (SystemAPI.TryGetComponent<ShipLaunch>(request, out var launch) && launch.NewGame)
            {
                ForgetPictures();
            }
            if (SystemAPI.HasComponent<ClayShip>(ship))
            {
                Dress(ship, request);
                KeepPicture(SystemAPI.GetComponent<ShipDesign>(request).Number, SystemAPI.GetComponent<YardClay>(request).Picture.Value);
            }
            else
            {
                // The flight ended before its ship could wear the new clay.
                SystemAPI.GetComponent<YardClay>(request).Destroy();
            }
            EntityManager.DestroyEntity(request);
        }

        protected override void OnDestroy()
        {
            foreach (var clay in SystemAPI.Query<RefRO<OwnedClay>>())
            {
                clay.ValueRO.Destroy();
            }
            foreach (var clay in SystemAPI.Query<RefRO<YardClay>>())
            {
                clay.ValueRO.Destroy();
            }
            ForgetPictures();
        }

        private static void Pack(EntityManager manager, Entity request, ShipBlueprint blueprint, in ShipSpecs specs, Mesh clay,
            Texture2D picture)
        {
            // The yard closes before the ship wears the mesh. Nothing else keeps it loaded in between.
            clay.hideFlags = HideFlags.DontUnloadUnusedAsset;
            manager.AddComponentData(request, new YardClay { Mesh = clay, Picture = picture });
            ShipDesign.Store(manager, request, blueprint, specs.Price, ShipClay.FlightReach(ShipClay.Build(blueprint)),
                burnSeconds: specs.BurnSeconds);
        }

        // Another game numbers its designs on its own.
        internal void ForgetPictures()
        {
            foreach (var picture in _pictures.Values)
            {
                CoreUtils.Destroy(picture);
            }
            _pictures.Clear();
        }

        // A new design brings its picture, one more ship of a design finds it here. Pictures of designs that no ship has any
        // more go.
        private void KeepPicture(int design, Texture2D picture)
        {
            if (picture == null)
            {
                return;
            }
            using var used = _ships.ToComponentDataArray<ShipDesign>(Allocator.Temp);
            foreach (var old in new List<int>(_pictures.Keys))
            {
                if (old == design || !Uses(used, old))
                {
                    CoreUtils.Destroy(_pictures[old]);
                    _pictures.Remove(old);
                }
            }
            _pictures.Add(design, picture);
        }

        private static bool Uses(NativeArray<ShipDesign> ships, int design)
        {
            foreach (var ship in ships)
            {
                if (ship.Number == design)
                {
                    return true;
                }
            }
            return false;
        }

        // The ship to dress, once its design has been paid for.
        private Entity Customer(Entity request)
        {
            if (SystemAPI.TryGetComponent<ShipLaunch>(request, out var launch))
            {
                return launch.Ship;
            }
            if (SystemAPI.TryGetComponent<LoadedClay>(request, out var loaded))
            {
                return loaded.Ship;
            }
            var refit = SystemAPI.GetComponent<ShipRefit>(request);
            return refit.Accepted ? refit.Ship : Entity.Null;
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
                    clay.Release(_graphics);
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

            using var parts = SystemAPI.GetBuffer<DesignPart>(request).ToNativeArray(Allocator.Temp);
            using var fitted = new NativeList<Entity>(parts.Length + 1, Allocator.Temp);
            using var plumes = new NativeList<ExhaustPlume>(parts.Length, Allocator.Temp);
            var field = ShipClay.Build(ShipDesign.Read(EntityManager, request, string.Empty));
            fitted.Add(AddShell(rig, SystemAPI.GetComponent<YardClay>(request).Mesh, field));
            // Wings move and nozzles burn, so the clay mesh alone cannot show them.
            foreach (var part in parts)
            {
                var pose = LocalTransform.FromPositionRotation(part.Position, math.normalize(part.Rotation));
                if (part.Id == ShipClay.Wings)
                {
                    fitted.Add(AddWings(ship, rig, pose));
                }
                else if (PartLibrary.TryFindNozzle(part.Id.ToString(), out var nozzle))
                {
                    // The plume moves to the nozzle as a whole, and still stretches from where it is modelled to begin.
                    var flame = Attach(rig.Plume, rig.Frame, pose.Translate(math.rotate(pose.Rotation, new float3(nozzle - rig.NozzleX, 0, 0))));
                    fitted.Add(flame);
                    plumes.Add(new ExhaustPlume { Flame = flame, NozzleX = rig.NozzleX });
                }
            }
            SystemAPI.GetBuffer<ReplacedClay>(ship).Reinterpret<Entity>().AddRange(fitted.AsArray());
            var exhaust = SystemAPI.GetBuffer<ExhaustPlume>(ship);
            exhaust.Clear();
            exhaust.AddRange(plumes.AsArray());
        }

        // The same field as in the yard gives the same pieces in the same order as the mesh expects.
        private Entity AddShell(in ClayShip rig, UnityObjectRef<Mesh> clay, in ClayField field)
        {
            var shell = Attach(rig.Shell, rig.Frame, LocalTransform.Identity);
            var look = SystemAPI.GetComponent<MaterialMeshInfo>(shell);
            var brushes = ClayBrushes.Create();
            ClayBrushes.Write(brushes, field);
            var template = EntityManager.GetSharedComponentManaged<RenderMeshArray>(shell).GetMaterial(look);
            var paint = new Material(template) { name = "Ship clay", hideFlags = HideFlags.DontSave };
            paint.SetTexture(ClayBrushes.Property, brushes);
            var owned = new OwnedClay
            {
                Mesh = clay, Id = _graphics.RegisterMesh(clay.Value), Paint = paint,
                PaintId = _graphics.RegisterMaterial(paint)
            };
            EntityManager.AddComponentData(shell, owned);
            look.MeshID = owned.Id;
            look.MaterialID = owned.PaintId;
            SystemAPI.SetComponent(shell, look);
            SystemAPI.SetComponent(shell, new RenderBounds { Value = clay.Value.bounds.ToAABB() });
            return shell;
        }

        private Entity AddWings(Entity ship, in ClayShip rig, in LocalTransform pose)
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
                    leaf.ValueRW.Roll = float.NaN;
                    leaf.ValueRW.Mount = math.mul(mount, leaf.ValueRO.Mount);
                }
            }
            return wings;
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
