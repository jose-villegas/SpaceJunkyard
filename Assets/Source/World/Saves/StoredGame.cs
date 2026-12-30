using System;
using Shared.Persistence;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.World.Saves
{
    internal enum StoredState
    {
        // It is not known what is stored, so nothing may be written.
        Unknown,
        None,
        Ready,
        // Damaged, but the state before it can be loaded.
        Older,
        Damaged,
        // Stored by a later version of the game.
        Newer,
        // Whole, but this version cannot build one of its ships.
        Unfit
    }

    // What a slot holds, for a screen that offers it.
    internal sealed class StoredGame
    {
        internal StoredState State { get; }
        // Only if it can be loaded.
        internal GameSave Save { get; }
        // The store's mark of this very state. Null if none can be read.
        internal string Revision { get; }
        // By the clock of the device.
        internal DateTime SavedAtUtc { get; }
        // Why it is unfit.
        internal ShipFault Fault { get; }
        // For a log.
        internal string Detail { get; }
        internal bool Loadable => Save != null;

        private StoredGame(StoredState state, Saved<GameSave> saved, ShipFault fault, string detail)
        {
            State = state;
            Fault = fault;
            Detail = detail;
            if (saved != null)
            {
                Save = state is StoredState.Ready or StoredState.Older ? saved.Value : null;
                (Revision, SavedAtUtc) = (saved.Revision, saved.SavedAtUtc);
            }
        }

        internal static StoredGame Read(SaveAnswer<GameSave> answer, ShipCatalog catalog)
        {
            answer.TryGetCurrent(out var saved);
            var fault = saved == null ? ShipFault.None : GameSaves.FindFault(saved.Value, catalog);
            var state = answer.Status switch
            {
                SaveStatus.Done => fault == ShipFault.None ? StoredState.Ready : StoredState.Unfit,
                SaveStatus.Missing => StoredState.None,
                SaveStatus.NewerVersion => StoredState.Newer,
                SaveStatus.Unreadable => saved != null && fault == ShipFault.None ? StoredState.Older : StoredState.Damaged,
                _ => StoredState.Unknown
            };
            return new StoredGame(state, saved, fault, answer.Detail);
        }
    }
}
