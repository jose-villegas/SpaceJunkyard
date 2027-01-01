using System;
using System.IO;
using System.Linq;
using Shared.Persistence;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // Where the player's games are kept. Test runs put a store of their own in place, as every editor of this project on the
    // machine shares the real one.
    internal static class GameStore
    {
        private const string Games = "Games";
        // As the store names the files of the automatic save.
        private const string AutoFiles = "save." + AutoSlot.Name + ".*";

        private static ISaveBackend _backend;
        private static bool _replaced;
        private static AutoSlot _auto;
        private static OwnSaves _own;

        // The parts that this version can build. Every screen that a game can start from brings them.
        internal static ShipCatalog Catalog { get; set; }

        internal static AutoSlot Auto => _auto ??= new AutoSlot(Backend);
        internal static OwnSaves Own => _own ??= new OwnSaves(Backend);

        // Only for the first picture of the menu, before anything is read. It never allows a write.
        internal static bool MayHoldGame => !LoadingSteps.Fresh && (_replaced || MayHold(Folder));

        internal static string DataPath { get; private set; }
        internal static string DataFolder => DataPath ?? Application.persistentDataPath;

        private static string Folder => Path.Combine(DataFolder, Games);
        private static ISaveBackend Backend => _backend ??= new FileBackend(Folder);

        internal static void UseFresh()
        {
            Use(null);
            DataPath = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
        }

        // Null for the real one.
        internal static void Use(ISaveBackend backend)
        {
            _backend = backend;
            _replaced = backend != null;
            Forget();
        }

        // False only if there is certainly no file. One that cannot be looked for may be there.
        internal static bool MayHold(string folder)
        {
            try
            {
                return Directory.EnumerateFiles(folder, AutoFiles).Any();
            }
            catch (DirectoryNotFoundException)
            {
                return false;
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }

        internal static void Flush()
        {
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
