using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Shared.Persistence;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.World.Saves
{
    // The one slot the game saves itself into. It is always written over, except for a game that this version cannot load, or
    // that nobody was offered: that one is kept under a name of its own first.
    internal sealed class AutoSlot
    {
        internal const string Name = "auto";
        // As the package names what it sets aside, so that one search finds both.
        internal const string Kept = Name + ".kept-";

        private readonly ISaveBackend _backend;
        private readonly ISaves _saves;
        private readonly ISaveDocument<GameSave> _document;
        // Games that the player was offered, that were saved here or that have been kept. Only these make way.
        private readonly HashSet<long> _known = new();
        private StoredState _state = StoredState.Unknown;
        // The stored state that has its copy. If the save after it fails, the same one is found again.
        private string _copied;

        // The next save may take the place of what is stored.
        internal bool IsFree => _state is StoredState.None or StoredState.Ready;

        internal AutoSlot(ISaveBackend backend)
        {
            _backend = backend;
            _saves = new Shared.Persistence.Saves(backend);
            _document = _saves.Open(GameSaves.Named(Name));
        }

        // For a screen that offers the game to the player.
        internal async Task<StoredGame> LoadAsync(ShipCatalog catalog)
        {
            var stored = await ReadAsync(catalog);
            if (stored.Loadable)
            {
                _known.Add(stored.Save.Game);
            }
            return stored;
        }

        // It looked whole, but the flight could not take it. Perhaps a later version can, so it only makes way for good once
        // it is kept, also if it cannot be read right now or the first copy fails.
        internal void Refuse()
        {
            _known.Clear();
            _state = _state == StoredState.Ready ? StoredState.Unfit : _state;
        }

        // Makes the slot free if it is not. Null, or why that did not work: then what is stored stays there.
        internal async Task<string> PrepareAsync(ShipCatalog catalog)
        {
            if (_state == StoredState.Unknown)
            {
                var stored = await ReadAsync(catalog);
                if (stored.State == StoredState.Unknown)
                {
                    return stored.Detail ?? "It is not known what is stored.";
                }
                // It could not be read when the player was asked, or another copy of the game stored it since.
                if (stored.State == StoredState.Ready && !_known.Contains(stored.Save.Game))
                {
                    // Not free before the copy is there, whatever happens on the way.
                    _state = StoredState.Unknown;
                    var problem = await KeepAsync();
                    if (problem == null)
                    {
                        _known.Add(stored.Save.Game);
                    }
                    return problem;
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
                _known.Add(save.Game);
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

        private async Task<StoredGame> ReadAsync(ShipCatalog catalog)
        {
            var stored = StoredGame.Read(await _document.LoadAsync(), catalog);
            _state = stored.State;
            return stored;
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
            if (stored.Status == SaveStatus.Done && (_copied == null || stored.Revision != _copied))
            {
                var revision = stored.Revision;
                var name = string.Format(CultureInfo.InvariantCulture, "{0}{1:yyyyMMddHHmmss}-{2}", Kept, DateTime.UtcNow,
                    Guid.NewGuid().ToString("N")[..8]);
                stored = await _backend.WriteAsync(name, stored.Bytes, null);
                _copied = stored.Status == SaveStatus.Done ? revision : _copied;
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
