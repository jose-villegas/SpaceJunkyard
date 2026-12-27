using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Entities;

namespace SpaceJunkyard.World.Saves
{
    internal enum SaveMoment
    {
        Ready,
        // Money and goods are apart until the ledger has answered and the ship is there. Ask again after the next step.
        Settling,
        // The first ship has yet to fly.
        NoShip,
        // A flight opened straight from the editor has a ship that no yard built.
        NoDesign
    }

    // Copies a running game into a document, at the end of a step. The document is the caller's, except for the designs: they
    // are shared with later ones and must not be changed.
    internal sealed class GameSnapshot
    {
        private readonly EntityManager _manager;
        private readonly EntityQuery _ships;
        private readonly EntityQuery _undesigned;
        private readonly EntityQuery _launches;
        private readonly EntityQuery _refits;
        private readonly SavedPlaces _places;
        // A design has hundreds of values and only changes in a refit.
        private List<KnownDesign> _known = new();

        internal GameSnapshot(EntityManager manager)
        {
            _manager = manager;
            _ships = manager.CreateEntityQuery(typeof(ShipNumber), typeof(Collector));
            _undesigned = manager.CreateEntityQuery(typeof(ShipNumber), ComponentType.Exclude<ShipDesign>());
            _launches = manager.CreateEntityQuery(typeof(ShipLaunch));
            _refits = manager.CreateEntityQuery(typeof(ShipRefit));
            _places = new SavedPlaces(manager);
        }

        internal SaveMoment TryTake(out GameSave save)
        {
            save = null;
            var moment = FindMoment();
            if (moment == SaveMoment.Ready)
            {
                save = Take();
            }
            return moment;
        }

        internal SaveMoment FindMoment()
        {
            if (!IsSettled())
            {
                return SaveMoment.Settling;
            }
            if (_ships.IsEmpty)
            {
                return SaveMoment.NoShip;
            }
            return _undesigned.IsEmpty ? SaveMoment.Ready : SaveMoment.NoDesign;
        }

        // Another number after every deal and order. What only takes its course does not change it.
        internal int Mark()
        {
            var ledger = GameWorld.Get<Ledger>(_manager);
            var mark = new HashCode();
            mark.Add(ledger.Game);
            mark.Add(ledger.LastDeal);
            using var ships = _ships.ToEntityArray(Allocator.Temp);
            foreach (var ship in ships)
            {
                var order = _manager.GetComponentData<Collector>(ship);
                var request = _manager.GetComponentData<CollectRequest>(ship);
                mark.Add((_manager.GetComponentData<ShipNumber>(ship).Value, order.LastSale.Number,
                    order.Phase == CollectionPhase.Idle, order.Action, request.Pending, request.Action, request.Place));
            }
            return mark.ToHashCode();
        }

        private bool IsSettled()
        {
            using var launches = _launches.ToComponentDataArray<ShipLaunch>(Allocator.Temp);
            foreach (var launch in launches)
            {
                if (launch.Deal.Waiting || launch.Due)
                {
                    return false;
                }
            }
            // An accepted one is fitted within the same answer.
            using var refits = _refits.ToComponentDataArray<ShipRefit>(Allocator.Temp);
            foreach (var refit in refits)
            {
                if (refit.Deal.Waiting)
                {
                    return false;
                }
            }
            using var orders = _ships.ToComponentDataArray<Collector>(Allocator.Temp);
            foreach (var order in orders)
            {
                if (order.Offer.Deal.Waiting || order.Refill.Deal.Waiting)
                {
                    return false;
                }
            }
            return true;
        }

        private GameSave Take()
        {
            var ledger = GameWorld.Get<Ledger>(_manager);
            var save = new GameSave
            {
                Game = ledger.Game, Cheated = ledger.Cheated, OwnSave = ledger.OwnSave,
                Elapsed = GameWorld.Get<GameDynamics>(_manager).ElapsedTime,
                Cash = GameWorld.Get<GameResources>(_manager).Cash - ledger.Lent,
                LastDeal = ledger.LastDeal, LastShip = ledger.LastShip, LastDesign = ledger.LastDesign,
                Deals = TakeDeals(), Ages = _places.TakeAges(), Pockets = _places.TakePockets()
            };
            TakeShips(save);
            return save;
        }

        private SavedDeal[] TakeDeals()
        {
            var settled = _manager.GetBuffer<SettledDeal>(GameWorld.Find<Ledger>(_manager), true);
            var deals = new SavedDeal[settled.Length];
            for (var i = 0; i < deals.Length; i++)
            {
                var deal = settled[i].Value;
                deals[i] = new SavedDeal { Id = deal.Id, State = deal.State, Reason = deal.Reason };
            }
            return deals;
        }

