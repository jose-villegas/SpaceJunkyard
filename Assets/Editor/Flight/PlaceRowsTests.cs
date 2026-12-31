using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;

namespace SpaceJunkyard.Tests.Flight
{
    // What a list of stations shows, without a screen or a world.
    public class PlaceRowsTests
    {
        private const double Tank = 2;

        [Test]
        public void RowsStayWhereTheyAreUntilTheyAreSortedAgain()
        {
            var rows = Open(OrderAction.Sell, Offer(1, 300, 0.2), Offer(2, 100, 0.6), Offer(3, 200, 0.4));
            Assert.AreEqual(new[] { 2, 3, 1 }, Order(rows));
            Update(rows, Offer(1, 10, 0.2), Offer(2, 900, 0.6), Offer(3, 200, 0.4), Offer(4, 1, 0.1));
            Assert.AreEqual(new[] { 2, 3, 1, 4 }, Order(rows), "New figures move nothing, a new station stands last");
            Assert.AreEqual(900, rows.Rows[0].Seconds, "The figures follow");
            rows.SortBy(PlaceSort.Fuel);
            Assert.AreEqual(new[] { 4, 1, 3, 2 }, Order(rows));
            rows.SortBy(PlaceSort.Time);
            Assert.AreEqual(new[] { 4, 1, 3, 2 }, Order(rows));
        }

        [Test]
        public void AStationThatIsGoneKeepsItsRowButTakesNoOrder()
        {
            var rows = Open(OrderAction.Sell, Offer(1, 100, 0.2), Offer(2, 200, 0.2));
            var seen = rows.Rows[0];
            Update(rows, Offer(2, 200, 0.2));
            Assert.AreEqual(new[] { 1, 2 }, Order(rows));
            Assert.AreEqual(PlaceBlock.Closed, rows.Rows[0].Block);
            Assert.IsFalse(rows.Agrees(seen));
            rows.SortBy(PlaceSort.Time);
            Assert.AreEqual(new[] { 2, 1 }, Order(rows), "Nothing leads there any more");
        }

        [Test]
        public void OnlyWhatTheRowShowedIsSent()
        {
            var rows = Open(OrderAction.Refuel, Offer(1, 100, 0.2, price: 50));
            var seen = rows.Rows[0];
            Update(rows, Offer(1, 90, 0.2, price: 50));
            Assert.IsTrue(rows.Agrees(seen), "The time runs on by itself");
            Update(rows, Offer(1, 90, 0.2, price: 51));
            Assert.IsFalse(rows.Agrees(seen), "Another price");
            Assert.IsTrue(rows.Agrees(rows.Rows[0]), "A fresh tap takes it");
            Update(rows, Offer(1, 90, 0.5, price: 50));
            Assert.IsFalse(rows.Agrees(seen), "More fuel");
            Update(rows, Offer(1, 90, 0.2, price: 50, block: PlaceBlock.LowFuel));
            Assert.IsFalse(rows.Agrees(rows.Rows[0]), "A grey arrow sends nobody");
        }

        [Test]
        public void ALookingListSendsNobodyAndNamesNoPrice()
        {
            var rows = Open(OrderAction.None, Offer(1, 100, 0.2, price: 50, income: 70, trip: 0.1));
            Assert.IsNull(rows.Rows[0].Money);
            Assert.AreEqual(5, rows.Rows[0].Fuel, "The trip alone");
            Assert.IsFalse(rows.Agrees(rows.Rows[0]));
        }

        [Test]
        public void ADepotOutOfReachHasNoPriceButTellsItsFuel()
        {
            var rows = Open(OrderAction.Refuel, Offer(1, 1, 0.8, price: 90, block: PlaceBlock.LowFuel),
                Offer(2, 2, 0.2, price: 0), Offer(3, 3, 0.2, price: 90));
            Assert.IsNull(rows.Rows[0].Money);
            Assert.AreEqual(40, rows.Rows[0].Fuel);
            Assert.AreEqual(0, rows.Rows[1].Money, "Free is a price too");
            Assert.AreEqual(90, rows.Rows[2].Money);
            Assert.AreEqual(Station(2), rows.Chosen, "The first that can be ordered is shown first");
        }

