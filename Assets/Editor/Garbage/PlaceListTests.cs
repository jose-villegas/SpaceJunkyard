using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests.Garbage
{
    // The list alone, without a world.
    public class PlaceListTests
    {
        private const double Mass = 59721.68;
        private const StationRoles Everything = StationRoles.Refuels | StationRoles.Buys | StationRoles.Refits;
        private static readonly Entity Earth = Named(1000);
        private static readonly Entity Moon = Named(1001);

        [Test]
        public void EachOrderListsTheStationsWithItsRole([Values(0, 1, 2, 3, 4, 5, 6, 7)] int mix)
        {
            var roles = (StationRoles)mix;
            var places = new[] { Station(1, 44, 0.5, roles) };
            Assert.AreEqual((roles & StationRoles.Refuels) != 0, List(Ship(), OrderAction.Refuel, places).Any(), "Refuel");
            Assert.AreEqual((roles & StationRoles.Buys) != 0, List(Ship(), OrderAction.Sell, places).Any(), "Sell");
            Assert.AreEqual((roles & StationRoles.Refits) != 0, List(Ship(), OrderAction.Refit, places).Any(), "Refit");
            Assert.AreEqual(1, List(Ship(), OrderAction.Collect, places).Count, "Every station has a pocket");
            Assert.AreEqual(roles, List(Ship(), OrderAction.None, places).Single().Roles, "No order shows every station");
        }

        [Test]
        public void CollectGoesToThePocketAndTheOthersToTheBerth()
        {
            var place = Station(1, 60, 0.5, Everything);
            Assert.AreEqual(Trip(place.Pocket).TotalDeltaV, List(Ship(), OrderAction.Collect, place).Single().Trip.TotalDeltaV);
            foreach (var action in new[] { OrderAction.Sell, OrderAction.Refuel, OrderAction.Refit, OrderAction.None })
            {
                var trip = List(Ship(), action, place).Single().Trip;
                Assert.AreEqual(Trip(place.Berth(action)).Remaining, trip.Remaining, action.ToString());
            }
            var relay = Station(2, 60, 0.5, StationRoles.None);
            Assert.AreEqual(Trip(relay.Pocket).Remaining, List(Ship(), OrderAction.None, relay).Single().Trip.Remaining,
                "Without a role there is only the pocket");
        }

        [Test]
        public void FuelHasToCoverTheTripAndTheWayOnAtAnyHeight([Values(35, 44, 60)] double from,
            [Values(35, 44, 60)] double to, [Values(35, 44, 60)] double depot)
        {
            var buyer = Station(1, to, 2, StationRoles.Buys);
            var refill = Station(2, depot, 4, StationRoles.Refuels);
            var ship = Ship(from, tank: 100);
            var needed = OrbitTransfer.Plan(ship.Orbit, buyer.BuyerBerth, Mass).TotalDeltaV +
                OrbitTransfer.Plan(buyer.BuyerBerth, refill.DepotBerth, Mass).TotalDeltaV;
            ship.Craft.Fuel.Remaining = needed * 1.001;
            Assert.AreEqual(PlaceBlock.None, List(ship, OrderAction.Sell, buyer, refill).Single().Block);
            ship.Craft.Fuel.Remaining = needed * 0.999;
            var offer = List(ship, OrderAction.Sell, buyer, refill).Single();
            Assert.AreEqual(PlaceBlock.LowFuel, offer.Block);
            Assert.AreEqual(needed, offer.Needed, 1e-6, "One figure for the trip and the way on");
            Assert.AreEqual(PlaceBlock.None, List(ship, OrderAction.Sell, Station(1, to, 2, StationRoles.Buys | StationRoles.Refuels),
                refill).Single().Block, "A station that also refuels is its own way on");
        }

        [Test]
        public void AStationWithTwoBerthsIsReachedAtTheOneForTheOrder()
        {
            var place = Station(1, 60, 0.5, Everything);
            place.BuyerBerth = place.DepotBerth.Offset(0.3);
            foreach (var (action, berth) in new[]
                     {
                         (OrderAction.Refuel, place.DepotBerth), (OrderAction.Sell, place.BuyerBerth), (OrderAction.Refit, place.BuyerBerth)
                     })
            {
                Assert.AreEqual(Trip(berth).Remaining, List(Ship(), action, place).Single().Trip.Remaining, action.ToString());
            }
            var trip = Trip(place.BuyerBerth).TotalDeltaV;
            var onward = OrbitTransfer.Plan(place.BuyerBerth, place.DepotBerth, Mass).TotalDeltaV;
            Assert.Greater(onward, 1e-4);
            var offer = List(Ship(fuel: trip + onward / 2), OrderAction.Sell, place).Single();
            Assert.AreEqual(PlaceBlock.LowFuel, offer.Block, "The pump is a trip away");
            Assert.AreEqual(trip + onward, offer.Needed, 1e-6);
        }

        [Test]
        public void RefuelNeedsOnlyTheWayThere()
        {
            var depot = Station(1, 60, 2, StationRoles.Refuels);
            var ship = Ship(tank: 100);
            var needed = Trip(depot.DepotBerth).TotalDeltaV;
            ship.Craft.Fuel.Remaining = needed * 1.001;
            Assert.AreEqual(PlaceBlock.None, List(ship, OrderAction.Refuel, depot).Single().Block);
            ship.Craft.Fuel.Remaining = needed * 0.999;
            var offer = List(ship, OrderAction.Refuel, depot).Single();
            Assert.AreNotEqual(PlaceBlock.None, offer.Block);
            Assert.AreEqual(needed, offer.Needed, 1e-6);
        }

        [Test]
        public void EveryReasonIsTold()
        {
            var buyer = Station(1, 60, 2, StationRoles.Buys);
            var depot = Station(2, 44, 4, StationRoles.Refuels);
            var full = Ship(tank: 100);
            Assert.AreEqual(PlaceBlock.None, List(full, OrderAction.Sell, buyer, depot).Single().Block);
            Assert.AreEqual(PlaceBlock.NoDepot, List(full, OrderAction.Sell, buyer).Single().Block);

            var empty = Ship(tank: 100, fuel: 0);
            Assert.AreEqual(PlaceBlock.LowFuel, List(empty, OrderAction.Sell, buyer, depot).Single().Block);
            Assert.AreEqual(PlaceBlock.TooFar, List(Ship(tank: 1e-6), OrderAction.Sell, buyer, depot).Single().Block);

            var closed = buyer;
            closed.Open = false;
            Assert.AreEqual(PlaceBlock.Closed, List(full, OrderAction.Sell, closed, depot).Single().Block);
            depot.Open = false;
            Assert.AreEqual(PlaceBlock.NoDepot, List(full, OrderAction.Sell, buyer, depot).Single().Block,
                "A closed depot is no way on");

            var away = buyer;
            away.Body = Moon;
            Assert.AreEqual(PlaceBlock.NoRoute, List(full, OrderAction.Sell, away).Single().Block);
            depot.Open = true;
            depot.Body = Moon;
            Assert.AreEqual(PlaceBlock.NoDepot, List(full, OrderAction.Sell, buyer, depot).Single().Block,
                "A depot around another body is no way on");
        }

        [Test]
        public void AShipThatIsThereNeedsNoFuel()
        {
            var buyer = Station(1, 44, 2, StationRoles.Buys);
            var ship = Ship(tank: 100, fuel: 0);
            ship.Orbit = buyer.BuyerBerth;
            var offer = List(ship, OrderAction.Sell, buyer).Single();
            Assert.AreEqual((PlaceBlock.None, 0d, 0d, 0d), (offer.Block, offer.Fuel, offer.Needed, offer.Seconds));
        }

        [Test]
        public void AFullHoldCountsForTheWayOnOnlyAfterAPickup()
        {
            var pocket = Station(1, 60, 2, StationRoles.Buys);
            var depot = Station(2, 44, 4, StationRoles.Refuels);
            var ship = Ship();
            ship.Craft.Weight = new ShipWeight { Dry = 8.6, PerCell = 0.1, PerFuel = 13.333333, Exhaust = 0.73, Rated = 9.6 };
            ship.Craft.Cargo = new ShipCargo { Capacity = 24 };
            var weight = ship.Craft.Weight;
            var onward = OrbitTransfer.Plan(pocket.Pocket, depot.DepotBerth, Mass).TotalDeltaV;
            var trip = Trip(pocket.Pocket).TotalDeltaV;
            var asItCame = weight.Needed(trip, 0, weight.Needed(onward, 0));
            var loaded = weight.Needed(trip, 0, weight.Needed(onward, 24));
            Assert.Greater(loaded, asItCame);
            ship.Craft.Fuel = new ShipFuel(1) { Remaining = (asItCame + loaded) / 2 };
            var offer = List(ship, OrderAction.Collect, pocket, depot)[0];
            Assert.AreEqual(PlaceBlock.LowFuel, offer.Block);
            Assert.AreEqual(loaded, offer.Needed, 1e-9);
            ship.Craft.Fuel.Remaining = loaded * 1.001;
            Assert.AreEqual(PlaceBlock.None, List(ship, OrderAction.Collect, pocket, depot)[0].Block);
        }

        [Test]
        public void EachStationHasItsOwnPrices()
        {
            var cheap = Station(1, 44, 0, Everything);
            var dear = Station(2, 44, 0, Everything);
            cheap.FuelPrice = 0;
            cheap.CellPrice = 7;
            dear.FuelPrice = 600;
            dear.CellPrice = 10;
            var ship = Ship(tank: 0.15, fuel: 0);
            ship.Orbit = dear.BuyerBerth;
            ship.Craft.Cargo = new ShipCargo { Capacity = 24, Count = 20 };
            var offers = List(ship, OrderAction.None, cheap, dear);
            Assert.AreEqual((0L, 140L), (offers[0].Price, offers[0].Income));
            Assert.AreEqual((90L, 200L), (offers[1].Price, offers[1].Income), "A whole tank, without a stray dollar");
            Assert.AreEqual(PlaceBlock.None, offers[0].Block, "Free is not closed");
        }

        [Test]
        public void ThePriceCoversWhatTheTripBurns()
        {
            var depot = Station(1, 60, 2, StationRoles.Refuels);
            depot.FuelPrice = 600;
            var offer = List(Ship(tank: 100), OrderAction.Refuel, depot).Single();
            Assert.Greater(offer.Fuel, 0);
            Assert.AreEqual((long)math.ceil(offer.Fuel * 600), offer.Price);
        }

        [Test]
        public void APocketIsReachedOnceItHasCells()
        {
            var place = Station(1, 44, 2, StationRoles.Refuels);
            var trip = List(Ship(), OrderAction.Collect, place).Single();
            Assert.AreEqual(trip.Trip.Remaining, trip.Seconds);
            place.PocketReadyIn = trip.Seconds + 50;
            Assert.AreEqual(place.PocketReadyIn, List(Ship(), OrderAction.Collect, place).Single().Seconds);
            Assert.AreEqual(Trip(place.DepotBerth).Remaining, List(Ship(), OrderAction.Refuel, place).Single().Seconds,
                "The berth does not wait for cells");
        }

        [Test]
        public void WhatAStationHasIsKnownWithoutATripThere()
        {
            var place = Station(1, 44, 2, Everything);
            (place.Body, place.Cells, place.CellPrice, place.FuelPrice, place.PocketReadyIn) = (default, 7, 10, 600, 30);
            var offer = List(Ship(), OrderAction.None, place).Single();
            Assert.AreEqual(PlaceBlock.NoRoute, offer.Block);
            Assert.AreEqual((7, 10L, 600.0, 30.0), (offer.Cells, offer.CellPrice, offer.FuelPrice, offer.PocketReadyIn));

            var shut = place;
            shut.Open = false;
            using var places = new NativeArray<Place>(new[] { place, shut }, Allocator.Temp);
            var seen = new NativeList<PlaceOffer>(Allocator.Temp);
            PlaceList.Look(places, ref seen);
            Assert.AreEqual((PlaceBlock.None, PlaceBlock.Closed), (seen[0].Block, seen[1].Block));
            Assert.AreEqual((Everything, 7, 10L, 600.0, 30.0), (seen[0].Roles, seen[0].Cells, seen[0].CellPrice, seen[0].FuelPrice, seen[0].PocketReadyIn));
            Assert.AreEqual(0, seen[0].Trip.Remaining, "Nobody asked for a trip");
            seen.Dispose();
        }

        [Test]
        public void OnlyThePlaceThatAnotherShipHoldsIsTaken()
        {
            var place = Station(1, 44, 2, Everything);
            place.PocketTaken = true;
            Assert.IsTrue(List(Ship(), OrderAction.Collect, place).Single().Taken);
            Assert.IsFalse(List(Ship(), OrderAction.Sell, place).Single().Taken);
            place.PocketTaken = false;
            place.BerthTaken = true;
            Assert.IsFalse(List(Ship(), OrderAction.Collect, place).Single().Taken);
            Assert.IsTrue(List(Ship(), OrderAction.Sell, place).Single().Taken);
        }

        [Test]
        public void TheSoonestIsFreeAndInReach()
        {
            Assert.AreEqual(-1, Soonest());
            Assert.AreEqual(-1, Soonest(Offer(1, PlaceBlock.LowFuel)));
            Assert.AreEqual(1, Soonest(Offer(9), Offer(5), Offer(7)));
            Assert.AreEqual(2, Soonest(Offer(9), Offer(5, PlaceBlock.TooFar), Offer(7)));
            Assert.AreEqual(0, Soonest(Offer(9), Offer(5, taken: true), Offer(10)));
            Assert.AreEqual(1, Soonest(Offer(9, taken: true), Offer(5, taken: true)), "Better shared than never");
            Assert.AreEqual(0, Soonest(Offer(5), Offer(5)), "The first of two alike");

            // Nothing is on its way to any pocket.
            var (far, near) = (Offer(double.PositiveInfinity), Offer(double.PositiveInfinity));
            (far.Trip, near.Trip) = (Trip(new Orbiter(60, 2)), Trip(new Orbiter(44, 2)));
            if (far.Trip.Remaining < near.Trip.Remaining)
            {
                (far, near) = (near, far);
            }
            Assert.Greater(far.Trip.Remaining, near.Trip.Remaining);
            Assert.AreEqual(1, Soonest(far, near), "The nearest one to wait at");
            Assert.AreEqual(0, Soonest(near, far), "The nearest one to wait at");
            Assert.AreEqual(2, Soonest(far, near, Offer(1e6)), "Late is better than never");
        }

        [Test]
        public void WaitingChangesTheTimeButNotFuelPriceOrReason()
        {
            var places = Scattered(20);
            // Enough for the lower stations only.
            var ship = Ship(tank: 0.1, fuel: 0.045);
            var before = List(ship, OrderAction.None, places);
            Assert.Greater(before.Select(offer => offer.Block).Distinct().Count(), 1, "Some in reach and some not");
            foreach (var seconds in new[] { 1, 60, 900, 7200 })
            {
                var later = ship;
                later.Orbit = Moved(ship.Orbit, seconds);
                var after = List(later, OrderAction.None, places.Select(place =>
                {
                    place.DepotBerth = Moved(place.DepotBerth, seconds);
                    place.BuyerBerth = Moved(place.BuyerBerth, seconds);
                    place.Pocket = Moved(place.Pocket, seconds);
                    return place;
                }).ToArray());
                for (var i = 0; i < before.Count; i++)
                {
                    Assert.AreEqual(before[i].Block, after[i].Block, $"Place {i} after {seconds} s");
                    Assert.AreEqual(before[i].Fuel, after[i].Fuel, 1e-9, $"Place {i} after {seconds} s");
                    Assert.AreEqual(before[i].Needed, after[i].Needed, 1e-9, $"Place {i} after {seconds} s");
                    Assert.AreEqual(before[i].Price, after[i].Price, $"Place {i} after {seconds} s");
                }
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(100)]
        public void AnyNumberOfPlacesKeepsItsOrder(int count)
        {
            var places = Scattered(count);
            CollectionAssert.AreEqual(places.Select(place => place.Station),
                List(Ship(), OrderAction.None, places).Select(offer => offer.Station));
        }

        private static Entity Named(int index)
        {
            return new Entity { Index = index, Version = 1 };
        }

        // Fuel counts in units of speed here, as the ship is too heavy for anything else to matter.
        private static Visitor Ship(double radius = 26, double tank = 100, double fuel = double.PositiveInfinity)
        {
            return new Visitor
            {
                Body = Earth, Mass = Mass, Orbit = new Orbiter(radius),
                Craft = new Craft
                {
                    Weight = CollectionTests.Immense, Cargo = new ShipCargo { Capacity = 3 }, RatedBurnSeconds = 8,
                    Fuel = new ShipFuel(tank) { Remaining = math.min(tank, fuel) }
                }
            };
        }

        private static Place Station(int index, double radius, double angle, StationRoles roles)
        {
            var station = new Orbiter(radius, angle);
            return new Place
            {
                Station = Named(index), Body = Earth, Roles = roles, Open = true,
                DepotBerth = station.Offset(3.5 / radius), BuyerBerth = station.Offset(3.5 / radius), Pocket = station.Offset(-7.7 / radius)
            };
        }

        private static Place[] Scattered(int count)
        {
            var heights = new[] { 35, 44, 60 };
            return Enumerable.Range(0, count).Select(i =>
            {
                var place = Station(i + 1, heights[i * 7 % 3], i * 2.4, (StationRoles)(i % 8));
                place.FuelPrice = 600;
                return place;
            }).ToArray();
        }

        private static Orbiter Moved(Orbiter orbit, double seconds)
        {
            orbit.UpdateAngle(default, Mass, seconds);
            return orbit;
        }

        private static OrbitTransfer Trip(Orbiter to)
        {
            return OrbitTransfer.Plan(Ship().Orbit, to, Mass, Ship().Craft.BurnSeconds);
        }

        private static PlaceOffer Offer(double seconds, PlaceBlock block = PlaceBlock.None, bool taken = false)
        {
            return new PlaceOffer { Seconds = seconds, Block = block, Taken = taken };
        }

        private static int Soonest(params PlaceOffer[] offers)
        {
            using var list = new NativeArray<PlaceOffer>(offers, Allocator.Temp);
            return PlaceList.Soonest(list);
        }

        private static List<PlaceOffer> List(in Visitor ship, OrderAction action, params Place[] places)
        {
            using var input = new NativeArray<Place>(places, Allocator.Temp);
            var offers = new NativeList<PlaceOffer>(Allocator.Temp);
            PlaceList.Fill(ship, action, input, ref offers);
            var result = new List<PlaceOffer>();
            foreach (var offer in offers)
            {
                result.Add(offer);
            }
            offers.Dispose();
            return result;
        }
    }
}
