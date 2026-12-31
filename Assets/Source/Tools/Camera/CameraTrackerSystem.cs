using System;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Tools.Camera
{
    [UpdateInGroup(typeof(TransformSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(LocalToWorldSystem))]
    public partial class CameraTrackerSystem : SystemBase
    {
        private Entity _trackedEntity;
        public LocalToWorld TrackedTransform { get; private set; }
        // Of the ship, in degrees. It turns round to brake, and this does not.
        internal float Heading { get; private set; }
        // What the ship goes round, or the last one went round, and where that is now.
        internal Entity Home { get; private set; }
        internal Vector3 HomePosition { get; private set; }
        internal float HomeRadius { get; private set; }
        public Entity TrackedEntity { get => _trackedEntity; private set => _trackedEntity = value; }

        public event EventHandler<Entity> OnTrackedEntityChanged;

        protected override void OnUpdate()
        {
            Entity currentEntity;
            if (SystemAPI.TryGetSingleton<ShipSelection>(out var selection))
            {
                currentEntity = selection.Resolve(EntityManager);
            }
            else
            {
                if (!SystemAPI.TryGetSingletonEntity<CameraTracked>(out currentEntity) ||
                    !SystemAPI.HasComponent<LocalToWorld>(currentEntity))
                {
                    currentEntity = Entity.Null;
                }
            }

            if (currentEntity != _trackedEntity)
            {
                _trackedEntity = currentEntity;

                OnTrackedEntityChanged?.Invoke(this, _trackedEntity);
            }

            if (currentEntity != Entity.Null)
            {
                TrackedTransform = SystemAPI.GetComponent<LocalToWorld>(currentEntity);
                SystemAPI.TryGetComponent<OrbiterPoint>(currentEntity, out var point);
                Home = point.Body;
                SystemAPI.TryGetComponent<OrbitTransfer>(currentEntity, out var flight);
                Heading = (float)math.degrees(flight.Heading);
            }
            if (!SystemAPI.TryGetComponent<LocalToWorld>(Home, out var home))
            {
                Home = Entity.Null;
            }
            HomePosition = home.Position;
            HomeRadius = SystemAPI.TryGetComponent<ShadowCaster>(Home, out var body) ? body.Radius : 0;
        }
    }
}
