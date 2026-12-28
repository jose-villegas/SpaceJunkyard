using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;

namespace SpaceJunkyard.Presentation
{
    // What the ship in view can be told to do, where, and what that would take.
    internal partial class SalvageHudSystem : IStationListSource
    {
        private readonly Dictionary<Entity, string> _named = new();
        private PlaceSearch _places;
        private EntityQuery _stations;
        // The station whose way is shown, and what the ship would do there.
        private (OrderAction Purpose, Entity Station) _looking;

        // From the scene, as this system has no asset of its own.
        internal StationNames StationNames { private get; set; }
        // Of the order that the ship has, or none.
        internal Entity Destination { get; private set; }

        ShipFuel IStationListSource.Fuel => Read<ShipFuel>();
        ShipCargo IStationListSource.Cargo => Read<ShipCargo>();
        long IStationListSource.Cash => Cash;

        string IStationListSource.NameOf(Entity station)
        {
            return StationName(station);
        }

        string IStationListSource.KeyOf(Entity station)
        {
            return EntityManager.HasComponent<StationId>(station) ? EntityManager.GetComponentData<StationId>(station).ToString() : "";
        }

        NativeList<PlaceOffer> IStationListSource.Offers(OrderAction purpose)
        {
            if (!EntityManager.HasComponent<Collector>(Selected))
            {
                return new NativeList<PlaceOffer>(Allocator.Temp);
            }
            var now = SystemAPI.GetSingleton<GameDynamics>().ElapsedTime;
            if (purpose == OrderAction.None)
            {
                return _places.Look(EntityManager, Selected, now);
            }
            var offers = _places.List(EntityManager, Selected, purpose, now);
            for (var i = 0; i < offers.Length; i++)
            {
                var offer = offers[i];
                offer.Order = TryOrderBlock(purpose, out var block, offer.Station) ? block : OrderBlock.Busy;
                offers[i] = offer;
            }
            return offers;
        }

        bool IStationListSource.Send(OrderAction action, Entity station)
        {
            return Request(action, station);
        }

        // Without a place the ship takes the one it reaches first.
        internal bool Request(OrderAction action, Entity place = default)
        {
            if (!TryOrderBlock(action, out var block, place) || block != OrderBlock.None)
            {
                return false;
            }
            SystemAPI.SetComponent(Selected, new CollectRequest { Pending = true, Action = action, Place = place });
            return true;
        }

        internal bool OpenYard()
        {
            return TryOrderBlock(OrderAction.Refit, out var block) && block == OrderBlock.None &&
                RefitBay.TryOpen(EntityManager, Selected);
        }

        // Whether it can be ordered as far as the ship goes. The list of its places knows the rest.
        internal bool Can(OrderAction action)
        {
            return Selected != Entity.Null && action switch
            {
                OrderAction.Collect => _orders.Collect,
                OrderAction.Sell => _orders.Sell,
                OrderAction.Refuel => _orders.Refuel,
                _ => AtYard && Cargo.Count == 0 ? _orders.Refit : OrderBlock.Busy
            } == OrderBlock.None;
        }

        // False without a ship, and for a refit anywhere but in the berth of a habitat after a sale. Without a place it tells
        // whether the ship would go anywhere for it, as its command does.
        internal bool TryOrderBlock(OrderAction action, out OrderBlock block, Entity? place = null)
        {
            block = OrderBlock.None;
            if (!SystemAPI.TryGetSingleton<ShipSelection>(out var selection) ||
                selection.Resolve(EntityManager) != Selected || !SystemAPI.HasComponent<CollectRequest>(Selected))
            {
                return false;
            }
            var ship = SystemAPI.GetComponent<Collector>(Selected);
            var cargo = SystemAPI.GetComponent<ShipCargo>(Selected);
            if (action == OrderAction.Refit && (cargo.Count != 0 || !ship.Berthed || !SystemAPI.HasComponent<ShipDesign>(Selected)))
            {
                return false;
            }
            var battery = SystemAPI.GetComponent<ShipEnergy>(Selected);
            var request = SystemAPI.GetComponent<CollectRequest>(Selected);
            SystemAPI.TryGetComponent<OrbitTransfer>(Selected, out var flight);
            block = CollectRequest.Check(action, Free(Selected, ship, action, place), battery.Powered, cargo, SystemAPI.GetComponent<ShipFuel>(Selected),
                request.Pending, FleetShip.Empty(battery.Powered, flight));
            return true;
        }

