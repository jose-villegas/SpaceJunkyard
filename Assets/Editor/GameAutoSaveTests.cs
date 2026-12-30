using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using Shared.Persistence;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The game saves itself into one slot, which never takes the place of a game that somebody may still want.
    public partial class GameAutoSaveTests
    {
        private readonly List<FleetTests> _fleets = new();
        private StubbornBackend _disk;
        private VisualElement _home;

        [SetUp]
        public void SetUp()
        {
            _disk = new StubbornBackend();
        }

        [TearDown]
        public void TearDown()
        {
            _fleets.ForEach(fleet => fleet.TearDown());
            _fleets.Clear();
        }

        [UnityTearDown]
        public IEnumerator Leave()
        {
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
        }

        [Test]
        public void AnEmptySlotTakesAGameAndGivesItBack()
        {
            var slot = new AutoSlot(_disk);
            Assert.IsFalse(slot.IsFree, "Nobody has looked yet");
            Assert.AreEqual(StoredState.None, Load(slot).State);
            Assert.IsTrue(slot.IsFree);
            var save = Take(Flying());
            Assert.IsNull(Done(slot.SaveAsync(save)));
            var stored = Load(new AutoSlot(_disk));
            Assert.AreEqual((StoredState.Ready, save.Game, true), (stored.State, stored.Save.Game, stored.Loadable));
            Assert.Less(Math.Abs((DateTime.UtcNow - stored.SavedAtUtc).TotalMinutes), 5);
        }

        [Test]
        public void AGameThatCannotBeLoadedIsKeptByteForByteBeforeTheNextOneIsSaved()
        {
            var save = Take(Flying());
            save.Designs[0].Blueprint.Parts[1].Id = "drive.warp";
            Store(save, GameSaves.Version);
            var bytes = Read(AutoSlot.Name);
            var slot = new AutoSlot(_disk);
            var stored = Load(slot);
            Assert.AreEqual((StoredState.Unfit, ShipFault.UnknownPart, false), (stored.State, stored.Fault, stored.Loadable));
            Assert.ThrowsAsync<InvalidOperationException>(() => slot.SaveAsync(save));
            CollectionAssert.AreEqual(bytes, Read(AutoSlot.Name));

            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            CollectionAssert.AreEqual(bytes, Read(Kept().Single()));
            var next = Take(Flying());
            Assert.IsNull(Done(slot.SaveAsync(next)));
            Assert.AreEqual(next.Game, Load(new AutoSlot(_disk)).Save.Game);
            CollectionAssert.AreEqual(bytes, Read(Kept().Single()));
        }

        [Test]
        public void AGameOfALaterVersionIsSetAsideAndNotLost()
        {
            Store(Take(Flying()), GameSaves.Version + 1);
            var bytes = Read(AutoSlot.Name);
            var slot = new AutoSlot(_disk);
            var stored = Load(slot);
            Assert.AreEqual((StoredState.Newer, false), (stored.State, stored.Loadable));
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            Assert.IsNull(Done(slot.SaveAsync(Take(Flying()))));
            CollectionAssert.AreEqual(bytes, Read(Kept().Single()));
        }

        [Test]
        public void AGameOfAnEarlierVersionIsNotOfferedAndANewOneIsSaved()
        {
            Store(Take(Flying()), GameSaves.Version - 1);
            var slot = new AutoSlot(_disk);
            Assert.IsFalse(Load(slot).Loadable);
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            var next = Take(Flying());
            Assert.IsNull(Done(slot.SaveAsync(next)));
            Assert.AreEqual(next.Game, Load(new AutoSlot(_disk)).Save.Game);
        }

        [Test]
        public void ADamagedGameOffersTheStateBeforeItAndBothAreKept()
        {
            var save = Take(Flying());
            Store(save, GameSaves.Version);
            var stored = Done(_disk.ReadAsync(AutoSlot.Name, false));
            Done(_disk.WriteAsync(AutoSlot.Name, Encoding.ASCII.GetBytes("broken"), stored.Revision));
            var slot = new AutoSlot(_disk);
            var found = Load(slot);
            Assert.AreEqual((StoredState.Older, save.Game), (found.State, found.Save.Game));
            Assert.IsFalse(slot.IsFree);
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            Assert.IsNull(Done(slot.SaveAsync(Take(Flying()))));
            Assert.AreEqual(2, Kept().Length);
        }

        [Test]
        public void NothingIsLostWhenTheDiskRefuses()
        {
            var save = Take(Flying());
            save.Designs[0].Blueprint.Parts[1].Id = "drive.warp";
            Store(save, GameSaves.Version);
            var bytes = Read(AutoSlot.Name);
            var slot = new AutoSlot(_disk);
            _disk.Full = true;
            StringAssert.Contains("Failed", Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            Assert.IsFalse(slot.IsFree, "Without a copy it must stay");
            _disk.Full = false;
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            CollectionAssert.AreEqual(bytes, Read(Kept().Single()));

            var next = Take(Flying());
            _disk.Full = true;
            StringAssert.Contains("Failed", Done(slot.SaveAsync(next)));
            Assert.IsFalse(slot.IsFree, "Looks again before the next try");
            _disk.Full = false;
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            Assert.IsNull(Done(slot.SaveAsync(next)));
        }

        [Test]
        public void AGameNobodyCouldReadAtTheStartIsKeptBeforeTheNextOneIsSaved()
        {
            Store(Take(Flying()), GameSaves.Version);
            var bytes = Read(AutoSlot.Name);
            var slot = new AutoSlot(_disk);
            var next = Take(Flying());
            _disk.Locked = true;
            Assert.AreEqual((StoredState.Unknown, false), (Load(slot).State, slot.IsFree));
            StringAssert.Contains("Locked.", Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            Assert.ThrowsAsync<InvalidOperationException>(() => slot.SaveAsync(next));
            _disk.Locked = false;
            _disk.Full = true;
            StringAssert.Contains("Full.", Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            Assert.IsFalse(slot.IsFree, "Without a copy it must stay");
            _disk.Full = false;
            _disk.Breaks = true;
            Assert.ThrowsAsync<InvalidOperationException>(() => slot.PrepareAsync(ShipBlueprintTests.Catalog()));
            Assert.IsFalse(slot.IsFree, "Whatever happens on the way");
            _disk.Breaks = false;
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            for (var i = 0; i < 2; i++)
            {
                Assert.IsNull(Done(slot.SaveAsync(next)));
            }
            Assert.AreEqual(next.Game, Load(new AutoSlot(_disk)).Save.Game);
            CollectionAssert.AreEqual(bytes, Read(Kept().Single()));
        }

        [Test]
        public void ARefusedGameIsKeptEvenIfTheFirstCopyFails()
        {
            Store(Take(Flying()), GameSaves.Version);
            var slot = new AutoSlot(_disk);
            Load(slot);
            slot.Refuse();
            _disk.Full = true;
            StringAssert.Contains("Full.", Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            _disk.Full = false;
            CheckKept(slot);
        }

        [Test]
        public void ARefusedGameIsKeptEvenIfItCannotBeReadOnTheWayBack()
        {
            Store(Take(Flying()), GameSaves.Version);
            var slot = new AutoSlot(_disk);
            Load(slot);
            _disk.Locked = true;
            Assert.AreEqual(StoredState.Unknown, Load(slot).State);
            slot.Refuse();
            _disk.Locked = false;
            CheckKept(slot);
        }

        // The save after the copy fails, so the same game is found again.
        [TestCase(true)]
        [TestCase(false)]
        public void AGameIsKeptOnceHoweverOftenTheSaveAfterItFails(bool unfit)
        {
            var save = Take(Flying());
            if (unfit)
            {
                save.Designs[0].Blueprint.Parts[1].Id = "drive.warp";
            }
            Store(save, GameSaves.Version);
            var slot = new AutoSlot(_disk);
            Load(slot);
            slot.Refuse();
            var next = Take(Flying());
            for (var i = 0; i < 3; i++)
            {
                Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
                _disk.Full = true;
                StringAssert.Contains("Full.", Done(slot.SaveAsync(next)));
                _disk.Full = false;
            }
            Assert.AreEqual(1, Kept().Length, "One copy is enough");

            // Another program stores a game there. Nobody has a copy of that one.
            var other = Take(Flying());
            other.Designs[0].Blueprint.Parts[1].Id = "drive.warp";
            Store(other, GameSaves.Version);
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            Assert.IsNull(Done(slot.SaveAsync(next)));
            Assert.AreEqual(2, Kept().Length, "Not the same game");
        }

        // Two saves: the store itself still has the state before the last one.
        private void CheckKept(AutoSlot slot)
        {
            var bytes = Read(AutoSlot.Name);
            var next = Take(Flying());
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            for (var i = 0; i < 2; i++)
            {
                Assert.IsNull(Done(slot.SaveAsync(next)));
            }
            Assert.AreEqual(1, Kept().Count(), "Nothing was kept aside");
            CollectionAssert.AreEqual(bytes, Read(Kept().Single()));
        }

        [Test]
        public void AGameThePlayerWasOfferedMakesWayWithoutACopy()
        {
            Store(Take(Flying()), GameSaves.Version);
            var slot = new AutoSlot(_disk);
            Load(slot);
            var next = Take(Flying());
            _disk.Full = true;
            StringAssert.Contains("Full.", Done(slot.SaveAsync(next)));
            _disk.Full = false;
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            Assert.IsNull(Done(slot.SaveAsync(next)));
            Assert.IsEmpty(Kept());
        }

        [Test]
        public void AnotherCopyOfTheGameIsNoticedAndTheSlotLooksAgain()
        {
            var slot = new AutoSlot(_disk);
            Load(slot);
            Store(Take(Flying()), GameSaves.Version);
            var own = Take(Flying());
            var bytes = Read(AutoSlot.Name);
            StringAssert.Contains("Conflict", Done(slot.SaveAsync(own)));
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            Assert.IsNull(Done(slot.SaveAsync(own)));
            CollectionAssert.AreEqual(bytes, Read(Kept().Single()), "Nobody was asked about that one");
            Assert.AreEqual(own.Game, Load(new AutoSlot(_disk)).Save.Game);
        }

        [Test]
        public void NewsAreSavedSoonAndTimeNowAndThen()
        {
            var rhythm = new SaveRhythm();
            Assert.IsTrue(rhythm.Looks(SaveRhythm.Soon));
            Assert.IsFalse(rhythm.Looks(SaveRhythm.Soon + SaveRhythm.Pause / 2), "Not every frame");
            Assert.IsTrue(rhythm.Looks(SaveRhythm.Soon + SaveRhythm.Pause));
            Assert.IsTrue(rhythm.IsDue(SaveRhythm.Soon, 1, 0), "The first ship");
            rhythm.Saved(100, 1, 10);
            Assert.IsFalse(rhythm.Looks(100 + SaveRhythm.Soon - 1));
            Assert.IsFalse(rhythm.IsDue(100 + SaveRhythm.Soon - 1, 2, 11), "At most one in a few seconds");
            Assert.IsTrue(rhythm.IsDue(100 + SaveRhythm.Soon, 2, 11));
            Assert.IsFalse(rhythm.IsDue(100 + SaveRhythm.Usual - 1, 1, 11));
            Assert.IsTrue(rhythm.IsDue(100 + SaveRhythm.Usual, 1, 11));
            Assert.IsFalse(rhythm.IsDue(1000, 1, 10), "The clock stands still");
            Assert.IsFalse(rhythm.HasNews(1, 10));
            Assert.IsTrue(rhythm.HasNews(1, 11));
            rhythm.Failed(200);
            Assert.IsFalse(rhythm.IsDue(200 + SaveRhythm.Soon - 1, 1, 10));
            Assert.IsTrue(rhythm.IsDue(200 + SaveRhythm.Soon, 1, 10), "Tried again");
        }

        [Test]
        public void OrdersAndDealsAreNewsAndTimeIsNot()
        {
            var fleet = Flying();
            var ship = fleet.ShipAt(1);
            var snapshot = new GameSnapshot(fleet.Manager);
            var mark = snapshot.Mark();
            for (var i = 0; i < 10; i++)
            {
                CollectionTests.SolarTick(fleet.World, 1);
            }
            Assert.AreEqual(mark, snapshot.Mark());
            fleet.Order(ship, OrderAction.Collect);
            var ordered = snapshot.Mark();
            Assert.AreNotEqual(mark, ordered);
            fleet.Cash = 1000;
            fleet.Buy(ship);
            Assert.AreNotEqual(ordered, snapshot.Mark());
        }

        [Test]
        public void EveryGameHasAnIdentityThatItsStatesShare()
        {
            var (one, other) = (Take(Flying()), Take(Flying()));
            Assert.AreNotEqual(0, one.Game);
            Assert.AreNotEqual(one.Game, other.Game);
            var fleet = Fleet();
            GameRestore.Apply(fleet.Manager, one, ShipBlueprintTests.Catalog(), design => 0);
            Assert.AreEqual(one.Game, Take(fleet).Game);
        }

        [Test]
        public void AGameThatIsOnItsWayBringsTheOnlyShips()
        {
            var fleet = Fleet();
            fleet.Manager.CreateSingleton<ComingGame>();
            fleet.Settle();
            Assert.AreEqual(0, fleet.Ships());
        }

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
        [Test]
        public void ACheatMarksItsGameForGoodAndNoOther()
        {
            var cheats = new Action<FleetTests, Entity>[]
            {
                (fleet, ship) =>
                {
                    CashCredit.Request(fleet.Manager, 500);
                    fleet.Settle();
                    CashCredit.Request(fleet.Manager, -500);
                    fleet.Settle();
                },
                (fleet, ship) => FlightCheats.SetFuel(fleet.Manager, ship, 1),
                (fleet, ship) => FlightCheats.SetEnergy(fleet.Manager, ship, 1),
                (fleet, ship) => FlightCheats.SetCargo(fleet.Manager, ship, true),
                (fleet, ship) => FillPocket(fleet, ship),
                (fleet, ship) => Assert.IsTrue(FlightCheats.GoToBuyer(fleet.Manager, ship))
            };
            for (var i = 0; i < cheats.Length; i++)
            {
                var fleet = Flying();
                Assert.IsFalse(Take(fleet).Cheated);
                cheats[i](fleet, fleet.ShipAt(1));
                var save = Take(fleet);
                Assert.IsTrue(save.Cheated, $"Cheat {i}");
                var copy = Fleet();
                GameRestore.Apply(copy.Manager, save, ShipBlueprintTests.Catalog(), design => 0);
                Assert.IsTrue(Take(copy).Cheated, $"Cheat {i} after loading");
                fleet.Manager.DestroyEntity(fleet.ShipAt(1));
                fleet.Launch();
                Assert.IsFalse(Take(fleet).Cheated, $"The game after cheat {i}");
            }
        }

        // The pockets of this ring have no place on the screen, which the cheat asks for.
        private static void FillPocket(FleetTests fleet, Entity ship)
        {
            fleet.Manager.AddComponentData(fleet.Buyer, new LocalToWorld());
            var control = fleet.Manager.GetComponentData<GarbageSpawnControl>(fleet.Buyer);
            control.Interval = 1;
            fleet.Manager.SetComponentData(fleet.Buyer, control);
            FlightCheats.FillPockets(fleet.Manager, ship, true);
            Assert.Less(fleet.Manager.GetComponentData<GarbageSpawnControl>(fleet.Buyer).NextSpawnTime, control.NextSpawnTime);
        }

        [Test]
        public void MoneyStillLentMarksTheGameThatComesNext()
        {
            var fleet = Flying();
            CashCredit.Request(fleet.Manager, 500);
            fleet.Settle();
            fleet.Manager.DestroyEntity(fleet.ShipAt(1));
            fleet.Launch();
            Assert.IsTrue(GameWorld.Get<Ledger>(fleet.Manager).Cheated);
        }
#endif

        // The ignition was before the save, so the flame has to know which way it burns.
        [Test]
        public void TheFlameOfALoadedShipPointsTheWayItBurns()
        {
            var fleet = Flying();
            var ship = fleet.ShipAt(1);
            var ignition = 0.0;
            var ways = new HashSet<bool>();
            for (var i = 0; i < 7200 && ways.Count < 2; i++)
            {
                // It sells after the first cells. Until its hold is full it would make no other trip.
                var order = fleet.Load(ship) > 0 ? OrderAction.Sell : OrderAction.Collect;
                if (fleet.Work(ship).Takes(order, default))
                {
                    fleet.Order(ship, CollectionTests.Possible(fleet.Manager, ship, order));
                }
                CollectionTests.SolarTick(fleet.World, 0.5f);
                var flight = fleet.Manager.GetComponentData<OrbitTransfer>(ship);
                ignition = flight.BurnDeltaV != 0 ? flight.BurnDeltaV : ignition;
                var exhaust = new EngineExhaust { Duration = 2, Remaining = 1 };
                exhaust.Relight(flight);
                Assert.AreEqual(flight.Burning ? 2 : 0, exhaust.Remaining);
                // A trip on one ring is at its first burn as soon as it is planned, and ignites in the next step.
                if (flight.Burning && flight.Committed)
                {
                    Assert.AreEqual(ignition < 0, exhaust.Retrograde, $"Step {i}");
                    ways.Add(exhaust.Retrograde);
                }
            }
            Assert.AreEqual(2, ways.Count, "Burned both ways");
        }

        [UnityTest]
        public IEnumerator TheClayOfAStoredGameIsTheOneTheYardMakes()
        {
            var save = Take(Flying());
            var clay = new FleetClay(save);
            var expected = new Mesh();
            using var surface = new ClaySurface();
            try
            {
                var patience = new Patience(30);
                while (!clay.Ready)
                {
                    patience.Check("The stored clay never built");
                    clay.Update();
                    yield return null;
                }
                surface.Finish(expected, ShipClay.Build(save.Designs[0].Blueprint), true);
                var (one, other) = (clay.Copy(save.Designs[0].Number), clay.Copy(save.Designs[0].Number));
                Assert.AreNotSame(one, other);
                Assert.AreEqual((expected.vertexCount, expected.GetIndexCount(0), expected.bounds), (one.vertexCount, one.GetIndexCount(0), one.bounds));
                UnityEngine.Object.DestroyImmediate(one);
                UnityEngine.Object.DestroyImmediate(other);
            }
            finally
            {
                clay.Dispose();
                UnityEngine.Object.DestroyImmediate(expected);
            }
        }

        [UnityTest]
        public IEnumerator EveryDesignIsPhotographedOnce()
        {
            var save = Take(Flying());
            var taken = new List<Texture2D>();
            using var clay = new FleetClay(save, (design, mesh) =>
            {
                Assert.AreSame(save.Designs[taken.Count].Blueprint, design);
                Assert.Greater(mesh.vertexCount, 0);
                taken.Add(new Texture2D(4, 4));
                return taken[^1];
            });
            var patience = new Patience(30);
            while (!clay.Ready)
            {
                patience.Check("The stored designs were never photographed");
                var before = taken.Count;
                clay.Update();
                Assert.LessOrEqual(taken.Count, before + 1, "One a frame");
                yield return null;
            }
            Assert.AreEqual(save.Designs.Length, taken.Count);
            var number = save.Designs[0].Number;
            Assert.AreSame(taken[0], clay.TakePicture(number));
            Assert.IsNull(clay.TakePicture(number), "Only one owner");
            clay.Dispose();
            Assert.IsTrue(taken[0] != null, "It belongs to the flight now");
            UnityEngine.Object.DestroyImmediate(taken[0]);
        }

        // The whole way: launch, let the game save itself, leave, and come back to the same flight.
        [UnityTest]
        public IEnumerator AFlightIsStillThereAfterItWasLeft()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(0);
            yield return AwaitMenu();
            Assert.AreEqual(("Play", false), (_home.Q<Button>("play").text, _home.ClassListContains("offered")), "A new player");
            var manager = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            var design = ShipBlueprintTests.Mochi();
            var clay = new Mesh();
            using (var surface = new ClaySurface())
            {
                surface.Finish(clay, ShipClay.Build(design), true);
            }
            var picture = new Texture2D(4, 4);
            // Not the time of its engines at full, which anyone could work out again.
            const float Balanced = 9.3f;
            var specs = ShipBlueprintTests.Derive(design);
            specs.Balance(Balanced);
            ClayShipSystem.Send(manager, new ShipLaunch { Name = ShipName.From("Mochi"), Specs = specs, Funds = 1000 }, design, clay, picture);
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return SpaceJunkyardTests.AwaitChange(() => GameStore.Auto.IsFree && Load(GameStore.Auto).State == StoredState.Ready);
            // The system may end a paused app without another word.
            yield return SpaceJunkyardTests.AwaitChange(() => Elapsed() > Load(GameStore.Auto).Save.Elapsed + 0.5);
            Assert.Greater(Elapsed(), (double)Load(GameStore.Auto).Save.Elapsed);
            manager.World.GetExistingSystemManaged<AutoSaveSystem>().SaveNow();
            Assert.AreEqual(Elapsed(), (double)Load(GameStore.Auto).Save.Elapsed, "Saved at once");
            var game = GameWorld.Get<Ledger>(manager).Game;
            var pictures = manager.World.GetExistingSystemManaged<ClayShipSystem>();
            Assert.AreEqual(picture, pictures.Picture(1));

            yield return SceneManager.LoadSceneAsync(0);
            yield return SpaceJunkyardTests.AwaitChange(() => !GameWorld.Has<ShipSlip>(manager));
            var stored = Load(GameStore.Auto);
            Assert.AreEqual((StoredState.Ready, game), (stored.State, stored.Save.Game));
            yield return AwaitMenu();
            yield return SpaceJunkyardTests.AwaitChange(() => _home.ClassListContains("offered"));
            Assert.AreEqual(("Continue", "New game", true), (_home.Q<Button>("continue").text, _home.Q<Button>("play").text,
                _home.Q("continue").enabledInHierarchy));
            SpaceJunkyardTests.Submit(_home.Q<Button>("continue"));
            yield return SpaceJunkyardTests.AwaitChange(() =>
            {
                using var undesigned = manager.CreateEntityQuery(typeof(ShipNumber), ComponentType.Exclude<ShipDesign>());
                Assert.IsTrue(undesigned.IsEmpty, "The scene brought its own ship");
                return GameWorld.Has<ShipNumber>(manager);
            });
            var ship = GameWorld.Get<ShipSelection>(manager).Ship;
            Assert.AreEqual((game, 200L), (GameWorld.Get<Ledger>(manager).Game, GameWorld.Get<GameResources>(manager).Cash));
            Assert.GreaterOrEqual(GameWorld.Get<GameDynamics>(manager).ElapsedTime, (double)stored.Save.Elapsed);
            Assert.AreEqual("Mochi", manager.GetComponentData<ShipName>(ship).Value.ToString());
            Assert.AreEqual((Balanced, Balanced),
                (manager.GetComponentData<Collector>(ship).BurnSeconds, manager.GetComponentData<ShipDesign>(ship).BurnSeconds));
            Assert.IsTrue(GameWorld.Has<OwnedClay>(manager), "It wears its clay from the first frame");
            Assert.IsFalse(GameWorld.Has<LoadedClay>(manager) || GameWorld.Has<ComingGame>(manager));
            Assert.IsTrue(picture == null, "The picture of the game before is freed");
            Assert.IsTrue(pictures.Picture(1) != null, "It has its picture from the first frame");
            Assert.AreEqual(ShipPicture.Pixels, pictures.Picture(1).width);
            yield return CheckCopies(manager);
            yield return CheckForgotten(manager, stored.Save);

            double Elapsed()
            {
                return GameWorld.Get<GameDynamics>(manager).ElapsedTime;
            }
        }

        // Where no picture can be taken, a ship must not show one of the game before.
        private static IEnumerator CheckForgotten(EntityManager manager, GameSave save)
        {
            var plain = new FleetClay(save);
            yield return SpaceJunkyardTests.AwaitChange(() =>
            {
                plain.Update();
                return plain.Ready;
            });
            manager.World.GetExistingSystemManaged<GameLoadSystem>().Await(plain, ShipBlueprintTests.Catalog());
            yield return SpaceJunkyardTests.AwaitChange(() => !GameWorld.Has<ComingGame>(manager) && !GameWorld.Has<LoadedClay>(manager));
            Assert.IsTrue(GameWorld.Has<OwnedClay>(manager));
            Assert.IsTrue(manager.World.GetExistingSystemManaged<ClayShipSystem>().Picture(1) == null, "A picture of the game before");
        }

        // A loaded ship can be bought again, but never without clay: such a request would stay and block the next loading.
        private static IEnumerator CheckCopies(EntityManager manager)
        {
            var hud = manager.World.GetExistingSystemManaged<SalvageHudSystem>();
            GameWorld.Set(manager, new GameResources { Cash = 100000 });
            yield return SpaceJunkyardTests.AwaitChange(() => hud.CanBuyAgain);
            var first = hud.Selected;
            hud.BuyAgain(hud.AgainPrice);
            Assert.IsTrue(hud.Buying);
            yield return SpaceJunkyardTests.AwaitChange(() => !hud.Buying && hud.Fleet.Count == 2 && hud.Selected != first);
            Assert.IsTrue(GameRestore.IsReady(manager), "The request is gone");
            // Two are all there is room for.
            var second = hud.Selected;
            hud.ShowShip(first);
            yield return SpaceJunkyardTests.AwaitChange(() => hud.Selected == first);
            manager.DestroyEntity(second);
            yield return SpaceJunkyardTests.AwaitChange(() => hud.Fleet.Count == 1 && hud.CanBuyAgain);

            using (var pieces = manager.GetBuffer<ReplacedClay>(hud.Selected).Reinterpret<Entity>().ToNativeArray(Allocator.Temp))
            {
                manager.DestroyEntity(pieces);
            }
            manager.GetBuffer<ReplacedClay>(hud.Selected).Clear();
            hud.BuyAgain(hud.AgainPrice);
            Assert.IsFalse(hud.Buying || GameWorld.Has<ShipLaunch>(manager), "Asked for a ship without clay");
            yield return SpaceJunkyardTests.AwaitChange(() => !hud.CanBuyAgain);
            Assert.IsTrue(GameRestore.IsReady(manager));
        }

        // Whole as far as anyone can tell, and then the flight cannot take it.
        [UnityTest]
        public IEnumerator AGameThatFailsInTheFlightComesBackWithTheReason()
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            Store(Take(Flying()), GameSaves.Version);
            var bytes = Read(AutoSlot.Name);
            yield return OpenMenu();
            var manager = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            var clay = new FleetClay(Load(new AutoSlot(_disk)).Save);
            yield return SpaceJunkyardTests.AwaitChange(() =>
            {
                clay.Update();
                return clay.Ready;
            });
            clay.Save.Designs[0].Blueprint.Parts[1].Id = "drive.warp";
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("cannot be loaded"));
            manager.World.GetExistingSystemManaged<GameLoadSystem>().Await(clay, ShipBlueprintTests.Catalog());
            var flight = SceneManager.LoadSceneAsync("SampleScene");
            yield return SpaceJunkyardTests.AwaitChange(() => flight.isDone);
            yield return SpaceJunkyardTests.AwaitChange(() =>
            {
                Assert.IsFalse(GameWorld.Has<ShipNumber>(manager), "A ship in its place");
                return SceneManager.GetActiveScene().name == "Launcher";
            });
            yield return AwaitMenu();
            yield return SpaceJunkyardTests.AwaitChange(() => _home.ClassListContains("offered"));
            Assert.AreEqual(("Couldn't be loaded", false), (_home.Q<Label>("continue-reason").text, _home.Q("continue").enabledSelf));
            CollectionAssert.AreEqual(bytes, Read(AutoSlot.Name));
            Assert.IsFalse(GameStore.Auto.IsFree);
            Assert.IsNull(Done(GameStore.Auto.PrepareAsync(ShipBlueprintTests.Catalog())));
            CollectionAssert.AreEqual(bytes, Read(Kept().Single()), "A later version may load it");
        }

        [UnityTest]
        public IEnumerator AGameThatCannotBeLoadedSaysWhyAndLeavesOnlyANewOne()
        {
            yield return new EnterPlayMode();
            var save = Take(Flying());
            save.Designs[0].Blueprint.Parts[1].Id = "drive.warp";
            GameStore.Use(_disk = new StubbornBackend());
            Store(save, GameSaves.Version);
            yield return SceneManager.LoadSceneAsync(0);
            yield return AwaitMenu();
            yield return SpaceJunkyardTests.AwaitChange(() => _home.ClassListContains("offered"));
            Assert.IsFalse(_home.Q("continue").enabledSelf);
            Assert.AreEqual(("Unknown part", "New game"), (_home.Q<Label>("continue-reason").text, _home.Q<Button>("play").text));
            Assert.IsTrue(_home.Q("play").enabledInHierarchy);
        }

        // The studio intro plays first in a fresh editor.
        private IEnumerator AwaitMenu()
        {
            yield return null;
            _home = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement.Q("home");
            yield return new WaitUntil(() => _home.Q("play").enabledInHierarchy, TimeSpan.FromSeconds(25), () => Assert.Fail("No menu"));
        }

        private FleetTests Fleet()
        {
            var fleet = new FleetTests();
            fleet.SetUp();
            _fleets.Add(fleet);
            return fleet;
        }

        private FleetTests Flying()
        {
            var fleet = Fleet();
            fleet.Launch();
            return fleet;
        }

        private static GameSave Take(FleetTests fleet)
        {
            Assert.AreEqual(SaveMoment.Ready, new GameSnapshot(fleet.Manager).TryTake(out var save));
            return save;
        }

        private static StoredGame Load(AutoSlot slot)
        {
            return Done(slot.LoadAsync(ShipBlueprintTests.Catalog()));
        }

        // As another copy of the game would, perhaps a later version.
        private void Store(GameSave save, int version)
        {
            var document = new Saves(_disk).Open(new SaveType<GameSave>(AutoSlot.Name, version));
            Done(document.LoadAsync());
            Assert.AreEqual(SaveStatus.Done, Done(document.SaveAsync(save)).Status);
        }

        private byte[] Read(string name)
        {
            return Done(_disk.ReadAsync(name, false)).Bytes;
        }

        private string[] Kept()
        {
            return Done(_disk.ListAsync(AutoSlot.Kept)).Names.ToArray();
        }

        // A store in memory answers at once. Waiting for one that does not would stop the editor.
        private static T Done<T>(Task<T> task)
        {
            Assert.IsTrue(task.IsCompleted, "Still waiting");
            return task.GetAwaiter().GetResult();
        }

        internal sealed class StubbornBackend : ISaveBackend
        {
            private readonly MemoryBackend _memory = new();
            private volatile bool _writing;

            internal bool Full { get; set; }
            internal int Refused { get; private set; }
            // As a file that another program holds.
            internal bool Locked { get; set; }
            internal bool Breaks { get; set; }
            // As a real disk, which a worker writes to. Counts for what is opened from then on.
            internal bool Slow { get; set; }
            // A slow disk keeps what it writes for as long as this is closed.
            internal System.Threading.ManualResetEventSlim Gate { get; } = new(true);
            internal bool Writing => _writing;
            internal int Written { get; private set; }
            public BackendTraits Traits => Slow ? BackendTraits.Inline | BackendTraits.AnyThread : _memory.Traits;

            public Task<BackendAnswer> ReadAsync(string name, bool older)
            {
                return Locked ? Task.FromResult(new BackendAnswer(SaveStatus.Failed, detail: "Locked.")) : _memory.ReadAsync(name, older);
            }

            public Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
            {
                if (Breaks)
                {
                    throw new InvalidOperationException("Broken.");
                }
                if (Slow)
                {
                    _writing = true;
                    System.Threading.Thread.Sleep(300);
                    // Never for good, as the end of the Play Mode waits for the disk.
                    Gate.Wait(10000);
                    _writing = false;
                }
                Refused += Full ? 1 : 0;
                Written += Full ? 0 : 1;
                return Full ? Task.FromResult(new BackendAnswer(SaveStatus.Failed, detail: "Full.")) : _memory.WriteAsync(name, bytes, expected);
            }

            public Task<BackendAnswer> DeleteAsync(string name, string expected)
            {
                return _memory.DeleteAsync(name, expected);
            }

            public Task<SaveList> ListAsync(string prefix)
            {
                return _memory.ListAsync(prefix);
            }
        }
    }
}
