using System;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using Unity.Transforms;

namespace SpaceJunkyard.Tools.Camera
{
    [UpdateInGroup(typeof(TransformSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(LocalToWorldSystem))]
    public partial class CameraTrackerSystem : SystemBase
    {
        private Entity _trackedEntity;
        public LocalToWorld TrackedTransform { get; private set; }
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
            }
        }
    }
}
