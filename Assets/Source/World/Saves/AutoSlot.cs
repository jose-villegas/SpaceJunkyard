using System;
using System.Globalization;
using System.Threading.Tasks;
using Shared.Persistence;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.World.Saves
{
    // The one slot the game saves itself into. It is always written over, except for a game that this version cannot load:
    // that one is kept under a name of its own first.
    internal sealed class AutoSlot
    {
        internal const string Name = "auto";
        // As the package names what it sets aside, so that one search finds both.
        internal const string Kept = Name + ".kept-";

        private readonly ISaveBackend _backend;
        private readonly ISaves _saves;
        private readonly ISaveDocument<GameSave> _document;
        private StoredState _state = StoredState.Unknown;

        // The next save may take the place of what is stored.
        internal bool IsFree => _state is StoredState.None or StoredState.Ready;

        internal AutoSlot(ISaveBackend backend)
        {
            _backend = backend;
            _saves = new Shared.Persistence.Saves(backend);
            _document = _saves.Open(GameSaves.Named(Name));
        }

        internal async Task<StoredGame> LoadAsync(ShipCatalog catalog)
        {
            var stored = StoredGame.Read(await _document.LoadAsync(), catalog);
            _state = stored.State;
            return stored;
        }

        // Makes the slot free if it is not. Null, or why that did not work: then what is stored stays there.
        internal async Task<string> PrepareAsync(ShipCatalog catalog)
        {
            if (_state == StoredState.Unknown)
            {
                var stored = await LoadAsync(catalog);
                if (stored.State == StoredState.Unknown)
                {
                    return stored.Detail ?? "It is not known what is stored.";
                }
            }
            return _state switch
            {
                StoredState.Unfit => await KeepAsync(),
                StoredState.Older or StoredState.Damaged or StoredState.Newer => await SetAsideAsync(),
                _ => null
            };
        }

        // Only while the slot is free. The save belongs to the slot from here on.
        internal async Task<string> SaveAsync(GameSave save)
        {
            if (!IsFree)
            {
                throw new InvalidOperationException($"The automatic slot is not free: {_state}.");
            }
            var answer = await _document.SaveAsync(save);
            if (answer.Status == SaveStatus.Done)
            {
                return null;
            }
            // Someone else may have written there. Look before the next try.
            _state = StoredState.Unknown;
            return $"{answer.Status}: {answer.Detail}";
        }

        // Every save asked for is on the disk when this returns.
        internal void Flush()
        {
            _saves.FlushAsync();
        }

        private async Task<string> SetAsideAsync()
        {
            var answer = await _document.SetAsideAsync();
            if (answer.Status is SaveStatus.Done or SaveStatus.Missing)
            {
                _state = StoredState.None;
                return null;
            }
            _state = StoredState.Unknown;
            return $"{answer.Status}: {answer.Detail}";
        }

        // The package only sets aside what it cannot read, and this it can. The bytes are copied as they are: written anew, the
        // game would lose what only a later version knows.
        private async Task<string> KeepAsync()
        {
            var stored = await _backend.ReadAsync(Name, false);
            if (stored.Status == SaveStatus.Done)
            {
                var name = string.Format(CultureInfo.InvariantCulture, "{0}{1:yyyyMMddHHmmss}-{2}", Kept, DateTime.UtcNow,
                    Guid.NewGuid().ToString("N")[..8]);
                stored = await _backend.WriteAsync(name, stored.Bytes, null);
            }
            if (stored.Status == SaveStatus.Done)
            {
                _state = StoredState.Ready;
                return null;
            }
            _state = StoredState.Unknown;
            return $"{stored.Status}: {stored.Detail}";
        }
    }
}
