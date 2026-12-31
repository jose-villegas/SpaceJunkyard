using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Garbage
{
    // Looks up what PlaceList has to know about a ship and the stations around its body.
    internal readonly struct PlaceSearch
    {
        private readonly EntityQuery _ships;

        internal PlaceSearch(EntityManager manager)
        {
            _ships = manager.CreateEntityQuery(typeof(Collector), typeof(Orbiter), typeof(OrbitTransfer));
        }

        // As of now. Whoever asks disposes of the list.
        internal NativeList<PlaceOffer> List(EntityManager manager, Entity ship, OrderAction action, double now)
        {
            var offers = new NativeList<PlaceOffer>(Allocator.Temp);
            using var places = Survey(manager, ship, action, now);
            if (places.Length > 0)
            {
                PlaceList.Fill(Visit(manager, ship), action, places.AsArray(), ref offers);
            }
            return offers;
        }

        // Only what the stations do and have, for a list that sends nobody. Whoever asks disposes of it.
        internal NativeList<PlaceOffer> Look(EntityManager manager, Entity ship, double now)
        {
            var offers = new NativeList<PlaceOffer>(Allocator.Temp);
            using var places = Survey(manager, ship, OrderAction.None, now);
            PlaceList.Look(places.AsArray(), ref offers);
            return offers;
        }

        // The stations around the body that the ship is at.
        private NativeList<Place> Survey(EntityManager manager, Entity ship, OrderAction action, double now)
        {
            var places = new NativeList<Place>(Allocator.Temp);
            var body = manager.GetComponentData<OrbiterPoint>(ship).Body;
            if (!manager.HasBuffer<OrbitalAreaBufferEntry>(body))
            {
                return places;
            }
            using var others = FindOthers(manager, ship);
            var reach = StationBerth.Reach(manager, ship);
            foreach (var area in manager.GetBuffer<OrbitalAreaBufferEntry>(body, true))
            {
                if (TrySurvey(manager, area.Entity, body, action, reach, others, now, out var place))
                {
                    places.Add(place);
                }
            }
            return places;
        }

        // The ship as it would set off now.
        internal static Visitor Visit(EntityManager manager, Entity ship)
        {
            var body = manager.GetComponentData<OrbiterPoint>(ship).Body;
            return new Visitor
            {
                Body = body, Mass = manager.GetComponentData<Orbitable>(body).Mass,
                Orbit = manager.GetComponentData<Orbiter>(ship), Preparation = manager.GetComponentData<ShipEnergy>(ship).OpenSeconds,
                Trim = manager.GetComponentData<OrbitTransfer>(ship).Trim,
                Craft = new Craft
                {
                    Weight = manager.GetComponentData<ShipWeight>(ship), Fuel = manager.GetComponentData<ShipFuel>(ship),
                    Cargo = manager.GetComponentData<ShipCargo>(ship),
                    RatedBurnSeconds = manager.GetComponentData<Collector>(ship).BurnSeconds
                }
            };
        }

        // False for a slot of the ring without a station.
        private static bool TrySurvey(EntityManager manager, Entity anchor, Entity body, OrderAction action, float reach,
            in NativeList<OccupiedPlace> others, double now, out Place place)
        {
            place = default;
            if (!manager.HasComponent<GarbageSpawnControl>(anchor) || !manager.HasComponent<Orbiter>(anchor) ||
                !manager.HasComponent<GarbagePatch>(anchor) || !manager.GetComponentData<GarbagePatch>(anchor).IsActive)
            {
                return false;
            }
            var orbit = manager.GetComponentData<Orbiter>(anchor);
            place.Station = anchor;
            place.Body = body;
            place.Open = StationBerth.Online(manager, anchor, out var source);
            place.Pocket = manager.GetComponentData<GarbagePatch>(anchor).PocketOrbit(orbit);
            place.PocketTaken = !OccupiedPlace.IsFree(others, anchor, true, place.Pocket, reach);
            var cells = manager.GetBuffer<GarbageInstanceEntry>(anchor, true);
            place.PocketReadyIn = cells.IsEmpty ? double.PositiveInfinity : math.max(0, cells[0].ReadyAt - now);
            foreach (var cell in cells)
            {
                place.Cells += cell.ReadyAt <= now ? 1 : 0;
            }

            if (manager.HasComponent<CargoBuyer>(source.Station))
            {
                var buyer = manager.GetComponentData<CargoBuyer>(source.Station);
                place.Roles |= buyer.Price > 0 ? StationRoles.Buys : StationRoles.None;
                place.Roles |= manager.HasComponent<ShipBuilder>(source.Station) ? StationRoles.Refits : StationRoles.None;
                place.CellPrice = buyer.Price;
                place.BuyerBerth = buyer.Berth(orbit, reach);
            }
            if (manager.HasComponent<FuelDepot>(source.Station))
            {
                var depot = manager.GetComponentData<FuelDepot>(source.Station);
                place.Roles |= depot.FullTankSeconds > 0 ? StationRoles.Refuels : StationRoles.None;
                place.FuelPrice = depot.Price;
                place.DepotBerth = depot.Berth(orbit, reach);
            }
            place.BerthTaken = place.Roles != StationRoles.None &&
                !OccupiedPlace.IsFree(others, anchor, false, place.Berth(action), reach);
            return true;
        }

        private NativeList<OccupiedPlace> FindOthers(EntityManager manager, Entity self)
        {
            var places = new NativeList<OccupiedPlace>(4, Allocator.Temp);
            using var ships = _ships.ToEntityArray(Allocator.Temp);
            foreach (var ship in ships)
            {
                if (ship != self)
                {
                    OccupiedPlace.Add(ref places, manager.GetComponentData<Collector>(ship),
                        manager.GetComponentData<Orbiter>(ship), manager.GetComponentData<OrbitTransfer>(ship),
                        StationBerth.Reach(manager, ship));
                }
            }
            return places;
        }
    }
}
