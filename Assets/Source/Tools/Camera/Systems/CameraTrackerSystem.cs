using System;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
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
        // What the ship goes round, and where that is.
        internal Entity Home { get; private set; }
        internal Vector3 HomePosition { get; private set; }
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
                var found = SystemAPI.TryGetComponent<LocalToWorld>(point.Body, out var home);
                (Home, HomePosition) = found ? (point.Body, home.Position) : (Entity.Null, default);
            }
        }
    }
}