        [TestCase(PlaceBlock.NoRoute)]
        [TestCase(PlaceBlock.Closed)]
        public void APlaceWithoutAWayStandsLastAndHasNoFigures(object block)
        {
            var rows = Open(OrderAction.Sell, Offer(1, 0, 0, block: (PlaceBlock)block), Offer(2, 100, 0.2));
            Assert.IsFalse(rows.Rows[1].Routed);
            Assert.IsNull(rows.Rows[1].Money);
            Assert.AreEqual(new[] { 2, 1 }, Order(rows));
            rows.SortBy(PlaceSort.Fuel);
            Assert.AreEqual(new[] { 2, 1 }, Order(rows));
        }

        [Test]
        public void AmongEmptyPocketsTheNearestStandsFirst()
        {
            var from = new Orbiter(26, 0);
            var offers = new[] { 60.0, 44, 52 }.Select((radius, i) =>
            {
                // The nearest needs the most fuel here, so that only its way can put it first.
                var offer = Offer(i + 1, double.PositiveInfinity, 1);
                offer.Trip = OrbitTransfer.Plan(from, new Orbiter(radius, 2), 59721.68);
                return offer;
            }).ToArray();
            var nearest = offers.OrderBy(offer => offer.Trip.Remaining).Select(offer => offer.Station.Index).ToArray();
            Assert.AreEqual(3, offers.Select(offer => offer.Trip.Remaining).Distinct().Count());
            for (var i = 0; i < 3; i++)
            {
                offers[i].Needed = 1.0 / (1 + System.Array.IndexOf(nearest, i + 1));
            }
            var rows = Open(OrderAction.Collect, offers);
            Assert.AreEqual(nearest, Order(rows));
            Assert.AreEqual(Station(nearest[0]), rows.Chosen);
            var late = Offer(4, 1e6, 1);
            Assert.AreEqual(4, Order(Open(OrderAction.Collect, offers.Append(late).ToArray()))[0], "Late is better than never");
        }

        [TestCase(0.2, 10)]
        [TestCase(0.2001, 11)]
        [TestCase(2, 100)]
        [TestCase(2.5, 125)]
        public void FuelIsRoundedUp(double needed, int percent)
        {
            Assert.AreEqual(percent, Open(OrderAction.Sell, Offer(1, 1, needed)).Rows[0].Fuel);
        }

        [Test]
        public void AnEmptyListHasNothingToChoose()
        {
            var rows = Open(OrderAction.Refuel);
            Assert.IsEmpty(rows.Rows);
            Assert.AreEqual(Entity.Null, rows.Chosen);
        }

        [Test]
        public void TheRingKeepsItsOrderAndOnlyAnEmptyPocketWaits()
        {
            var rows = new PlaceRows();
            var (far, near, never) = (Offer(1, 300, 0.2), Offer(2, 100, 0.6), Offer(3, 0, 0, block: PlaceBlock.NoRoute));
            far.PocketReadyIn = 120;
            never.PocketReadyIn = double.PositiveInfinity;
            using var list = new NativeArray<PlaceOffer>(new[] { far, near, never }, Allocator.Temp);
            rows.Open(OrderAction.None, list, Tank, PlaceSort.Ring);
            Assert.AreEqual(new[] { 1, 2, 3 }, Order(rows));
            Assert.AreEqual(new double?[] { 120, null, null }, rows.Rows.Select(row => row.Wait));
        }

        private static PlaceRows Open(OrderAction purpose, params PlaceOffer[] offers)
        {
            var rows = new PlaceRows();
            using var list = new NativeArray<PlaceOffer>(offers, Allocator.Temp);
            rows.Open(purpose, list, Tank);
            return rows;
        }

        private static void Update(PlaceRows rows, params PlaceOffer[] offers)
        {
            using var list = new NativeArray<PlaceOffer>(offers, Allocator.Temp);
            rows.Update(list, Tank);
        }

        private static int[] Order(PlaceRows rows)
        {
            return rows.Rows.Select(row => row.Station.Index).ToArray();
        }

        private static Entity Station(int index)
        {
            return new Entity { Index = index, Version = 1 };
        }

        private static PlaceOffer Offer(int station, double seconds, double needed, long price = 0, long income = 0, double trip = 0,
            PlaceBlock block = PlaceBlock.None)
        {
            return new PlaceOffer
            {
                Station = Station(station), Seconds = seconds, Needed = needed, Fuel = trip, Price = price, Income = income, Block = block
            };
        }
    }
}