        // A grounded ship takes no orders. It goes to a habitat by itself, and only a refit there helps it.
        private bool Free(Entity entity, in Collector ship, OrderAction action, Entity? place = null)
        {
            return (action == OrderAction.Refit || !SystemAPI.HasComponent<Grounded>(entity)) &&
                (place is { } there ? ship.Takes(action, there) : ship.Free);
        }

        // Shows the way there until another is chosen, or none.
        internal void ShowWay(OrderAction purpose, Entity station)
        {
            _looking = (purpose, station);
        }

        internal string StationName(Entity station)
        {
            if (!EntityManager.HasComponent<StationId>(station))
            {
                return "";
            }
            if (!_named.TryGetValue(station, out var name))
            {
                NameStations();
                name = _named.GetValueOrDefault(station, "");
            }
            return name;
        }

        // All of them at once, as those that the list does not know share its free names. One that is switched off keeps its own.
        private void NameStations()
        {
            _named.Clear();
            using var stations = _stations.ToEntityArray(Allocator.Temp);
            var places = stations.ToDictionary(station => station, station => EntityManager.GetComponentData<StationId>(station));
            var given = StationNames != null ? StationNames.Give(places.Values) : null;
            foreach (var (station, place) in places)
            {
                _named[station] = given != null ? given[place.ToString()] : place.ToString();
            }
        }

        // In place of the trip that the ship has not begun.
        private void Preview(ref TripSnapshot trip)
        {
            var (purpose, station) = _looking;
            if (station == Entity.Null || !SystemAPI.HasComponent<StationId>(station))
            {
                return;
            }
            trip.Anchor = station;
            trip.Goal = purpose switch
            {
                OrderAction.Refuel => TripGoal.Depot,
                OrderAction.Sell or OrderAction.Refit => TripGoal.Buyer,
                _ => TripGoal.Pocket
            };
            trip.Previewed = true;
            trip.TargetBody = Entity.Null;
            trip.Destination = default;
            Aim(ref trip);
            if (trip.Destination.Radius > 0 && trip.TargetBody == trip.Body)
            {
                var ship = PlaceSearch.Visit(EntityManager, trip.Ship);
                trip.Flight = OrbitTransfer.Plan(ship.Orbit, trip.Destination, ship.Mass, ship.Craft.BurnSeconds, ship.Preparation);
            }
        }

        private T Read<T>() where T : unmanaged, IComponentData
        {
            return EntityManager.HasComponent<T>(Selected) ? EntityManager.GetComponentData<T>(Selected) : default;
        }

        private (OrderBlock Collect, OrderBlock Sell, OrderBlock Refit, OrderBlock Refuel) ReadOrders(Entity entity, Collector ship,
            ShipCargo cargo, bool powered, in OrbitTransfer flight)
        {
            var pending = SystemAPI.TryGetComponent<CollectRequest>(entity, out var request) && request.Pending;
            var empty = FleetShip.Empty(powered, flight);
            var fuel = SystemAPI.GetComponent<ShipFuel>(entity);
            return (Check(OrderAction.Collect), Check(OrderAction.Sell), Check(OrderAction.Refit), Check(OrderAction.Refuel));

            OrderBlock Check(OrderAction action)
            {
                return CollectRequest.Check(action, Free(entity, ship, action), powered, cargo, fuel, pending, empty);
            }
        }
    }
}
