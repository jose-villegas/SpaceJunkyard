using System.Collections.Generic;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;

namespace SpaceJunkyard.Tests.Flight
{
    // Stands in for the flight: as many stations as a test wants, and none of them takes an order.
    internal sealed class StationsAround : IStationListSource
    {
        internal readonly List<PlaceOffer> Places = new();

        public ShipFuel Fuel => new(2);
        public ShipCargo Cargo => new() { Capacity = 24 };
        public long Cash => 0;

        internal StationsAround Add(StationRoles roles, double readyIn = 0)
        {
            Places.Add(new PlaceOffer
            {
                Station = new Entity { Index = Places.Count + 1, Version = 1 }, Roles = roles, FuelPrice = 45, CellPrice = 10, Cells = 20,
                PocketReadyIn = readyIn
            });
            return this;
        }

        public string NameOf(Entity station)
        {
            return $"S{station.Index}";
        }

        public string KeyOf(Entity station)
        {
            return $"Earth/0/{station.Index}";
        }

        public NativeList<PlaceOffer> Offers(OrderAction purpose)
        {
            var offers = new NativeList<PlaceOffer>(Allocator.Temp);
            Places.ForEach(place => offers.Add(place));
            return offers;
        }

        public bool Send(OrderAction action, Entity station)
        {
            return false;
        }
    }
}
