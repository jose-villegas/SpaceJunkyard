using Unity.Entities;

namespace SpaceJunkyard.World.Saves
{
    // The single entities of a running game, for code outside its systems.
    internal static class GameWorld
    {
        internal static T Get<T>(EntityManager manager) where T : unmanaged, IComponentData
        {
            return manager.GetComponentData<T>(Find<T>(manager));
        }

        internal static void Set<T>(EntityManager manager, T value) where T : unmanaged, IComponentData
        {
            manager.SetComponentData(Find<T>(manager), value);
        }

        internal static Entity Find<T>(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<T>());
            return query.GetSingletonEntity();
        }

        internal static bool Has<T>(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<T>());
            return !query.IsEmpty;
        }
    }
}
