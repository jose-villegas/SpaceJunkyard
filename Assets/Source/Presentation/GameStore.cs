using System.IO;
using Shared.Persistence;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Where the player's games are kept. Test runs put a store of their own in place, as every editor of this project on the
    // machine shares the real one.
    internal static class GameStore
    {
        private static ISaveBackend _backend;
        private static AutoSlot _auto;
        private static OwnSaves _own;

        // The parts that this version can build. Every screen that a game can start from brings them.
        internal static ShipCatalog Catalog { get; set; }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        internal static AutoSlot Auto => Crowd.CrowdFlight.Active ? Crowd.CrowdFlight.Auto : _auto ??= new AutoSlot(Backend);
        internal static OwnSaves Own => Crowd.CrowdFlight.Active ? Crowd.CrowdFlight.Own : _own ??= new OwnSaves(Backend);
#else
        internal static AutoSlot Auto => _auto ??= new AutoSlot(Backend);
        internal static OwnSaves Own => _own ??= new OwnSaves(Backend);
#endif

        private static ISaveBackend Backend => _backend ??= new FileBackend(Path.Combine(Application.persistentDataPath, "Games"));

        // Null for the real one.
        internal static void Use(ISaveBackend backend)
        {
            _backend = backend;
            Forget();
        }

        internal static void Flush()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (Crowd.CrowdFlight.Active)
            {
                return;
            }
#endif
            _auto?.Flush();
            _own?.Flush();
        }

        // Play Mode does not reload scripts, and what was stored may have changed since.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            _auto = null;
            _own = null;
        }
    }
}
