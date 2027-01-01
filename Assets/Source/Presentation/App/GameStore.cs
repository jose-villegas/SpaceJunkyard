using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
        internal const string OldGameFailedKey = "hud.lastGameNotSaved";
        private const string Games = "Games";
        // As the store names the files of the automatic save.
        private const string AutoFiles = "save." + AutoSlot.Name + ".*";

        private static ISaveBackend _backend;
        private static bool _replaced;
        private static AutoSlot _auto;
        private static OwnSaves _own;
        private static PreservedGame _old;
        private static MenuRead _menuRead = new();

        // The parts that this version can build. Every screen that a game can start from brings them.
        internal static ShipCatalog Catalog { get; set; }

        internal static AutoSlot Auto => _auto ??= new AutoSlot(Backend);
        internal static OwnSaves Own => _own ??= new OwnSaves(Backend);
        internal static bool OldGameFailed => _old is { Failed: true };
        internal static bool ReadingMenu => _menuRead.Active;
        internal static event Action OldGameChanged;

        // Only for the first picture of the menu, before anything is read. It never allows a write.
        internal static bool MayHoldGame => _replaced || MayHold(Folder);

        internal static string DataPath { get; private set; }
        internal static string DataFolder => DataPath ?? Application.persistentDataPath;

        private static string Folder => Path.Combine(DataFolder, Games);
        private static ISaveBackend Backend => _backend ??= new FileBackend(Folder);

        internal static void UseFresh()
        {
            Use(null);
            DataPath = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
        }

        internal static void EndFresh()
        {
            if (DataPath != null)
            {
                DataPath = null;
                Use(null);
            }
        }

        // Null for the real one.
        internal static void Use(ISaveBackend backend)
        {
            if (!ReferenceEquals(_backend, backend))
            {
                _menuRead = new MenuRead();
            }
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
            if (!ReadingMenu)
            {
                _own?.Flush();
                _auto?.Flush();
            }
            DesignWrites.Flush();
        }

        // The package cancels a reader's wait, not its disk operation. Keep reads and writes apart until the operation
        // actually finishes, so flushing a write never runs into a reader that the menu has since abandoned.
        internal static async Task<T> ReadForMenu<T>(Func<Task<T>> read, CancellationToken token)
        {
            var visit = _menuRead;
            while (visit.Active || _auto is { Writing: true } || _old is { Writing: true })
            {
                await Awaitable.NextFrameAsync(token);
            }
            token.ThrowIfCancellationRequested();
            visit.Active = true;
            try
            {
                return await read();
            }
            finally
            {
                visit.Active = false;
            }
        }

        internal static void Preserve(GameSave save, int number)
        {
            if (_old != null)
            {
                return;
            }
            _old = new PreservedGame(Own, save, number);
            _old.FailedChanged += AnnounceOldGame;
            if (!ReadingMenu)
            {
                _old.Start(Time.realtimeSinceStartupAsDouble);
            }
        }

        internal static bool CanReplaceOldGame(double now, bool flush = false)
        {
            if (ReadingMenu)
            {
                return false;
            }
            if (_old == null)
            {
                return true;
            }
            if (!_old.Ready(now, flush))
            {
                return false;
            }
            _old.FailedChanged -= AnnounceOldGame;
            var failed = _old.Failed;
            _old = null;
            if (failed)
            {
                AnnounceOldGame();
            }
            return true;
        }

        private static void AnnounceOldGame() => OldGameChanged?.Invoke();

        // Play Mode does not reload scripts, and what was stored may have changed since.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            if (_old != null)
            {
                _old.FailedChanged -= AnnounceOldGame;
                _old = null;
            }
            _auto = null;
            _own = null;
        }

        private sealed class MenuRead
        {
            internal bool Active { get; set; }
        }
    }
}
