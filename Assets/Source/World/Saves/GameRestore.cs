using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Saves
{
    // Puts a saved game into a flight scene that has just loaded, before its next step. The clay of the ships is not part of it.
    internal sealed class GameRestore
    {
        private readonly EntityManager _manager;
        private readonly GameSave _save;
        private readonly SavedPlaces _places;
        private readonly Dictionary<int, Fitting> _fittings = new();

        private GameRestore(EntityManager manager, GameSave save, ShipCatalog catalog, Func<ShipBlueprint, float> measure,
            Func<int, ShipBalance> balance)
        {
            _manager = manager;
            _save = save;
            _places = new SavedPlaces(manager);
            var prefab = GameWorld.Get<ShipSlip>(manager).Prefab;
            foreach (var design in save.Designs)
            {
                design.Blueprint.TryDerive(catalog, out var specs, out _);
                CheckDrive(ref specs, design.BurnSeconds, balance?.Invoke(design.Number));
                var reach = measure(design.Blueprint);
                var grounded = !specs.Flightworthy || !FirstTrip.CanFinish(specs, reach);
                specs = grounded ? specs.Borrow(ShipSpecs.Of(manager, prefab)) : specs;
                if (!specs.Flightworthy)
                {
                    throw new InvalidOperationException($"Design {design.Number} cannot fly even with borrowed parts: {specs.Missing}.");
                }
                _fittings.Add(design.Number, new Fitting
                {
                    Blueprint = design.Blueprint, Reach = reach, BurnSeconds = design.BurnSeconds, Grounded = grounded, Specs = specs
                });
            }
        }

        private static void CheckDrive(ref ShipSpecs specs, float savedTime, ShipBalance? balance)
        {
            if (balance is { Flies: false })
            {
                specs.Unbalance();
                return;
            }
            var time = savedTime > 0 ? savedTime : balance?.BurnSeconds ?? 0;
            if (time > 0)
            {
                specs.Balance(time);
            }
        }

        // Launches and refits that are still open belong to the game before, and have to be gone.
        internal static bool IsReady(EntityManager manager)
        {
#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
            // The saved game may have answered a deal of the same number, and the loan would never come.
            if (CashCredit.Pending(manager))
            {
                return false;
            }
#endif
            return GameWorld.Has<ShipSlip>(manager) && GameWorld.Has<ShipSelection>(manager) &&
                SavedPlaces.AreThere(manager) && !GameWorld.Has<ShipLaunch>(manager) && !GameWorld.Has<ShipRefit>(manager) &&
                !GameWorld.Has<RefitBay>(manager);
        }

        // Only for a save without a problem or a fault, see GameSaves. Ships and cells that are there make way. Measure says how
        // far the clay of a design reaches in orbit, see ShipDesign.Reach.
        internal static void Apply(EntityManager manager, GameSave save, ShipCatalog catalog, Func<ShipBlueprint, float> measure,
            Func<int, ShipBalance> balance = null)
        {
            if (!IsReady(manager))
            {
                throw new InvalidOperationException("The world is not ready for a saved game.");
            }
            if (GameSaves.FindFault(save, catalog) is var fault && fault != ShipFault.None)
            {
                throw new ArgumentException($"This game cannot be loaded: {fault}.", nameof(save));
            }
            // What a design turns out to be is worked out here. If that fails, the running game is still whole.
            var restore = new GameRestore(manager, save, catalog, measure, balance);
            restore.RestoreLedger();
            restore._places.Restore(save);
            restore.RestoreShips();
        }

        private void RestoreLedger()
        {
            var clock = GameWorld.Get<GameDynamics>(_manager);
            clock.Resume(_save.Elapsed);
            GameWorld.Set(_manager, clock);
            // The cheat stays on, and takes back later what it has lent.
            var lent = GameWorld.Get<Ledger>(_manager).Lent;
            GameWorld.Set(_manager, new GameResources { Cash = _save.Cash + lent });
            GameWorld.Set(_manager, new Ledger
            {
                Game = _save.Game, Cheated = _save.Cheated || lent != 0, OwnSave = _save.OwnSave,
                LastDeal = _save.LastDeal, LastShip = _save.LastShip, LastDesign = _save.LastDesign, Lent = lent
            });
            var settled = _manager.GetBuffer<SettledDeal>(GameWorld.Find<Ledger>(_manager));
            settled.Clear();
            foreach (var deal in _save.Deals)
            {
                settled.Add(new SettledDeal { Value = new Deal { Id = deal.Id, State = deal.State, Reason = deal.Reason } });
            }
        }

        private void RestoreShips()
        {
            using (var query = _manager.CreateEntityQuery(typeof(ShipNumber)))
            {
                using var old = query.ToEntityArray(Allocator.Temp);
                _manager.DestroyEntity(old);
            }
            var slip = GameWorld.Get<ShipSlip>(_manager);
            slip.Used = true;
            GameWorld.Set(_manager, slip);
            var chosen = Entity.Null;
            foreach (var saved in _save.Ships)
            {
                var ship = RestoreShip(saved, slip);
                chosen = chosen == Entity.Null || saved.Number == _save.Chosen ? ship : chosen;
            }
            GameWorld.Set(_manager, new ShipSelection { Ship = chosen });
        }

        private Entity RestoreShip(SavedShip saved, in ShipSlip slip)
        {
            var fitting = _fittings[saved.Design];
            var (specs, grounded) = (fitting.Specs, fitting.Grounded);
            var ship = slip.Build(_manager, new Orbiter(saved.Orbit), saved.Number);
            specs.Outfit(_manager, ship, saved.Name);
            ShipDesign.Store(_manager, ship, fitting.Blueprint, saved.Price, fitting.Reach, saved.Design,
                fitting.BurnSeconds);
            if (grounded)
            {
                _manager.AddComponent<Grounded>(ship);
            }
            if (saved.Refitted)
            {
                _manager.AddComponentData(ship, new LastRefit { Sale = saved.RefitSale });
            }
            // A tap on a place that is gone since is no order.
            var place = _places.Find(saved.Order.Place);
            _manager.SetComponentData(ship, new CollectRequest
            {
                Pending = saved.Order.Pending && !IsLost(saved.Order.Place, place), Action = saved.Order.Asked, Place = place
            });
            RestoreOrder(ship, saved, specs.Collector, grounded);
            RestoreLoad(ship, saved, specs);
            return ship;
        }

        private void RestoreOrder(Entity ship, SavedShip saved, Collector order, bool grounded)
        {
            order.Phase = saved.Order.Phase;
            order.Action = saved.Order.Action;
            order.PickupIn = saved.Order.PickupIn;
            order.Target = _places.Find(saved.Order.Target);
            order.Refill.Due = saved.Order.FuelDue;
            order.LastSale = new CargoSale
            {
                Number = saved.LastSale.Number, Cells = saved.LastSale.Cells, Paid = saved.LastSale.Paid,
                Buyer = _places.Find(saved.LastSale.Buyer)
            };
            var flight = new OrbitTransfer(saved.Flight);
            if (grounded || IsLost(saved.Order.Target, order.Target))
            {
                order.Finish();
                // Once ignited, both burns are committed.
                flight = flight.AwaitsIgnition ? flight.StopWaiting() : flight;
            }
            // Also what a save before the next step would find.
            order.Berthed = saved.Berthed && order.Phase == CollectionPhase.Idle && flight.Remaining <= 0;
            _manager.SetComponentData(ship, order);
            _manager.SetComponentData(ship, flight);
            if (order.Berthed)
            {
                // Its parts may reach farther than before, or less far.
                StationBerth.Moor(_manager, ship);
            }
        }

        // Cargo beyond a smaller hold stays. Fuel and charge do not. Nothing is added: fuel has to be paid for.
        private void RestoreLoad(Entity ship, SavedShip saved, in ShipSpecs specs)
        {
            _manager.SetComponentData(ship, new ShipCargo { Capacity = specs.CargoCapacity, Count = saved.Cells });
            var battery = specs.Energy;
            battery.Remaining = saved.Charge;
            battery.OpenSeconds = saved.OpenSeconds;
            battery.Recovering = saved.Recovering;
            battery = battery.Fit(specs.Energy);
            // Paid for at ignition, so it stays what it was then. A trip that was dropped needs none.
            battery.Kept = _manager.GetComponentData<OrbitTransfer>(ship).Remaining > 0 ? math.min(battery.Remaining, saved.Kept) : 0;
            _manager.SetComponentData(ship, battery);
            var fuel = specs.Fuel;
            fuel.Remaining = math.min(fuel.Capacity, saved.Fuel);
            if (_manager.GetComponentData<Collector>(ship).Phase == CollectionPhase.Idle)
            {
                // Its order was dropped, but this is paid for.
                fuel.Add(saved.Order.FuelDue);
            }
            _manager.SetComponentData(ship, fuel);
        }

        private static bool IsLost(in SavedStation saved, Entity found)
        {
            return !saved.Nowhere && found == Entity.Null;
        }

        // A design with the parts of today.
        private struct Fitting
        {
            public ShipBlueprint Blueprint;
            public ShipSpecs Specs;
            public float Reach;
            // As it was saved.
            public float BurnSeconds;
            // It cannot fly any more, so some of the specs are borrowed.
            public bool Grounded;
        }
    }
}