        private void TakeShips(GameSave save)
        {
            var chosen = GameWorld.Get<ShipSelection>(_manager).Ship;
            var used = new List<KnownDesign>();
            // In the order of the world, in which ships that plan within one step take their turns.
            using var ships = _ships.ToEntityArray(Allocator.Temp);
            save.Ships = new SavedShip[ships.Length];
            for (var i = 0; i < ships.Length; i++)
            {
                save.Ships[i] = TakeShip(ships[i]);
                save.Chosen = ships[i] == chosen ? save.Ships[i].Number : save.Chosen;
                if (!used.Exists(known => known.Saved.Number == save.Ships[i].Design))
                {
                    used.Add(FindDesign(ships[i], save.Ships[i].Name));
                }
            }
            _known = used;
            save.Designs = used.ConvertAll(known => known.Saved).ToArray();
        }

        private KnownDesign FindDesign(Entity ship, string name)
        {
            foreach (var known in _known)
            {
                if (known.Fits(_manager, ship))
                {
                    return known;
                }
            }
            return new KnownDesign(_manager, ship, name);
        }

        private SavedShip TakeShip(Entity ship)
        {
            var design = _manager.GetComponentData<ShipDesign>(ship);
            var energy = _manager.GetComponentData<ShipEnergy>(ship);
            var order = _manager.GetComponentData<Collector>(ship);
            var refitted = _manager.HasComponent<LastRefit>(ship);
            return new SavedShip
            {
                Number = _manager.GetComponentData<ShipNumber>(ship).Value,
                Name = _manager.GetComponentData<ShipName>(ship).Value.ToString(),
                Design = design.Number, Price = design.Price,
                Orbit = _manager.GetComponentData<Orbiter>(ship).Store(),
                Flight = _manager.GetComponentData<OrbitTransfer>(ship).Store(),
                Fuel = _manager.GetComponentData<ShipFuel>(ship).Remaining,
                Charge = energy.Remaining, Kept = energy.Kept, OpenSeconds = energy.OpenSeconds, Recovering = energy.Recovering,
                Cells = _manager.GetComponentData<ShipCargo>(ship).Count,
                Order = TakeOrder(order, _manager.GetComponentData<CollectRequest>(ship)),
                LastSale = new SavedSale
                {
                    Number = order.LastSale.Number, Cells = order.LastSale.Cells, Paid = order.LastSale.Paid,
                    Buyer = _places.Name(order.LastSale.Buyer)
                },
                Berthed = order.Berthed, Refitted = refitted, RefitSale = refitted ? _manager.GetComponentData<LastRefit>(ship).Sale : 0
            };
        }

        private SavedOrder TakeOrder(in Collector order, in CollectRequest request)
        {
            return new SavedOrder
            {
                Phase = order.Phase, Action = order.Action, PickupCutoff = order.PickupCutoff, NextAction = order.NextAction,
                Target = _places.Name(order.Target), FuelDue = order.Refill.Due,
                Pending = request.Pending, Asked = request.Action, Place = _places.Name(request.Place)
            };
        }

        private sealed class KnownDesign
        {
            private readonly ShipDesign _design;
            private readonly DesignPart[] _parts;

            internal SavedDesign Saved { get; }

            internal KnownDesign(EntityManager manager, Entity ship, string name)
            {
                _design = manager.GetComponentData<ShipDesign>(ship);
                _parts = manager.GetBuffer<DesignPart>(ship, true).AsNativeArray().ToArray();
                Saved = new SavedDesign
                {
                    Number = _design.Number, BurnSeconds = _design.BurnSeconds, Blueprint = ShipDesign.Read(manager, ship, name)
                };
            }

            // Numbers start again in every game, so the parts have to be the same as well.
            internal bool Fits(EntityManager manager, Entity ship)
            {
                var design = manager.GetComponentData<ShipDesign>(ship);
                return design.Number == _design.Number && design.Blend == _design.Blend &&
                    design.Join == _design.Join && design.BurnSeconds == _design.BurnSeconds && Bytes(_parts).SequenceEqual(
                        Bytes(manager.GetBuffer<DesignPart>(ship, true).AsNativeArray().AsReadOnlySpan()));
            }

            private static ReadOnlySpan<byte> Bytes(ReadOnlySpan<DesignPart> parts)
            {
                return MemoryMarshal.AsBytes(parts);
            }
        }
    }
}
