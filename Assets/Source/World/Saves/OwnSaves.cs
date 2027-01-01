using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Shared.Persistence;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.World.Saves
{
    internal enum OwnSaveResult
    {
        Done,
        // Every place is taken, and none of them is this game's.
        Full,
        Failed
    }

    // The saves that the player makes. A game goes back to the one it was last saved to or loaded from, and nothing else is
    // ever written over. Only what is certain to be unreadable makes way, once its place is needed.
    internal sealed class OwnSaves
    {
        internal const int Most = 10;
        internal const string Prefix = "save-";

        private readonly ISaves _saves;

        // Why the last save failed, for a log.
        internal string Problem { get; private set; }

        internal OwnSaves(ISaveBackend backend)
        {
            _saves = new Shared.Persistence.Saves(backend);
        }

        // Whether the player would lose nothing without this state. Time alone does not count. Up to ten files, so a worker
        // reads them.
        internal async Task<bool> HoldsAsync(GameSave save, ShipCatalog catalog, CancellationToken ct = default)
        {
            var numbers = await ListAsync(true, ct);
            var (_, stored) = numbers == null ? default : await FindAsync(save, numbers, catalog, true, ct);
            return stored != null && IsSameState(stored, save);
        }

        // The state is told which save it went to.
        internal async Task<OwnSaveResult> SaveAsync(GameSave save, ShipCatalog catalog)
        {
            var (result, number) = await PrepareAsync(save, catalog);
            return result == OwnSaveResult.Done ? await WriteAsync(save, number) : result;
        }

        // Find the place before the player asks to write. An existing place has already been read, so the document knows
        // the revision it may replace.
        internal async Task<(OwnSaveResult Result, int Number)> PrepareAsync(GameSave save, ShipCatalog catalog)
        {
            var numbers = await ListAsync();
            if (numbers == null)
            {
                return (OwnSaveResult.Failed, 0);
            }
            var (number, stored) = await FindAsync(save, numbers, catalog);
            if (stored == null)
            {
                number = numbers.Count < Most ? numbers.Append(save.OwnSave).Max() + 1 : await GiveUpUnreadableAsync(numbers);
                if (number == 0)
                {
                    return (OwnSaveResult.Full, 0);
                }
            }
            return (OwnSaveResult.Done, number);
        }

        internal async Task<(bool Holds, OwnSaveResult Result, int Number)> InspectAsync(GameSave save, ShipCatalog catalog,
            CancellationToken ct)
        {
            var numbers = await ListAsync(true, ct);
            if (numbers == null)
            {
                return (false, OwnSaveResult.Failed, 0);
            }
            var (number, stored) = await FindAsync(save, numbers, catalog, true, ct);
            if (stored != null)
            {
                return (IsSameState(stored, save), OwnSaveResult.Done, number);
            }
            number = numbers.Count < Most ? numbers.Append(save.OwnSave).Max() + 1 : await GiveUpUnreadableAsync(numbers, true, ct);
            return (false, number > 0 ? OwnSaveResult.Done : OwnSaveResult.Full, number);
        }

        internal Task<SaveAnswer<GameSave>> Enqueue(GameSave save, int number) => Open(number).SaveAsync(save.ForOwnSlot(number));

        // Goes straight into the store's queue, with no reads before it that a pause could interrupt.
        internal async Task<OwnSaveResult> WriteAsync(GameSave save, int number)
        {
            var answer = await Enqueue(save, number);
            if (answer.Status == SaveStatus.Done)
            {
                save.OwnSave = number;
                return OwnSaveResult.Done;
            }
            Problem = $"{answer.Status}: {answer.Detail}";
            return OwnSaveResult.Failed;
        }

        // Every save asked for is on the disk when this returns.
        internal void Flush()
        {
            _saves.FlushAsync();
        }

        // The save this game belongs to, if it is still there and can be read. An automatic state from before the first one
        // was made does not know its number, so that one is looked for.
        private async Task<(int Number, GameSave Stored)> FindAsync(GameSave save, List<int> numbers, ShipCatalog catalog,
            bool onWorker = false, CancellationToken ct = default)
        {
            var candidates = save.OwnSave > 0 ? numbers.Where(number => number == save.OwnSave) : numbers.OrderByDescending(number => number);
            foreach (var number in candidates.ToArray())
            {
                var document = Open(number);
                ct.ThrowIfCancellationRequested();
                var answer = await (onWorker ? document.LoadOnWorkerAsync() : document.LoadAsync(ct));
                ct.ThrowIfCancellationRequested();
                var stored = StoredGame.Read(answer, catalog);
                if (stored.State == StoredState.Ready && stored.Save.Game == save.Game)
                {
                    return (number, stored.Save);
                }
            }
            return default;
        }

        // One that is damaged or of an earlier version, with no state before it that loads. The next save takes its place. Not one
        // of a newer version, nor one that could not be read at that moment. 0 if there is none.
        private async Task<int> GiveUpUnreadableAsync(List<int> numbers, bool onWorker = false, CancellationToken ct = default)
        {
            foreach (var number in numbers)
            {
                var document = Open(number);
                ct.ThrowIfCancellationRequested();
                var answer = await (onWorker ? document.LoadOnWorkerAsync() : document.LoadAsync(ct));
                ct.ThrowIfCancellationRequested();
                if (answer.Status == SaveStatus.Unreadable && !answer.TryGetCurrent(out _))
                {
                    document.GiveUp(answer);
                    return number;
                }
            }
            return 0;
        }

        // Null if that is not known. What cannot be read is among them.
        private async Task<List<int>> ListAsync(bool onWorker = false, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var list = await (onWorker ? _saves.ListOnWorkerAsync(Prefix) : _saves.ListAsync(Prefix, ct));
            ct.ThrowIfCancellationRequested();
            if (list.Status != SaveStatus.Done)
            {
                Problem = $"{list.Status}: {list.Detail}";
                return null;
            }
            var numbers = new List<int>();
            foreach (var name in list.Names)
            {
                if (int.TryParse(name[Prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    numbers.Add(number);
                }
            }
            return numbers;
        }

        private ISaveDocument<GameSave> Open(int number)
        {
            return _saves.Open(GameSaves.Named(Prefix + number.ToString(CultureInfo.InvariantCulture)));
        }

        // The same deals, orders, cargo and fuel.
        private static bool IsSameState(GameSave one, GameSave other)
        {
            return one.LastDeal == other.LastDeal && one.Cash == other.Cash && one.Ships.Length == other.Ships.Length &&
                one.Ships.Zip(other.Ships, IsSameState).All(same => same);
        }

        private static bool IsSameState(SavedShip one, SavedShip other)
        {
            return (one.Number, one.Design, one.Cells, one.Fuel.Bits, one.LastSale.Number) ==
                (other.Number, other.Design, other.Cells, other.Fuel.Bits, other.LastSale.Number) &&
                (one.Order.Phase == other.Order.Phase, one.Order.Action, one.Order.Pending, one.Order.Asked, one.Order.Place.ToString()) ==
                (true, other.Order.Action, other.Order.Pending, other.Order.Asked, other.Order.Place.ToString());
        }
    }
}
