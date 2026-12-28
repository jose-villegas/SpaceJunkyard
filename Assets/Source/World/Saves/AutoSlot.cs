using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Shared.Persistence;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.World.Saves
{
    // The one slot the game saves itself into. The game that runs writes over its own state. Anything else that is stored there
    // stays until the player starts a new game, and nothing is copied.
    internal sealed class AutoSlot
    {
        internal const string Name = "auto";

        private readonly ISaves _saves;
        private readonly ISaveDocument<GameSave> _document;
        // Games that the player was offered or gave up, or that were saved here. Only these make way.
        private readonly HashSet<long> _known = new();
        private StoredState _state = StoredState.Unknown;
        // The game stored there, if it can be loaded.
        private long? _game;
        // The player started a new game in place of what cannot be loaded.
        private bool _givenUp;

        // The next save may take the place of what is stored.
        internal bool IsFree => _state switch
        {
            StoredState.Unknown => false,
            StoredState.None => true,
            _ => _game is { } game ? _known.Contains(game) : _givenUp
        };

        internal AutoSlot(ISaveBackend backend)
        {
            _saves = new Shared.Persistence.Saves(backend);
            _document = _saves.Open(GameSaves.Named(Name));
        }

        // For a screen that offers the game to the player.
        internal async Task<StoredGame> LoadAsync(ShipCatalog catalog)
        {
            var stored = await ReadAsync(catalog);
            _givenUp = false;
            if (_game is { } game)
            {
                _known.Add(game);
            }
            return stored;
        }

        // It looked whole, but the flight could not take it.
        internal void Refuse()
        {
            _known.Clear();
        }

        // The player starts a new game, knowing what is stored. What nobody could read then is not given up.
        internal void GiveUp()
        {
            if (_game is { } game)
            {
                _known.Add(game);
            }
            else
            {
                _givenUp = _state is not (StoredState.Unknown or StoredState.None);
            }
        }

        // Looks again if the slot is not free. Null if it is now, or why not.
        internal async Task<string> PrepareAsync(ShipCatalog catalog)
        {
            if (IsFree)
            {
                return null;
            }
            var stored = await ReadAsync(catalog);
            return IsFree ? null : stored.Detail ?? $"Another game is stored: {_state}.";
        }

        // Only while the slot is free. The save belongs to the slot from here on.
        internal async Task<string> SaveAsync(GameSave save)
        {
            if (!IsFree)
            {
                throw new InvalidOperationException($"The automatic slot is not free: {_state}.");
            }
            // The store never writes over what it cannot read. It goes only now, when there is something to take its place.
            if (_state is StoredState.Older or StoredState.Damaged or StoredState.Newer)
            {
                var gone = await _document.DeleteAsync();
                if (gone.Status is not (SaveStatus.Done or SaveStatus.Missing))
                {
                    return LookAgain(gone);
                }
                // Another save may be asked for before this one is stored, and must not remove it.
                (_state, _game) = (StoredState.None, null);
            }
            var answer = await _document.SaveAsync(save);
            if (answer.Status != SaveStatus.Done)
            {
                return LookAgain(answer);
            }
            (_state, _game, _givenUp) = (StoredState.Ready, save.Game, false);
            _known.Add(save.Game);
            return null;
        }

        // Every save asked for is on the disk when this returns.
        internal void Flush()
        {
            _saves.FlushAsync();
        }

        // Someone else may have written there. That is known before the next try.
        private string LookAgain(SaveAnswer<GameSave> answer)
        {
            (_state, _game) = (StoredState.Unknown, null);
            return $"{answer.Status}: {answer.Detail}";
        }

        private async Task<StoredGame> ReadAsync(ShipCatalog catalog)
        {
            var stored = StoredGame.Read(await _document.LoadAsync(), catalog);
            (_state, _game) = (stored.State, stored.Save?.Game);
            return stored;
        }
    }
}
