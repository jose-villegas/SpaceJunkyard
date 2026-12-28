using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Persistence;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests
{
    // A game that was stored and loaded into a scene of its own must go on as if nothing had happened.
    public class GameSaveTests
    {
        private static readonly BindingFlags Everything = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // Longer than with both engines of Mochi at full.
        private const float Balanced = 9.3f;

        private readonly List<FleetTests> _fleets = new();
        private readonly List<Object> _assets = new();

        [TearDown]
        public void TearDown()
        {
            _fleets.ForEach(fleet => fleet.TearDown());
            _fleets.Clear();
            _assets.ForEach(Object.DestroyImmediate);
            _assets.Clear();
        }

        // Saves whenever the first ship does something it has not done before, and follows each copy for ten minutes.
        [Test]
        public void EveryPartOfATripGoesOnBitForBit()
        {
            var game = Working();
            // Just enough for the pocket it is bound for and a depot after that, so it soon has to refuel.
            var first = game.ShipAt(1);
            var fuel = game.Manager.GetComponentData<ShipFuel>(first);
            using (var offers = new PlaceSearch(game.Manager).List(game.Manager, first, OrderAction.Collect, 0))
            {
                fuel.Remaining = offers[PlaceList.Find(offers.AsArray(), game.Work(first).Target)].Needed + 1e-4;
            }
            game.Manager.SetComponentData(first, fuel);
            var seen = new HashSet<string>();
            var copies = new List<(FleetTests Fleet, string Moment, int Until)>();
            for (var step = 0; step < 7200; step++)
            {
                if (seen.Add(Moment(game)) && step < 6600)
                {
                    copies.Add((Load(Stored(game)), Moment(game), step + 600));
                }
                var seconds = step % 7 == 0 ? 2.5f : 1;
                Work(game, seconds);
                for (var i = copies.Count - 1; i >= 0; i--)
                {
                    Work(copies[i].Fleet, seconds);
                    if (step == copies[i].Until)
                    {
                        Assert.AreEqual(Describe(game), Describe(copies[i].Fleet), $"Saved while {copies[i].Moment}");
                        copies[i].Fleet.TearDown();
                        _fleets.Remove(copies[i].Fleet);
                        copies.RemoveAt(i);
                    }
                }
            }
            var moments = string.Join("\n", seen);
            TestContext.WriteLine(moments);
            foreach (var part in new[] { "WaitingForBurn", "Transferring first", "Transferring coast", "Transferring second", "Collecting",
                         "FlyingToBuyer", "FlyingToDepot", "Refueling", "coast sun kept", "coast shadow kept" })
            {
                StringAssert.Contains(part, moments);
            }
        }

        [Test]
        public void AShipThatArrivedWithoutPowerGoesOnBitForBit()
        {
            var game = Working();
            var ship = game.ShipAt(1);
            Until(game, () => Moment(game).Contains("Transferring second"));
            for (var i = 0; i < 60 && !Moment(game).Contains("charging"); i++)
            {
                var energy = game.Manager.GetComponentData<ShipEnergy>(ship);
                energy.Remaining = energy.Kept;
                game.Manager.SetComponentData(ship, energy);
                Work(game, 1);
            }
            StringAssert.Contains("rest", Moment(game));
            StringAssert.Contains("charging", Moment(game));
            AssertGoesOn(game);
        }

        // Between two cells, and with none in reach.
        [Test]
        public void AShipAtItsPocketGoesOnBitForBit([Values] bool waiting)
        {
            var game = Working();
            var ship = game.ShipAt(1);
            Until(game, () => game.Work(ship).AtPocket && (waiting
                ? game.Work(ship).Phase == CollectionPhase.WaitingForDebris
                : game.Work(ship).PickupIn > 0));
            AssertGoesOn(game);
        }

        [Test]
        public void ARefittedShipGoesOnBitForBit()
        {
            var game = Working();
            var ship = game.ShipAt(1);
            game.Moor(ship, game.Buyer);
            Refit(game, ship, ShipBlueprintTests.Mochi("hold.large"));
            AssertGoesOn(game);
        }

        [TestCase(OrderAction.Collect, 48)]
        [TestCase(OrderAction.Refuel, 32)]
        public void AnOrderKeepsItsPlaceThroughASave(object asked, int slot)
        {
            var action = (OrderAction)asked;
            var game = Fleet();
            var ship = game.Launch();
            game.Manager.SetComponentData(ship, new ShipFuel(0.15) { Remaining = 0.14 });
            var place = game.Manager.GetBuffer<OrbitalAreaBufferEntry>(game.Body)[slot].Entity;
            Assert.IsTrue(game.Manager.HasComponent<GarbageSpawnControl>(place));
            game.Order(ship, action, place);
            // Once as a tap that the ship has yet to follow, and once on its way.
            foreach (var seconds in new[] { 0, 1 })
            {
                if (seconds > 0)
                {
                    CollectionTests.SolarTick(game.World, seconds);
                }
                var copy = Load(Stored(game));
                CollectionTests.SolarTick(copy.World, 1);
                var order = copy.Work(copy.ShipAt(1));
                Assert.AreEqual((action, copy.Manager.GetBuffer<OrbitalAreaBufferEntry>(copy.Body)[slot].Entity), (order.Action, order.Target));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PaidFuelArrivesAfterASaveWithoutAnotherBill(bool gone)
        {
            var game = Fleet();
            var ship = game.Launch();
            var station = CollectionTests.DepotStation(game.Manager, game.Body, 8);
            var depot = game.Manager.GetComponentData<FuelDepot>(station);
            depot.Price = 600;
            game.Manager.SetComponentData(station, depot);
            game.Cash = 30;
            game.Manager.SetComponentData(ship, new ShipFuel(0.15) { Remaining = 0 });
            game.Manager.SetComponentData(ship, CollectionTests.DepotBerth(game.Manager, game.Body, 8));
            game.Order(ship, OrderAction.Refuel);
            Until(game, () => game.Manager.GetComponentData<ShipFuel>(ship).Remaining > 0, false);
            Assert.AreEqual(-60, game.Cash, "A debt");
            var save = Stored(game);
            if (gone)
            {
                save.Ships[0].Order.Target.Ring = 7;
            }
            var copy = Load(save);
            var loaded = copy.ShipAt(1);
            Until(copy, () => copy.Work(loaded).Phase == CollectionPhase.Idle, false);
            Assert.AreEqual(0.15, copy.Manager.GetComponentData<ShipFuel>(loaded).Remaining, 1e-9);
            Assert.AreEqual(-60, copy.Cash);
        }

        // As the cheat that fills the pockets leaves them early in a game.
        [Test]
        public void BatchesOverdueSinceBeforeTheGameBeganGoOnBitForBit()
        {
            var game = Working();
            var control = game.Manager.GetComponentData<GarbageSpawnControl>(game.Buyer);
            control.NextSpawnTime = -100 * control.Interval;
            game.Manager.SetComponentData(game.Buyer, control);
            Assert.Less(control.NextSpawnTime, 0);
            AssertGoesOn(game);
        }

        [TestCase("first")]
        [TestCase("coast")]
        [TestCase("second")]
        public void AStandingClockShowsHeadingAndPathAtOnce(string part)
        {
            var game = Working();
            Until(game, () => Moment(game).Contains("Transferring " + part));
            var copy = Load(Stored(game));
            Work(copy, 0);
            foreach (var number in new[] { 1, 2 })
            {
                var (one, other) = (game.ShipAt(number), copy.ShipAt(number));
                var expected = game.Manager.GetComponentData<OrbitTransfer>(one);
                var flight = copy.Manager.GetComponentData<OrbitTransfer>(other);
                Assert.AreEqual((expected.Heading, expected.Speed), (flight.Heading, flight.Speed));
                Assert.IsTrue(expected.Shape.SamePath(flight.Shape));
                var place = game.Manager.GetComponentData<LocalTransform>(one);
                var shown = copy.Manager.GetComponentData<LocalTransform>(other);
                Assert.AreEqual(place.Position, shown.Position);
                Assert.AreEqual(place.Rotation, shown.Rotation);
            }
            Assert.AreEqual(1, GameWorld.Get<GameDynamics>(copy.Manager).Speed);
        }

        // Saved between the two burns of a trip, with hardly more charge than what is set aside for the second.
        [TestCase("sun")]
        [TestCase("shadow")]
        public void TheSecondBurnStaysPaidForAndDarknessCannotDrainIt(string light)
        {
            var game = Working();
            Until(game, () => Moment(game).Contains($"Transferring coast {light}"));
            var original = game.ShipAt(1);
            var energy = game.Manager.GetComponentData<ShipEnergy>(original);
            Assert.Greater(energy.Ignition, 0);
            Assert.AreEqual(energy.Ignition, energy.Kept);
            energy.Remaining = energy.Kept + 1;
            game.Manager.SetComponentData(original, energy);
            var copy = Load(Stored(game));
            var ship = copy.ShipAt(1);
            var (least, before) = (energy.Remaining, energy.Remaining);
            for (var i = 0; i < 1800 && energy.Kept > 0; i++)
            {
                before = energy.Remaining;
                CollectionTests.SolarTick(game.World, 1);
                CollectionTests.SolarTick(copy.World, 1);
                energy = copy.Manager.GetComponentData<ShipEnergy>(ship);
                var expected = game.Manager.GetComponentData<ShipEnergy>(original);
                Assert.AreEqual((expected.Remaining, expected.Kept, expected.Ignition), (energy.Remaining, energy.Kept, energy.Ignition));
                Assert.GreaterOrEqual(energy.Remaining, energy.Kept);
                least = energy.Kept > 0 ? math.min(least, energy.Remaining) : least;
            }
            Assert.AreEqual(0, energy.Kept, "Never came to its second burn");
            Assert.Less(energy.Remaining, before, "The second burn takes its share");
            if (light == "shadow")
            {
                Assert.AreEqual(energy.Ignition, least, "Drained down to what is set aside");
            }
        }

        [Test]
        public void AnAnsweredDealIsNotPaidAgainAfterLoading()
        {
            var game = Working();
            game.Cash = 5000;
            var last = GameWorld.Get<Ledger>(game.Manager).LastDeal;
            var copy = Load(Stored(game));
            var request = copy.Ask(copy.ShipAt(1));
            var launch = copy.Manager.GetComponentData<ShipLaunch>(request);
            Assert.AreEqual(last + 1, launch.Deal.Id, "Numbers go on");
            launch.Deal = new Deal { Id = last, State = DealState.Asked };
            copy.Manager.SetComponentData(request, launch);
            copy.Settle();
            Assert.IsTrue(copy.Manager.GetComponentData<ShipLaunch>(request).Deal.Repeated);
            Assert.AreEqual((5000L, 2), (copy.Cash, copy.Ships()));
        }

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
        [Test]
        public void MoneyLentByACheatIsNeverSaved()
        {
            const long Plenty = Presentation.GameCheats.Plenty;
            var game = Working();
            var own = game.Cash;
            CashCredit.Request(game.Manager, Plenty);
            Assert.AreEqual(own, Stored(game).Cash, "Asked for, not there yet");
            game.Settle();
            Assert.AreEqual(own + Plenty, game.Cash);
            Assert.AreEqual(own, Stored(game).Cash);
            game.Cash -= own + 800;
            var save = Stored(game);
            Assert.AreEqual(-800, save.Cash, "What it bought stays bought");
            CashCredit.Request(game.Manager, -Plenty);
            game.Settle();
            Assert.AreEqual((-800L, -800L), (game.Cash, Stored(game).Cash));

            // The cheat is on in the game that is left, too.
            var copy = Fleet();
            CashCredit.Request(copy.Manager, Plenty);
            Assert.IsFalse(GameRestore.IsReady(copy.Manager));
            copy.Settle();
            GameRestore.Apply(copy.Manager, save, ShipBlueprintTests.Catalog(), Small);
            Assert.AreEqual((Plenty - 800, -800L), (copy.Cash, Stored(copy).Cash));
            CashCredit.Request(copy.Manager, -Plenty);
            copy.Settle();
            Assert.AreEqual((-800L, -800L), (copy.Cash, Stored(copy).Cash));
        }
#endif

        [Test]
        public void NothingIsSavedBetweenMoneyAndGoods()
        {
            var game = Fleet();
            AssertMoment(game, SaveMoment.NoShip);
            var first = game.Launch();
            AssertMoment(game, SaveMoment.Ready);

            game.Cash = 1000;
            var twin = game.Ask(first);
            AssertMoment(game, SaveMoment.Settling);
            game.Pay();
            Assert.AreEqual((200L, 1), (game.Cash, game.Ships()), "Paid and not there yet");
            AssertMoment(game, SaveMoment.Settling);
            game.Settle();
            Assert.AreEqual((200L, 2), (game.Cash, game.Ships()));
            AssertMoment(game, SaveMoment.Ready);
            game.Manager.DestroyEntity(twin);

            game.Cash = 1000;
            game.Moor(first, game.Buyer);
            var refit = AskRefit(game, first, ShipBlueprintTests.Mochi("hold.large"));
            AssertMoment(game, SaveMoment.Settling);
            game.Settle();
            AssertMoment(game, SaveMoment.Ready);
            game.Manager.DestroyEntity(refit);
            RefitBay.Close(game.Manager);

            game.Load(first, 7);
            game.Order(first, OrderAction.Sell);
            game.Answering(false);
            Until(game, () => game.Work(first).Offer.Deal.Waiting, false);
            AssertMoment(game, SaveMoment.Settling);
            var before = game.Cash;
            game.Answering(true);
            game.Settle();
            Assert.AreEqual((before + 91, 0), (game.Cash, game.Load(first)));
            var copy = Load(Stored(game));
            Assert.AreEqual((before + 91, 0), (copy.Cash, copy.Load(copy.ShipAt(1))));
        }

        [Test]
        public void AShipWithoutADesignCannotBeSaved()
        {
            var game = Fleet();
            game.Settle();
            Assert.AreEqual(1, game.Ships(), "As authored");
            AssertMoment(game, SaveMoment.NoDesign);
        }

        [Test]
        public void AShipBoundForAPlaceThatIsGoneEndsItsFlightAndKeepsItsCargo()
        {
            var game = Working();
            Until(game, () => Moment(game).Contains("FlyingToBuyer coast"));
            var save = Stored(game);
            var saved = save.Ships.Single(ship => ship.Number == 1);
            saved.Order.Target.Ring = 7;
            Assert.AreEqual(24, saved.Cells);
            var copy = Load(save);
            var ship = copy.ShipAt(1);
            Assert.AreEqual((CollectionPhase.Idle, 24), (copy.Work(ship).Phase, copy.Load(ship)));
            var flight = copy.Manager.GetComponentData<OrbitTransfer>(ship);
            Assert.Greater(flight.Remaining, 5);
            var hud = copy.World.GetOrCreateSystemManaged<SalvageHudSystem>();
            hud.ShowShip(ship);
            hud.Update();
            Assert.AreEqual(ship, hud.Selected);
            Assert.IsTrue(hud.TryOrderBlock(OrderAction.Collect, out var collect));
            Assert.IsTrue(hud.TryOrderBlock(OrderAction.Sell, out var sell));
            Assert.AreEqual((OrderBlock.HoldFull, OrderBlock.None), (collect, sell));
            Assert.IsFalse(hud.Request(OrderAction.Collect));
            Assert.IsTrue(hud.Request(OrderAction.Sell));
            CollectionTests.SolarTick(copy.World, 1);
            Assert.IsTrue(copy.Manager.GetComponentData<CollectRequest>(ship).Pending, "An order waits until it arrives");
            Assert.AreEqual(flight.Remaining - 1, copy.Manager.GetComponentData<OrbitTransfer>(ship).Remaining, 1e-6, "Not turned round in flight");
            Until(copy, () => copy.Work(ship).LastSale.Number > saved.LastSale.Number, false);
        }

        [Test]
        public void GivingAnOrderUsesTheLiveShipAndDoesNotReplaceAnAcceptedRequest()
        {
            var game = Working();
            var ship = game.ShipAt(1);
            var manager = game.Manager;
            manager.SetComponentData(ship, default(CollectRequest));
            manager.SetComponentData(ship, default(OrbitTransfer));
            var order = manager.GetComponentData<Collector>(ship);
            order.Finish();
            manager.SetComponentData(ship, order);
            var cargo = manager.GetComponentData<ShipCargo>(ship);
            cargo.Count = 1;
            manager.SetComponentData(ship, cargo);
            var hud = game.World.GetOrCreateSystemManaged<SalvageHudSystem>();
            hud.ShowShip(ship);
            hud.Update();
            Assert.IsTrue(hud.Can(OrderAction.Sell));

            cargo.Count = 0;
            manager.SetComponentData(ship, cargo);
            Assert.IsFalse(hud.Request(OrderAction.Sell), "The displayed hold has already been emptied");
            Assert.IsTrue(hud.Request(OrderAction.Collect));
            cargo.Count = 1;
            manager.SetComponentData(ship, cargo);
            Assert.IsFalse(hud.Request(OrderAction.Sell), "The accepted request is still pending");
            var request = manager.GetComponentData<CollectRequest>(ship);
            Assert.IsTrue(request.Pending && request.Action == OrderAction.Collect);

            hud.ShowShip(game.ShipAt(2));
            Assert.IsFalse(hud.Request(OrderAction.Collect), "The displayed ship is no longer selected");
        }

        [Test]
        public void SmallerPartsKeepCargoAndPriceButNoFuelOrCharge()
        {
            var game = Working();
            Until(game, () => game.Load(game.ShipAt(1)) == 24);
            var save = Stored(game);
            var smaller = Catalog((ref ShipModule part) =>
            {
                part.CargoCapacity /= 3;
                part.FuelCapacity *= 0.7f;
                part.EnergyCapacity *= 0.5f;
                part.Price *= 2;
            });
            foreach (var saved in save.Ships)
            {
                saved.Fuel = 0.15;
                saved.Charge = 180;
            }
            var copy = Load(save, smaller);
            foreach (var number in new[] { 1, 2 })
            {
                var ship = copy.ShipAt(number);
                var fuel = copy.Manager.GetComponentData<ShipFuel>(ship);
                var energy = copy.Manager.GetComponentData<ShipEnergy>(ship);
                Assert.Less(fuel.Capacity, 0.15);
                Assert.AreEqual(fuel.Capacity, fuel.Remaining);
                Assert.Less(energy.Capacity, 180);
                Assert.AreEqual(energy.Capacity, energy.Remaining);
                Assert.AreEqual(800, copy.Manager.GetComponentData<ShipDesign>(ship).Price);
            }
            var full = copy.ShipAt(1);
            Assert.AreEqual((24, 8), (copy.Load(full), copy.Manager.GetComponentData<ShipCargo>(full).Capacity));
            var cash = copy.Cash;
            for (var i = 0; i < 3600 && copy.Work(full).LastSale.Number == save.Ships.Single(ship => ship.Number == 1).LastSale.Number; i++)
            {
                Assert.LessOrEqual(copy.Load(full), 24, "Loads nothing more");
                Work(copy, 1);
            }
            Assert.AreEqual(24, copy.Work(full).LastSale.Cells, State(copy, 1));
            Assert.Greater(copy.Cash, cash);
        }

        // Saved at every part of a trip, by ships that parts of today make too heavy for the fuel they have left.
        [Test]
        public void LoadingGivesBackTheFuelThatWasSavedAndNoMore()
        {
            var game = Working();
            var heavier = Catalog((ref ShipModule part) => part.Weight *= 1.6f);
            var seen = new HashSet<string>();
            for (var step = 0; step < 2400; step++)
            {
                Work(game, 1);
                if (!seen.Add(Moment(game)))
                {
                    continue;
                }
                var save = Stored(game);
                foreach (var ship in save.Ships)
                {
                    ship.Fuel = 0.001;
                }
                var copy = Load(save, heavier);
                foreach (var number in new[] { 1, 2 })
                {
                    Assert.AreEqual(0.001, copy.Manager.GetComponentData<ShipFuel>(copy.ShipAt(number)).Remaining, Moment(game));
                }
                copy.TearDown();
                _fleets.Remove(copy);
            }
        }

        [TestCase("WaitingForBurn")]
        [TestCase("Transferring first")]
        [TestCase("Transferring coast")]
        [TestCase("Transferring second")]
        public void ABalancedShipGoesOnBitForBitAndSoDoesOneMoreLikeIt(string moment)
        {
            var game = Working(Balanced);
            Until(game, () => Moment(game).Contains(moment));
            Assert.AreNotEqual(Balanced, ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi()).BurnSeconds);
            Assert.AreEqual(Balanced, Stored(game).Designs.Single().BurnSeconds);
            var copy = Load(Stored(game));
            AssertBurn(copy, copy.ShipAt(1), Balanced, Balanced);
            AssertBurn(copy, copy.ShipAt(2), Balanced, Balanced);
            // Two are all there is room for.
            copy.Manager.DestroyEntity(copy.ShipAt(2));
            copy.Cash = 10000;
            AssertBurn(copy, copy.Buy(copy.ShipAt(1)), Balanced, Balanced);
            AssertGoesOn(game);
        }

        [Test]
        public void ADesignSavedWithoutABurnTimeFliesWithAllItsEnginesAtFull()
        {
            var save = Stored(Working(Balanced));
            var text = Text(save);
            var older = Regex.Replace(text, "\"BurnSeconds\"\\s*:\\s*[0-9.]+,", "");
            Assert.AreNotEqual(text, older);
            var copy = Load(new JsonSaveFormat().Read<GameSave>(Encoding.UTF8.GetBytes(older)));
            var full = ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi()).BurnSeconds;
            Assert.IsFalse(copy.Manager.HasComponent<Grounded>(copy.ShipAt(1)));
            AssertBurn(copy, copy.ShipAt(1), full, 0);
            Assert.AreEqual(0, Stored(copy).Designs.Single().BurnSeconds, "Still not known");
        }

        // It flies to its habitat with borrowed engines, whose time must not become its own.
        [Test]
        public void AGroundedDesignKeepsItsOwnBurnTime()
        {
            var game = Working(Balanced);
            var without = Catalog((ref ShipModule part) => part.BurnSeconds = 0);
            var save = Stored(game);
            for (var i = 0; i < 2; i++)
            {
                var copy = Load(save, without);
                var ship = copy.ShipAt(1);
                Assert.IsTrue(copy.Manager.HasComponent<Grounded>(ship));
                Assert.Greater(copy.Work(ship).BurnSeconds, 0);
                AssertBurn(copy, ship, copy.Manager.GetComponentData<Collector>(GameWorld.Get<ShipSlip>(copy.Manager).Prefab).BurnSeconds,
                    Balanced);
                save = Stored(copy);
            }
            var mended = Load(save);
            Assert.IsFalse(mended.Manager.HasComponent<Grounded>(mended.ShipAt(1)));
            AssertBurn(mended, mended.ShipAt(1), Balanced, Balanced);
        }

        [Test]
        public void AShipWithoutABalancedPushBorrowsOne()
        {
            var specs = ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi());
            var other = specs;
            other.Balance(Balanced);
            specs.Unbalance();
            Assert.AreEqual(ShipNeeds.Balance, specs.Missing);
            var borrowed = specs.Borrow(other);
            Assert.IsTrue(borrowed.Flightworthy);
            Assert.AreEqual((Balanced, false), (borrowed.BurnSeconds, borrowed.Unbalanced));
        }

        [TestCase("no drive")]
        [TestCase("no battery")]
        [TestCase("no tank")]
        // It still has the fuel for this trip.
        [TestCase("too heavy")]
        public void AShipThatCanNoLongerFlyEndsItsFlightAndWaitsAtAHabitatForARefit(string change)
        {
            var game = Working();
            Until(game, () => Moment(game).Contains("Transferring coast"));
            var changed = change == "too heavy" ? JustTooHeavy() : Catalog((ref ShipModule part) =>
            {
                part.BurnSeconds = change == "no drive" ? 0 : part.BurnSeconds;
                part.EnergyCapacity = change == "no battery" ? 0 : part.EnergyCapacity;
                part.FuelCapacity = change == "no tank" ? 0 : part.FuelCapacity;
            });
            var copy = Load(Stored(game), changed);
            var ship = copy.ShipAt(1);
            Assert.IsTrue(copy.Manager.HasComponent<Grounded>(ship));
            var flight = copy.Manager.GetComponentData<OrbitTransfer>(ship);
            var original = game.ShipAt(1);
            for (var left = flight.Remaining; left > 0; left--)
            {
                Assert.AreEqual(game.Manager.GetComponentData<Orbiter>(original), copy.Manager.GetComponentData<Orbiter>(ship));
                CollectionTests.SolarTick(game.World, 1);
                CollectionTests.SolarTick(copy.World, 1);
            }
            var end = copy.Manager.GetComponentData<Orbiter>(ship);
            Assert.AreEqual(game.Manager.GetComponentData<Orbiter>(original), end, "Ended its flight where it would have");
            Assert.AreEqual(flight.Arrival.Radius, end.Radius);
            // It sets off for the habitat within the same step, so its orbit changes from the next one on.
            Assert.Greater(copy.Manager.GetComponentData<OrbitTransfer>(ship).Remaining, 0);
            var hud = copy.World.GetOrCreateSystemManaged<SalvageHudSystem>();
            hud.ShowShip(ship);
            hud.Update();
            Assert.IsTrue(hud.TryOrderBlock(OrderAction.Refuel, out var underway) && underway == OrderBlock.Busy, "On its way");
            var ships = new[] { ship, copy.ShipAt(2) };
            var (sales, cash, cells) = (copy.Work(ship).LastSale.Number, copy.Cash, copy.Load(ship) + copy.Load(ships[1]));
            Assert.AreEqual(0, copy.Load(ship), "On its way to its first pocket");
            Until(copy, () => ships.All(one => StationBerth.Waiting(copy.Manager, one)));
            for (var i = 0; i < 60; i++)
            {
                Work(copy, 1);
            }
            Assert.IsTrue(ships.All(one => StationBerth.Waiting(copy.Manager, one)), "Takes no orders");
            Assert.AreEqual((sales, 0), (copy.Work(ship).LastSale.Number, copy.Work(ship).LastSale.Cells), "An empty hold is no sale");
            Assert.AreEqual(cash + 13 * cells, copy.Cash);
            Assert.AreEqual(Refusal.Unfit, Refused(copy, ship), "No second one like it");
            hud.Update();
            foreach (var action in new[] { OrderAction.Collect, OrderAction.Sell, OrderAction.Refuel })
            {
                Assert.IsTrue(hud.TryOrderBlock(action, out var everywhere));
                Assert.IsTrue(hud.TryOrderBlock(action, out var here, copy.Work(ship).Target));
                Assert.AreEqual((OrderBlock.Unfit, OrderBlock.Unfit, false), (everywhere, here, hud.Can(action)), action.ToString());
            }
            Assert.IsTrue(hud.TryOrderBlock(OrderAction.Refit, out var refit) && refit == OrderBlock.None, "Rebuild stays");

            copy.Cash = 10000;
            Refit(copy, ship, ShipBlueprintTests.Mochi());
            Assert.IsFalse(copy.Manager.HasComponent<Grounded>(ship));
            copy.Order(ship, CollectionTests.Next(copy.Manager, ship));
            CollectionTests.SolarTick(copy.World, 1);
            Assert.AreNotEqual(Entity.Null, copy.Work(ship).Target, "Works again");
        }

        [Test]
        public void AStationTheSaveDoesNotKnowStartsAnew()
        {
            var game = Working();
            var save = Stored(game);
            save.Pockets = save.Pockets.Where(pocket => pocket.Station.Slot != 16).ToArray();
            var copy = Load(save);
            var cells = copy.Manager.GetBuffer<GarbageInstanceEntry>(copy.Buyer);
            Assert.AreEqual(0, cells.Length);
            Work(copy, 1);
            Assert.AreEqual(4, copy.Manager.GetBuffer<GarbageInstanceEntry>(copy.Buyer).Length);
        }

        [Test]
        public void LoadingLeavesNoShipOrCellOfTheSceneBehind()
        {
            var save = Stored(Working());
            var copy = Fleet();
            copy.Settle();
            Assert.AreEqual(1, copy.Ships());
            GameRestore.Apply(copy.Manager, save, ShipBlueprintTests.Catalog(), Small);
            Work(copy, 1);
            Assert.AreEqual(2, copy.Ships(), "The scene brings no ship of its own any more");
            using var query = copy.Manager.CreateEntityQuery(typeof(DebrisEjection));
            Assert.AreEqual(save.Pockets.Sum(pocket => pocket.Cells.Length), query.CalculateEntityCount(), 3);
        }

        [Test]
        public void ALoadedGameRunsAtNormalSpeedWhateverTheClockDidBefore()
        {
            var save = Stored(Working());
            var copy = Fleet();
            var clock = GameWorld.Get<GameDynamics>(copy.Manager);
            clock.RequestedSpeed = GameDynamics.Speeds[^1];
            clock.Paused = true;
            GameWorld.Set(copy.Manager, clock);
            GameRestore.Apply(copy.Manager, save, ShipBlueprintTests.Catalog(), Small);
            clock = GameWorld.Get<GameDynamics>(copy.Manager);
            Assert.AreEqual((GameDynamics.Speeds[0], false, (double)save.Elapsed), (clock.RequestedSpeed, clock.Paused, clock.ElapsedTime));
        }

        [Test]
        public void OnlyAWorldThatHasLoadedTakesAGame()
        {
            var game = Working();
            var save = Stored(game);
            var catalog = ShipBlueprintTests.Catalog();
            using var empty = new Unity.Entities.World("Empty");
            Assert.IsFalse(GameRestore.IsReady(empty.EntityManager));
            Assert.Throws<InvalidOperationException>(() => GameRestore.Apply(empty.EntityManager, save, catalog, Small));
            Assert.IsTrue(GameRestore.IsReady(game.Manager));
            game.Cash = 5000;
            game.Ask(game.ShipAt(1));
            Assert.IsFalse(GameRestore.IsReady(game.Manager), "Someone still waits for an answer");
        }

        [Test]
        public void ShipsThisVersionCannotBuildAreNamedBeforeAnythingChanges()
        {
            var game = Working();
            var catalog = ShipBlueprintTests.Catalog();
            Assert.AreEqual(ShipFault.None, GameSaves.FindFault(Stored(game), catalog));
            foreach (var (fault, damage) in new (ShipFault, Action<ShipBlueprint>)[]
            {
                (ShipFault.Newer, ship => ship.Version = ShipBlueprint.CurrentVersion + 1),
                (ShipFault.UnknownPart, ship => ship.Parts[1].Id = "drive.warp"),
                (ShipFault.Damaged, ship => ship.Parts[1].Position.x = 99),
                (ShipFault.Damaged, ship => ship.Parts.RemoveAt(0))
            })
            {
                var save = Stored(game);
                damage(save.Designs[0].Blueprint);
                Assert.AreEqual(fault, GameSaves.FindFault(save, catalog));
                var before = Describe(game);
                Assert.Throws<ArgumentException>(() => GameRestore.Apply(game.Manager, save, catalog, Small));
                Assert.AreEqual(before, Describe(game));
            }
        }

        [Test]
        public void ImpossibleValuesAreNoticed()
        {
            var game = Working();
            Assert.IsNull(GameSaves.FindProblem(Stored(game)));
            var damages = new Action<GameSave>[]
            {
                save => save.Game = 0,
                save => save.OwnSave = -1,
                save => save.Elapsed = double.NaN,
                save => save.Deals[0].State = DealState.Asked,
                save => save.Deals[1].Id = save.Deals[0].Id,
                save => save.Deals[0].Id = 0,
                save => save.LastDeal = 0,
                save => save.Designs[0].Number = 0,
                save => save.Designs[0].BurnSeconds = -1,
                save => save.Designs[0].BurnSeconds = float.NaN,
                save => save.Designs[0].BurnSeconds = float.PositiveInfinity,
                save => save.Designs = Array.Empty<SavedDesign>(),
                save => save.Ships = Array.Empty<SavedShip>(),
                save => save.Ships[1].Number = save.Ships[0].Number,
                save => save.Ships[0].Number = save.LastShip + 1,
                save => save.Ships[0].Name = " ",
                save => save.Ships[0].Cells = -1,
                save => save.Ships[0].Fuel = -1,
                save => save.Ships[0].Charge = double.PositiveInfinity,
                save => save.Ships[0].Kept = -1,
                save => save.Ships[0].Kept = (double)save.Ships[0].Charge + 1,
                save => save.Ships[0].Order.Phase = CollectionPhase.FlyingToBuyer + 1,
                save => save.Ships[0].Order.Phase = (CollectionPhase)8,
                save => (save.Ships[0].Order.Phase, save.Ships[0].Order.Action) = (CollectionPhase.Refueling, OrderAction.Collect),
                save => save.Ships[0].Order.Asked = OrderAction.None,
                save => save.Ships[0].Order.FuelDue = -1,
                save => save.Ships[0].Order.PickupIn = -1,
                save => save.Ships[0].Orbit.Radius = 0,
                save => save.Ships[0].Flight = new SavedFlight { Duration = 5 },
                save => save.Ships[0].Flight.Heading = double.NaN,
                save => save.Ages[0].Time = -1,
                save => save.Pockets[0].Random = 0,
                save => save.Pockets[0].NextSpawnTime = double.NaN,
                save => save.Pockets[0].Station.Body = null,
                save => save.Pockets[1].Station = save.Pockets[0].Station,
                save => save.Pockets.First(pocket => pocket.Cells.Length > 0).Cells[0].Rotation = default,
                save => save.Pockets.First(pocket => pocket.Cells.Length > 0).Cells[0].Rotation.x = float.NaN,
                save => save.Pockets.First(pocket => pocket.Cells.Length > 0).Cells[0].Scale = float.PositiveInfinity,
                save => save.Pockets.First(pocket => pocket.Cells.Length > 0).Cells[0].Destination.x = float.NaN
            };
            for (var i = 0; i < damages.Length; i++)
            {
                var save = Stored(game);
                damages[i](save);
                Assert.IsNotNull(GameSaves.FindProblem(save), $"Damage {i}");
            }
        }

        // As the yard measures them, so that an unchanged ship berths where it did.
        [Test]
        public void TheSizeOfAShipComesFromItsParts()
        {
            var game = Working();
            var size = Presentation.ShipClay.FlightReach(Presentation.ShipClay.Build(ShipBlueprintTests.Mochi()));
            Assert.Greater(size, 0);
            Resize(game, size);
            AssertGoesOn(game, design => Presentation.ShipClay.FlightReach(Presentation.ShipClay.Build(design)));
        }

        [TestCase("WaitingForBurn")]
        [TestCase("Collecting")]
        [TestCase("FlyingToBuyer coast")]
        [TestCase("FlyingToBuyer second")]
        public void AShipWithLargerPartsFindsItsWayToAFartherBerth(string moment)
        {
            const float Larger = 3;
            var game = Working();
            Until(game, () => Moment(game).Contains(moment));
            var copy = Load(Stored(game), null, design => Larger);
            var ship = copy.ShipAt(1);
            Assert.AreEqual(Larger, StationBerth.Reach(copy.Manager, ship));
            Assert.Greater(StationBerth.Dock(3.5, Larger), StationBerth.Dock(3.5, 0));
            Until(copy, () => copy.Work(ship).LastSale.Number > 0);
            Assert.AreEqual(24, copy.Work(ship).LastSale.Cells);
        }

        [Test]
        public void AGameWithAnUnknownPartStaysStoredAsItWas()
        {
            var save = Stored(Working());
            save.Designs[0].Blueprint.Parts[1].Id = "drive.warp";
            var saves = new Saves(new MemoryBackend());
            var saving = saves.Open(GameSaves.Named("auto")).SaveAsync(save);
            _ = saves.FlushAsync();
            Assert.AreEqual(SaveStatus.Done, saving.Result.Status);
            for (var i = 0; i < 2; i++)
            {
                var loading = saves.Open(GameSaves.Named("auto")).LoadAsync();
                _ = saves.FlushAsync();
                Assert.IsTrue(loading.Result.TryGetCurrent(out var stored), "Not damaged");
                Assert.AreEqual(Text(save), Text(stored.Value));
                Assert.AreEqual(ShipFault.UnknownPart, GameSaves.FindFault(stored.Value, ShipBlueprintTests.Catalog()));
                Assert.Throws<ArgumentException>(() =>
                    GameRestore.Apply(Fleet().Manager, stored.Value, ShipBlueprintTests.Catalog(), Small));
            }
        }

        // An update changed the shape of its parts, and with it the place where it waits.
        [TestCase(0, 3)]
        [TestCase(3, 0)]
        [TestCase(3, 2)]
        [TestCase(3, 3)]
        public void ADockedShipKeepsItsBerthWhateverItsNewSize(float before, float after)
        {
            var game = Docked(before);
            var ship = game.ShipAt(1);
            Assert.IsTrue(game.Work(ship).Berthed);
            var old = game.Manager.GetComponentData<Orbiter>(ship);
            var copy = Load(Stored(game), null, design => after);
            ship = copy.ShipAt(1);
            var orbit = copy.Manager.GetComponentData<Orbiter>(ship);
            var moved = StationBerth.Dock(3.5, after) - StationBerth.Dock(3.5, before);
            Assert.AreEqual(old.Radius, orbit.Radius);
            Assert.AreEqual(moved, old.Radius * (orbit.CurrentAngle - old.CurrentAngle), 1e-6);
            if (before == after)
            {
                Assert.AreEqual(old, orbit, "Nothing to move");
            }
            Assert.IsTrue(Stored(copy).Ships.Single(saved => saved.Number == 1).Berthed, "Saved again before the next step");
            Work(copy, 0, false);
            Assert.IsTrue(copy.Work(ship).Berthed);
            Work(copy, 1, false);
            Assert.IsTrue(copy.Work(ship).Berthed);
            Assert.IsTrue(RefitBay.TryOpen(copy.Manager, ship), "It can be refitted without another sale");
        }

        [Test]
        public void OnlyADockedShipIsMovedByItsNewSize()
        {
            var game = Docked(0);
            var ship = game.ShipAt(1);
            var orbit = game.Manager.GetComponentData<Orbiter>(ship).Offset(0.2);
            game.Manager.SetComponentData(ship, orbit);
            Work(game, 0, false);
            Assert.AreEqual((CollectionPhase.Idle, false), (game.Work(ship).Phase, game.Work(ship).Berthed));
            var copy = Load(Stored(game), null, design => 3);
            Assert.AreEqual(orbit, copy.Manager.GetComponentData<Orbiter>(copy.ShipAt(1)));
        }

        [Test]
        public void ADockedShipWhoseStationIsGoneStaysWhereItIs()
        {
            var game = Docked(0);
            var orbit = game.Manager.GetComponentData<Orbiter>(game.ShipAt(1));
            var save = Stored(game);
            var saved = save.Ships.Single(ship => ship.Number == 1);
            Assert.IsTrue(saved.Berthed);
            saved.LastSale.Buyer.Ring = 7;
            var copy = Load(save, null, design => 3);
            var ship = copy.ShipAt(1);
            Assert.AreEqual(3, copy.Manager.GetComponentData<ShipDesign>(ship).Reach);
            Assert.AreEqual(orbit, copy.Manager.GetComponentData<Orbiter>(ship));
            Work(copy, 1, false);
            Assert.AreEqual((CollectionPhase.Idle, false), (copy.Work(ship).Phase, copy.Work(ship).Berthed));
            Assert.IsFalse(RefitBay.TryOpen(copy.Manager, ship));
        }

        [Test]
        public void AStoredGameIsReadAgain()
        {
            var game = Working();
            Assert.AreEqual(SaveMoment.Ready, new GameSnapshot(game.Manager).TryTake(out var save));
            var saves = new Saves(new MemoryBackend());
            var slot = saves.Open(GameSaves.Named("auto"));
            var saving = slot.SaveAsync(save);
            _ = saves.FlushAsync();
            Assert.AreEqual(SaveStatus.Done, saving.Result.Status);
            var loading = slot.LoadAsync();
            _ = saves.FlushAsync();
            Assert.IsTrue(loading.Result.TryGetCurrent(out var stored));
            Assert.AreEqual(Text(save), Text(stored.Value));
        }

        [Test]
        public void ADamagedGameIsRefusedAndStaysStored()
        {
            var backend = new MemoryBackend();
            var good = Stored(Working());
            var damaged = Stored(Working());
            damaged.Ships[0].Fuel = -1;
            // Written by a game that does not look.
            var careless = new SaveType<GameSave>("auto", GameSaves.Version);
            Assert.AreEqual(SaveStatus.Done, Ask(new Saves(backend), careless, slot => slot.SaveAsync(damaged)).Status);
            var bytes = backend.ReadAsync("auto", false).Result.Bytes;

            var saves = new Saves(backend);
            var loaded = Ask(saves, GameSaves.Named("auto"), slot => slot.LoadAsync());
            Assert.AreEqual(SaveStatus.Unreadable, loaded.Status);
            StringAssert.Contains("Impossible state of ship", loaded.Detail);
            Assert.IsFalse(loaded.TryGetCurrent(out _));
            Assert.AreEqual(SaveStatus.Unreadable, Ask(saves, GameSaves.Named("auto"), slot => slot.SaveAsync(good)).Status);
            CollectionAssert.AreEqual(bytes, backend.ReadAsync("auto", false).Result.Bytes);

            Assert.AreEqual(SaveStatus.Failed, Ask(saves, GameSaves.Named("save-1"), slot => slot.SaveAsync(damaged)).Status);
            Assert.AreEqual(SaveStatus.Missing, backend.ReadAsync("save-1", false).Result.Status);
        }

        // What players of version 2 have on their devices. Once a version is out its text stays as it is, and the next one gets
        // a text of its own. A field that is not in it was renamed, or came without a new version.
        [Test]
        public void AGameStoredByVersionTwoCanStillBeLoaded()
        {
            var backend = new MemoryBackend();
            var text = "save 1 json 2 0123456789abcdef0123456789abcdef 1766620800000\n" + File.ReadAllText("Assets/Editor/GameSaveVersion2.json");
            Assert.AreEqual(SaveStatus.Done, backend.WriteAsync("auto", Encoding.UTF8.GetBytes(text), null).Result.Status);
            var loaded = Ask(new Saves(backend), GameSaves.Named("auto"), slot => slot.LoadAsync());
            Assert.AreEqual(SaveStatus.Done, loaded.Status, loaded.Detail);
            Assert.IsTrue(loaded.TryGetCurrent(out var stored));
            var save = stored.Value;
            var (lost, found) = (new HashSet<string>(), new HashSet<string>());
            FindValues(save, lost, found);
            lost.ExceptWith(found);
            CollectionAssert.IsEmpty(lost, "Never read from the text");

            Assert.AreEqual(ShipFault.None, GameSaves.FindFault(save, ShipBlueprintTests.Catalog()));
            var copy = Load(save);
            Assert.AreEqual((1234L, 2, 5000.5), (copy.Cash, copy.Ships(), GameWorld.Get<GameDynamics>(copy.Manager).ElapsedTime));
            Assert.AreEqual(9, copy.Load(copy.ShipAt(2)));
            Assert.AreEqual(9.3f, copy.Work(copy.ShipAt(2)).BurnSeconds);
            Assert.AreEqual("Mochi 2", copy.Manager.GetComponentData<ShipName>(copy.ShipAt(2)).Value.ToString());
            Assert.AreEqual(copy.ShipAt(2), GameWorld.Get<ShipSelection>(copy.Manager).Ship);

            // Ring 0 is there. Ring 1 is gone, as after an update.
            var pocket = copy.Manager.GetComponentData<GarbageSpawnControl>(copy.Buyer);
            Assert.AreEqual((3141592653u, 12.5, 5010.5, 5002.25, 4999.5),
                (pocket.Random.state, (double)pocket.Interval, pocket.NextSpawnTime, pocket.NextReleaseTime, pocket.LastActiveTime));
            var cell = copy.Manager.GetBuffer<GarbageInstanceEntry>(copy.Buyer, true).AsNativeArray().Single().Entity;
            Assert.AreEqual(0.375f, copy.Manager.GetComponentData<LocalTransform>(cell).Scale);
            Assert.AreEqual(1000.25, copy.Manager.GetComponentData<Orbiter>(copy.Buyer).Time);
            var order = copy.Work(copy.ShipAt(1));
            Assert.AreEqual((CollectionPhase.FlyingToBuyer, copy.Buyer, copy.Buyer), (order.Phase, order.Target, order.LastSale.Buyer));
            var asked = copy.Manager.GetComponentData<CollectRequest>(copy.ShipAt(1));
            Assert.AreEqual((OrderAction.Refuel, "Earth/0/24"), (asked.Action, copy.Manager.GetComponentData<StationId>(asked.Place).ToString()));
            Assert.AreEqual(0.0625, order.Refill.Due);
            Work(copy, 0, false);
            Assert.AreEqual((copy.Buyer, true), (copy.Work(copy.ShipAt(2)).LastSale.Buyer, copy.Work(copy.ShipAt(2)).Berthed));
        }

        // Asked for in one step, a ship is answered before a cell is paid, whatever came first.
        [Test]
        public void AnswersOutOfOrderAreNoDamage()
        {
            var game = Working();
            var save = Stored(game);
            Assert.Greater(save.Deals.Length, 1);
            (save.Deals[0], save.Deals[1]) = (save.Deals[1], save.Deals[0]);
            Assert.Greater(save.Deals[0].Id, save.Deals[1].Id);
            var copy = Load(save);
            Assert.AreEqual(save.Deals.Select(deal => deal.Id), Stored(copy).Deals.Select(deal => deal.Id));
        }

        [Test]
        public void ALoadThatFailsLeavesTheRunningGameWhole()
        {
            var game = Working();
            var save = Stored(game);
            for (var i = 0; i < 60; i++)
            {
                Work(game, 1);
            }
            game.Cash = 777;
            var before = Describe(game);
            Assert.Throws<InvalidOperationException>(() => GameRestore.Apply(game.Manager, save, ShipBlueprintTests.Catalog(),
                design => throw new InvalidOperationException("No clay")));
            Assert.AreEqual(before, Describe(game));

            // Nothing to borrow: the ship of the scene has no drive either.
            var prefab = GameWorld.Get<ShipSlip>(game.Manager).Prefab;
            var idle = game.Manager.GetComponentData<Collector>(prefab);
            idle.BurnSeconds = 0;
            game.Manager.SetComponentData(prefab, idle);
            var undriven = Catalog((ref ShipModule part) => part.BurnSeconds = 0);
            Assert.Throws<InvalidOperationException>(() => GameRestore.Apply(game.Manager, save, undriven, Small));
            Assert.AreEqual(before, Describe(game));
        }

        [Test]
        public void DesignsAreHandedOnUntilARefitChangesThem()
        {
            var game = Working();
            var snapshot = new GameSnapshot(game.Manager);
            snapshot.TryTake(out var first);
            snapshot.TryTake(out var second);
            Assert.AreEqual(1, first.Designs.Length, "Two ships, one design");
            Assert.AreSame(first.Designs[0], second.Designs[0]);
            foreach (var number in new[] { 1, 2 })
            {
                var balanced = game.Manager.GetComponentData<ShipDesign>(game.ShipAt(number));
                balanced.BurnSeconds = Balanced;
                game.Manager.SetComponentData(game.ShipAt(number), balanced);
            }
            snapshot.TryTake(out var other);
            Assert.AreEqual(Balanced, other.Designs.Single().BurnSeconds, "The same parts from another game");
            var ship = game.ShipAt(2);
            game.Moor(ship, game.Buyer);
            Refit(game, ship, ShipBlueprintTests.Mochi("hold.large"));
            snapshot.TryTake(out var third);
            Assert.AreEqual(2, third.Designs.Length);
            // Another game counts its designs from one again.
            var design = game.Manager.GetComponentData<ShipDesign>(ship);
            design.Number = 1;
            game.Manager.SetComponentData(ship, design);
            game.Manager.DestroyEntity(game.ShipAt(1));
            snapshot.TryTake(out var fourth);
            Assert.AreEqual("hold.large", fourth.Designs.Single().Blueprint.Parts.Single(part => part.Id.StartsWith("hold")).Id);
        }

        // JsonUtility looks for the fields of these at run time only, so a player may have lost them.
        [Test]
        public void TheLinkerKeepsEveryClassOfADocument()
        {
            var classes = new HashSet<Type>();
            Collect(typeof(GameSave), classes);
            var kept = File.ReadAllText("Assets/link.xml");
            foreach (var type in classes)
            {
                StringAssert.Contains($"\"{type.FullName}\" preserve=\"all\"", kept);
            }
            Assert.Greater(classes.Count, 10);
        }

        // Two ships of 128 parts each. The times are for comparing; the ones that count are measured on a phone.
        [Test]
        public void LargeShipsMakeASmallDocument()
        {
            var game = Working();
            var full = ShipBlueprintTests.Harden(BigShipTests.Brimful(ShipBlueprintTests.Mochi()));
            foreach (var number in new[] { 1, 2 })
            {
                ShipDesign.Store(game.Manager, game.ShipAt(number), full, 800, 5, number);
            }
            var snapshot = new GameSnapshot(game.Manager);
            var ledger = GameWorld.Get<Ledger>(game.Manager);
            ledger.LastDesign = 2;
            GameWorld.Set(game.Manager, ledger);
            var watch = Stopwatch.StartNew();
            snapshot.TryTake(out var save);
            var first = watch.Elapsed.TotalMilliseconds;
            const int Rounds = 200;
            watch.Restart();
            for (var i = 0; i < Rounds; i++)
            {
                snapshot.TryTake(out save);
            }
            var usual = watch.Elapsed.TotalMilliseconds / Rounds;
            Assert.AreEqual(2, save.Designs.Length);
            Assert.AreEqual(ShipBlueprint.MaxParts, save.Designs[0].Blueprint.Parts.Count);
            var size = Text(save).Length;
            TestContext.WriteLine($"{size} characters, {save.Pockets.Sum(pocket => pocket.Cells.Length)} cells; " +
                $"first snapshot {first:F3} ms, later ones {usual:F3} ms");
            Assert.Less(size, 150000);
        }

        private delegate void Change(ref ShipModule part);

        // The ships of FleetTests have no clay.
        private static float Small(ShipBlueprint design)
        {
            return 0;
        }

        // The parts of a later version of the game.
        private ShipCatalog Catalog(Change change)
        {
            var catalog = Object.Instantiate(ShipBlueprintTests.Catalog());
            _assets.Add(catalog);
            var field = typeof(ShipCatalog).GetField("_modules", Everything);
            var modules = (ShipModule[])((ShipModule[])field.GetValue(catalog)).Clone();
            for (var i = 0; i < modules.Length; i++)
            {
                change(ref modules[i]);
            }
            field.SetValue(catalog, modules);
            return catalog;
        }

        // Parts that weigh a little more than those with which Mochi still passes the yard.
        private ShipCatalog JustTooHeavy()
        {
            for (var times = 1.1f; times < 30; times += 0.1f)
            {
                var catalog = Catalog((ref ShipModule part) => part.Weight *= times);
                Assert.IsTrue(ShipBlueprintTests.Mochi().TryDerive(catalog, out var specs, out _));
                if (!FirstTrip.CanFinish(specs))
                {
                    return catalog;
                }
            }
            throw new AssertionException("Never too heavy");
        }

        private FleetTests Fleet()
        {
            var fleet = new FleetTests();
            fleet.SetUp();
            fleet.Manager.AddComponentData(fleet.Body, new ShadowCaster { Radius = 25 });
            _fleets.Add(fleet);
            return fleet;
        }

        // Two ships that take one order after another.
        private FleetTests Working(float burnSeconds = 0)
        {
            var fleet = Fleet();
            var first = fleet.Launch(burnSeconds);
            fleet.Cash = 1000;
            fleet.Buy(first);
            Work(fleet, 1);
            return fleet;
        }

        // The first of two ships waits in the berth for its size.
        private FleetTests Docked(float size)
        {
            var fleet = Working();
            Resize(fleet, size);
            var ship = fleet.ShipAt(1);
            fleet.Moor(ship, fleet.Buyer);
            StationBerth.Moor(fleet.Manager, ship);
            Work(fleet, 1, false);
            return fleet;
        }

        private static void Resize(FleetTests fleet, float size)
        {
            foreach (var number in new[] { 1, 2 })
            {
                var design = fleet.Manager.GetComponentData<ShipDesign>(fleet.ShipAt(number));
                design.Reach = size;
                fleet.Manager.SetComponentData(fleet.ShipAt(number), design);
            }
        }

        private static void Work(FleetTests fleet, float seconds, bool ordering = true)
        {
            foreach (var number in new[] { 1, 2 })
            {
                var ship = ordering ? fleet.ShipAt(number) : Entity.Null;
                if (ship != Entity.Null && fleet.Work(ship).Phase == CollectionPhase.Idle)
                {
                    fleet.Order(ship, CollectionTests.Next(fleet.Manager, ship));
                }
            }
            CollectionTests.SolarTick(fleet.World, seconds);
            fleet.World.GetExistingSystem<GarbageSpawnSystem>().Update(fleet.World.Unmanaged);
        }

        private static void Until(FleetTests fleet, Func<bool> reached, bool ordering = true)
        {
            for (var i = 0; i < 7200; i++)
            {
                if (reached())
                {
                    return;
                }
                Work(fleet, 1, ordering);
            }
            Assert.Fail("Never came to it");
        }

        // For the message when a ship does not get where it should.
        private static string State(FleetTests fleet, int number)
        {
            var ship = fleet.ShipAt(number);
            var fuel = fleet.Manager.GetComponentData<ShipFuel>(ship);
            var flight = fleet.Manager.GetComponentData<OrbitTransfer>(ship);
            return $"ship {number} {fleet.Work(ship).Phase}, fuel {fuel.Remaining:F4} of {fuel.Capacity:F4}, " +
                $"charge {fleet.Manager.GetComponentData<ShipEnergy>(ship).Remaining:F1}, {fleet.Load(ship)} cells, " +
                $"flight {flight.Remaining:F0} s";
        }

        private static string Moment(FleetTests fleet)
        {
            var ship = fleet.ShipAt(1);
            var flight = fleet.Manager.GetComponentData<OrbitTransfer>(ship);
            var energy = fleet.Manager.GetComponentData<ShipEnergy>(ship);
            var part = flight.Remaining <= 0 ? "rest" : flight.Coasting ? "waiting" : flight.Circularizing ? "second" :
                flight.Burning ? "first" : "coast";
            return $"{fleet.Work(ship).Phase} {part} {(energy.Sunlit ? "sun" : "shadow")} " +
                $"{(energy.Kept > 0 ? "kept" : "")} {(energy.Recovering ? "charging" : "")}";
        }

        // Through the text, as on a disk.
        private static GameSave Stored(FleetTests fleet)
        {
            Assert.AreEqual(SaveMoment.Ready, new GameSnapshot(fleet.Manager).TryTake(out var save));
            Assert.IsNull(GameSaves.FindProblem(save));
            var format = new JsonSaveFormat();
            return format.Read<GameSave>(format.Write(save));
        }

        private FleetTests Load(GameSave save, ShipCatalog catalog = null, Func<ShipBlueprint, float> measure = null)
        {
            Assert.IsNull(GameSaves.FindProblem(save));
            var fleet = Fleet();
            GameRestore.Apply(fleet.Manager, save, catalog ?? ShipBlueprintTests.Catalog(), measure ?? Small);
            return fleet;
        }

        private static string Text(GameSave save)
        {
            return Encoding.UTF8.GetString(new JsonSaveFormat().Write(save));
        }

        private static SaveAnswer<GameSave> Ask(Saves saves, SaveType<GameSave> type,
            Func<ISaveDocument<GameSave>, System.Threading.Tasks.Task<SaveAnswer<GameSave>>> request)
        {
            var answer = request(saves.Open(type));
            _ = saves.FlushAsync();
            Assert.IsTrue(answer.IsCompleted, "A store in memory answers at once");
            return answer.Result;
        }

        // Sorts every field below by whether it has another value than in a new object.
        private static void FindValues(object item, HashSet<string> same, HashSet<string> changed)
        {
            var type = item.GetType();
            var fresh = Activator.CreateInstance(type);
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                var value = field.GetValue(item);
                var list = value as System.Collections.IList;
                // The field itself too: what it holds has the names of its own type, which others share.
                (list?.Count == 0 || Equals(value, field.GetValue(fresh)) ? same : changed).Add($"{type.Name}.{field.Name}");
                if (list != null)
                {
                    foreach (var entry in list)
                    {
                        FindValues(entry, same, changed);
                    }
                }
                else if (field.FieldType.Assembly == typeof(GameSave).Assembly && !field.FieldType.IsEnum)
                {
                    FindValues(value, same, changed);
                }
            }
        }

        private void AssertGoesOn(FleetTests game, Func<ShipBlueprint, float> measure = null)
        {
            var copy = Load(Stored(game), null, measure);
            for (var i = 0; i < 600; i++)
            {
                Work(game, 1);
                Work(copy, 1);
            }
            Assert.AreEqual(Describe(game), Describe(copy));
        }

        private static void AssertBurn(FleetTests fleet, Entity ship, float flown, float designed)
        {
            Assert.AreEqual((flown, designed),
                (fleet.Work(ship).BurnSeconds, fleet.Manager.GetComponentData<ShipDesign>(ship).BurnSeconds));
        }

        private static void AssertMoment(FleetTests fleet, SaveMoment expected)
        {
            Assert.AreEqual(expected, new GameSnapshot(fleet.Manager).TryTake(out var save));
            Assert.AreEqual(expected == SaveMoment.Ready, save != null);
        }

        private static Refusal Refused(FleetTests fleet, Entity model)
        {
            fleet.Cash = 10000;
            var request = fleet.Ask(model, true);
            var reason = fleet.Manager.GetComponentData<ShipLaunch>(request).Deal.Reason;
            fleet.Manager.DestroyEntity(request);
            return reason;
        }

        private static Entity AskRefit(FleetTests fleet, Entity ship, ShipBlueprint design)
        {
            Assert.IsTrue(RefitBay.TryOpen(fleet.Manager, ship));
            var specs = ShipBlueprintTests.Derive(design);
            var request = ShipRefit.Request(fleet.Manager, new ShipRefit { Ship = ship, Name = ShipName.From("Refitted"), Specs = specs });
            ShipDesign.Store(fleet.Manager, request, design, specs.Price);
            return request;
        }

        private static void Refit(FleetTests fleet, Entity ship, ShipBlueprint design)
        {
            var request = AskRefit(fleet, ship, design);
            fleet.Settle();
            Assert.AreEqual(Refusal.None, fleet.Manager.GetComponentData<ShipRefit>(request).Deal.Reason);
            RefitBay.Close(fleet.Manager);
            fleet.Manager.DestroyEntity(request);
        }

        private static void Collect(Type type, HashSet<Type> found)
        {
            type = type.IsArray ? type.GetElementType() : type.IsGenericType ? type.GetGenericArguments()[0] : type;
            if (type.Assembly != typeof(GameSave).Assembly || type.IsEnum || !found.Add(type))
            {
                return;
            }
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                Collect(field.FieldType, found);
            }
        }

        // Every value the simulation goes on from, with stations by name instead of by entity.
        private static string Describe(FleetTests fleet)
        {
            var manager = fleet.Manager;
            var text = new StringBuilder();
            void Add<T>(Entity entity) where T : unmanaged, IComponentData
            {
                text.Append(typeof(T).Name);
                Describe(text, manager.GetComponentData<T>(entity), manager);
                text.Append('\n');
            }
            Add<GameDynamics>(GameWorld.Find<GameDynamics>(manager));
            Add<GameResources>(GameWorld.Find<GameResources>(manager));
            Add<Ledger>(GameWorld.Find<Ledger>(manager));
            foreach (var deal in manager.GetBuffer<SettledDeal>(GameWorld.Find<Ledger>(manager)))
            {
                text.Append($"{deal.Value.Id} {deal.Value.State} {deal.Value.Reason}\n");
            }
            text.Append($"chosen {manager.GetComponentData<ShipNumber>(GameWorld.Get<ShipSelection>(manager).Ship).Value}\n");
            foreach (var ship in new[] { fleet.ShipAt(1), fleet.ShipAt(2) })
            {
                Add<ShipNumber>(ship);
                Add<ShipName>(ship);
                Add<ShipDesign>(ship);
                Add<Orbiter>(ship);
                Add<OrbitTransfer>(ship);
                Add<LocalTransform>(ship);
                Add<ShipFuel>(ship);
                Add<ShipWeight>(ship);
                Add<ShipEnergy>(ship);
                Add<ShipCargo>(ship);
                Add<Collector>(ship);
                Add<CollectRequest>(ship);
                if (manager.HasComponent<LastRefit>(ship))
                {
                    Add<LastRefit>(ship);
                }
                text.Append($"grounded {manager.HasComponent<Grounded>(ship)}\n");
                foreach (var part in manager.GetBuffer<DesignPart>(ship))
                {
                    text.Append($"{part.Id} {part.Join}");
                    Describe(text, part.Position, manager);
                    Describe(text, part.Rotation, manager);
                }
                text.Append('\n');
            }
            foreach (var area in manager.GetBuffer<OrbitalAreaBufferEntry>(fleet.Body))
            {
                Add<Orbiter>(area.Entity);
                if (manager.HasComponent<GarbageSpawnControl>(area.Entity))
                {
                    Add<GarbageSpawnControl>(area.Entity);
                    foreach (var cell in manager.GetBuffer<GarbageInstanceEntry>(area.Entity).ToNativeArray(Allocator.Temp))
                    {
                        text.Append($"{cell.ReadyAt:R} {manager.IsComponentEnabled<DebrisEjection>(cell.Entity)}");
                        Add<DebrisEjection>(cell.Entity);
                        Add<LocalTransform>(cell.Entity);
                    }
                }
            }
            return text.ToString();
        }

        private static void Describe(StringBuilder text, object value, EntityManager manager)
        {
            switch (value)
            {
                case Entity entity:
                    text.Append(manager.HasComponent<StationId>(entity) ? $" {manager.GetComponentData<StationId>(entity)}" : " -");
                    return;
                case double number:
                    text.Append($" {number:R}");
                    return;
                case float number:
                    text.Append($" {number:R}");
                    return;
                case FixedString64Bytes _:
                case Enum _:
                case var simple when simple.GetType().IsPrimitive:
                    text.Append($" {value}");
                    return;
            }
            foreach (var field in value.GetType().GetFields(Everything))
            {
                // A deal that was answered is over. It is only kept until the next one. What a depot still owes counts.
                if (field.FieldType != typeof(CargoOffer) && !(value is FuelPurchase && field.Name != nameof(FuelPurchase.Due)))
                {
                    text.Append($" {field.Name}");
                    Describe(text, field.GetValue(value), manager);
                }
            }
        }
    }
}
