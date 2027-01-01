using System;
using System.Threading;
using System.Threading.Tasks;
using Shared.Persistence;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.World.Saves
{
    // The one slot the game saves itself into. It writes only over the very state that the player was offered or gave up, or that
    // it stored itself: the store checks that. Anything else stays until the player starts a new game, and nothing is copied.
    internal sealed class AutoSlot
    {
        internal const string Name = "auto";

        private readonly ISaves _saves;
        private readonly ISaveDocument<GameSave> _document;
        private SaveAnswer<GameSave> _seen;
        private Task<SaveAnswer<GameSave>> _writing;

        // The next save may take the place of what was last seen here.
        internal bool IsFree { get; private set; }
        internal bool Writing => _writing is { IsCompleted: false };

        internal AutoSlot(ISaveBackend backend)
        {
            _saves = new Shared.Persistence.Saves(backend);
            _document = _saves.Open(GameSaves.Named(Name));
        }

        // For a screen that offers the game to the player. Once that screen has gone on without the answer, it cancels: a late
        // one must not free the slot for the game that came after.
        internal async Task<StoredGame> LoadAsync(ShipCatalog catalog, bool onWorker = false, CancellationToken ct = default)
        {
            var stored = await ReadAsync(catalog, onWorker, ct);
            if (stored.Loadable)
            {
                GiveUp();
            }
            return stored;
        }

        // It looked whole, but the flight could not take it.
        internal void Refuse()
        {
            IsFree = false;
        }

        // The player goes on from what is stored, or starts a new game in its place. What nobody could read then is not given up.
        internal void GiveUp()
        {
            if (_seen?.Status is SaveStatus.Unreadable or SaveStatus.NewerVersion)
            {
                _document.GiveUp(_seen);
            }
            IsFree = _seen?.Status is SaveStatus.Done or SaveStatus.Missing or SaveStatus.Unreadable or SaveStatus.NewerVersion;
        }

        // Looks again if the slot is not free. Null if nothing is stored there, or why not.
        internal async Task<string> PrepareAsync(ShipCatalog catalog)
        {
            if (IsFree)
            {
                return null;
            }
            var stored = await ReadAsync(catalog);
            return IsFree ? null : stored.Detail ?? $"Another game is stored: {stored.State}.";
        }

        // Only while the slot is free. The save belongs to the slot from here on. What is stored stays until this is.
        internal async Task<string> SaveAsync(GameSave save)
        {
            if (!IsFree)
            {
                throw new InvalidOperationException("The automatic slot is not free.");
            }
            var seen = _seen;
            _writing = _document.SaveAsync(save);
            var answer = await _writing;
            if (answer.Status == SaveStatus.Done)
            {
                return null;
            }
            // A full disk or a file that someone holds changes nothing. Else somebody stored something there, unless the player
            // has seen that by now.
            IsFree &= seen != _seen || answer.Status is SaveStatus.Failed or SaveStatus.NoAnswer;
            return $"{answer.Status}: {answer.Detail}";
        }

        // Every save asked for is on the disk when this returns.
        internal void Flush()
        {
            _saves.FlushAsync();
        }

        private async Task<StoredGame> ReadAsync(ShipCatalog catalog, bool onWorker = false, CancellationToken ct = default)
        {
            // What was seen before says nothing about what is stored now.
            _seen = null;
            IsFree = false;
            ct.ThrowIfCancellationRequested();
            var answer = await (onWorker ? _document.LoadOnWorkerAsync() : _document.LoadAsync(ct));
            ct.ThrowIfCancellationRequested();
            _seen = answer;
            IsFree = _seen.Status == SaveStatus.Missing;
            return StoredGame.Read(_seen, catalog);
        }
    }
}
