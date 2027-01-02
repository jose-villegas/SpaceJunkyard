using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using Shared.Persistence;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Garbage;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.SavedGames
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

        // Of an earlier version, with a part that nobody knows, and of a later version.
        [Test]
        public void AGameThatCannotBeLoadedStaysUntilThePlayerStartsANewOne([Values(-1, 0, 1)] int later)
        {
            var bytes = StoreUnfit(later);
            var slot = new AutoSlot(_disk);
            var stored = Load(slot);
            Assert.AreEqual((later > 0 ? StoredState.Newer : later < 0 ? StoredState.Damaged : StoredState.Unfit,
                later == 0 ? ShipFault.UnknownPart : ShipFault.None, false), (stored.State, stored.Fault, stored.Loadable));
            CheckStays(slot, bytes);
            slot.GiveUp();
            Assert.IsTrue(slot.IsFree);
            CollectionAssert.AreEqual(bytes, Read(AutoSlot.Name), "Until there is something to take its place");
            CheckTakesANewGame(slot);
        }

        [Test]
        public void ADamagedGameOffersTheStateBeforeItAndMakesWay()
        {
            var save = Take(Flying());
            Store(save, GameSaves.Version);
            Damage(AutoSlot.Name);
            var slot = new AutoSlot(_disk);
            var found = Load(slot);
            Assert.AreEqual((StoredState.Older, save.Game), (found.State, found.Save.Game));
            CheckTakesANewGame(slot);
        }

        [Test]
        public void WhatIsStoredStaysUntilTheNextGameIs([Values("damaged", "earlier", "unknown part")] string stored)
        {
            if (stored == "damaged")
            {
                Store(Take(Flying()), GameSaves.Version);
                Damage(AutoSlot.Name);
            }
            else
            {
                StoreUnfit(stored == "earlier" ? -1 : 0);
            }
            var bytes = Read(AutoSlot.Name);
            var slot = new AutoSlot(_disk);
            var state = Load(slot).State;
            Assert.AreEqual(stored == "damaged", state == StoredState.Older, "It has a state before it that loads");
            slot.GiveUp();
            var next = Take(Flying());
            next.Game = 0;
            CheckKept("No game.");
            next.Game = 1;
            _disk.Full = true;
            CheckKept("Full.");
            (_disk.Full, _disk.Locked) = (false, true);
            CheckKept("Locked.");
            CheckTakesANewGame(slot);

            void CheckKept(string why)
            {
                StringAssert.Contains(why, Done(slot.SaveAsync(next)));
                _disk.Locked = false;
                CollectionAssert.AreEqual(bytes, Read(AutoSlot.Name), why);
                Assert.AreEqual(state, Load(new AutoSlot(_disk)).State, why);
                Assert.IsTrue(slot.IsFree, why);
            }
        }

        [Test]
        public void AGameNobodyCouldReadAtTheStartStays([Values] bool damaged)
        {
            var bytes = StoreUnfit(damaged ? -1 : 0);
            var slot = new AutoSlot(_disk);
            _disk.Locked = true;
            Assert.AreEqual((StoredState.Unknown, false), (Load(slot).State, slot.IsFree));
            slot.GiveUp();
            StringAssert.Contains("Locked.", Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            _disk.Locked = false;
            CheckStays(slot, bytes);
        }

        // On the way back from the flight, or later if something else holds the file then.
        [Test]
        public void ARefusedGameStaysUntilThePlayerStartsANewOne([Values] bool locked)
        {
            Store(Take(Flying()), GameSaves.Version);
            var bytes = Read(AutoSlot.Name);
            var slot = new AutoSlot(_disk);
            Load(slot);
            _disk.Locked = locked;
            Assert.AreEqual(locked ? StoredState.Unknown : StoredState.Ready, Load(slot).State);
            slot.Refuse();
            _disk.Locked = false;
            CheckStays(slot, bytes);
            slot.GiveUp();
            CheckTakesANewGame(slot);
        }

        [Test]
        public void AGameThePlayerWasOfferedMakesWay()
        {
            Store(Take(Flying()), GameSaves.Version);
            var slot = new AutoSlot(_disk);
            Load(slot);
            _disk.Full = true;
            StringAssert.Contains("Full.", Done(slot.SaveAsync(Take(Flying()))));
            _disk.Full = false;
            Assert.IsNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())));
            CheckTakesANewGame(slot);
        }

        // Nobody was asked about that one, whatever was given up before. It may be a later state of the same game.
        [Test]
        public void WhatAnotherCopyOfTheGameStoresStays([Values(0, 1)] int later, [Values] bool same)
        {
            StoreUnfit(-1);
            var slot = new AutoSlot(_disk);
            Load(slot);
            slot.GiveUp();
            var own = Take(Flying());
            Assert.IsNull(Done(slot.SaveAsync(own)));
            var other = Take(Flying());
            other.Game = same ? own.Game : other.Game;
            Store(other, GameSaves.Version + later);
            var bytes = Read(AutoSlot.Name);
            Assert.IsNotNull(Done(slot.SaveAsync(own)));
            CheckStays(slot, bytes);
        }

        // A later version stores its game there before the first save, or after that one failed.
        [Test]
        public void GivingUpOneGameGivesUpNoOther([Values] bool failed)
        {
            StoreUnfit(-1);
            var slot = new AutoSlot(_disk);
            Load(slot);
            slot.GiveUp();
            if (failed)
            {
                _disk.Full = true;
                StringAssert.Contains("Full.", Done(slot.SaveAsync(Take(Flying()))));
                _disk.Full = false;
            }
            Done(_disk.DeleteAsync(AutoSlot.Name, Done(_disk.ReadAsync(AutoSlot.Name, false)).Revision));
            Store(Take(Flying()), GameSaves.Version + 1);
            var bytes = Read(AutoSlot.Name);
            Assert.IsNotNull(Done(slot.SaveAsync(Take(Flying()))));
            CheckStays(slot, bytes);
        }

        // Its last state is damaged, and the one before it is of a later version or held by another program.
        [Test]
        public void ADamagedGameStaysWhileTheOneBeforeItMayBeGood([Values] bool later)
        {
            Store(Take(Flying()), GameSaves.Version + (later ? 1 : 0));
            Damage(AutoSlot.Name);
            _disk.OlderLocked = !later;
            var bytes = Read(AutoSlot.Name);
            var slot = new AutoSlot(_disk);
            Assert.AreEqual(later ? StoredState.Newer : StoredState.Unknown, Load(slot).State);
            CheckStays(slot, bytes);
        }

        // The answer to a save comes after the player was offered what is stored by then.
        [Test]
        public async Task ALateAnswerDoesNotTakeBackWhatThePlayerWasOffered()
        {
            _disk.Slow = true;
            var slot = new AutoSlot(_disk);
            Load(slot);
            _disk.Slow = false;
            Store(Take(Flying()), GameSaves.Version);
            _disk.Slow = true;
            var late = slot.SaveAsync(Take(Flying()));
            Assert.AreEqual((StoredState.Ready, true), (Load(slot).State, slot.IsFree));
            Assert.IsNotNull(await late);
            Assert.IsTrue(slot.IsFree);
        }

        // The app may be left while the disk still writes the first save.
        [Test]
        public void TwoSavesAtOnceTakeThePlaceOfADamagedGame()
        {
            StoreUnfit(-1);
            _disk.Slow = true;
            var slot = new AutoSlot(_disk);
            Load(slot);
            slot.GiveUp();
            _disk.Gate.Reset();
            var before = _disk.Written;
            var first = slot.SaveAsync(Take(Flying()));
            Assert.IsFalse(first.IsCompleted, "The disk is slow");
            var last = Take(Flying());
            _ = slot.SaveAsync(last);
            _disk.Gate.Set();
            slot.Flush();
            Assert.AreEqual(2, _disk.Written - before);
            var stored = Load(new AutoSlot(_disk));
            Assert.AreEqual((StoredState.Ready, last.Game), (stored.State, stored.Save.Game));
        }

        // A game that this version cannot load, and what is stored of it.
        private byte[] StoreUnfit(int later)
        {
            var save = Take(Flying());
            save.Designs[0].Blueprint.Parts[1].Id = later == 0 ? "drive.warp" : "drive.booster";
            Store(save, GameSaves.Version + later);
            return Read(AutoSlot.Name);
        }

        // The state before it is still whole.
        private void Damage(string name)
        {
            var stored = Done(_disk.ReadAsync(name, false));
            Done(_disk.WriteAsync(name, Encoding.ASCII.GetBytes("broken"), stored.Revision));
        }

        private void CheckStays(AutoSlot slot, byte[] bytes)
        {
            Assert.IsNotNull(Done(slot.PrepareAsync(ShipBlueprintTests.Catalog())), "Nobody gave it up");
            Assert.IsFalse(slot.IsFree);
            Assert.ThrowsAsync<InvalidOperationException>(() => slot.SaveAsync(Take(Flying())));
            CollectionAssert.AreEqual(bytes, Read(AutoSlot.Name));
        }

        // Twice, as the store itself still has the state before the last one.
        private void CheckTakesANewGame(AutoSlot slot)
        {
            var next = Take(Flying());
            for (var i = 0; i < 2; i++)
            {
                Assert.IsNull(Done(slot.SaveAsync(next)));
                Assert.IsTrue(slot.IsFree);
            }
            var stored = Load(new AutoSlot(_disk));
            Assert.AreEqual((StoredState.Ready, next.Game), (stored.State, stored.Save.Game));
            CollectionAssert.AreEqual(new[] { AutoSlot.Name }, Done(_disk.ListAsync("")).Names, "No copy");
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
                exhaust.Relight(ShipFlight.Of(flight, default));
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
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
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
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return SpaceJunkyardTests.AwaitChange(() => GameStore.Auto.IsFree && Load(GameStore.Auto).State == StoredState.Ready);
            // The system may end a paused app without another word.
            yield return SpaceJunkyardTests.AwaitChange(() => Elapsed() > Load(GameStore.Auto).Save.Elapsed + 0.5);
            Assert.Greater(Elapsed(), (double)Load(GameStore.Auto).Save.Elapsed);
            manager.World.GetExistingSystemManaged<AutoSaveSystem>().SaveNow();
            Assert.AreEqual(Elapsed(), (double)Load(GameStore.Auto).Save.Elapsed, "Saved at once");
            var game = GameWorld.Get<Ledger>(manager).Game;
            var pictures = manager.World.GetExistingSystemManaged<ClayShipSystem>();
            Assert.AreEqual(picture, pictures.Picture(1));

            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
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

        [UnityTest]
        public IEnumerator ContinueGroundsAnUnbalancedDesignUntilItIsRefitted()
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            var save = Take(Flying());
            var design = save.Designs[0];
            design.Blueprint.Parts[2].Rotation = Quaternion.Euler(0, 180, 0);
            design.BurnSeconds = 16;
            save.Ships[0].Cells = 1;
            save.Cash = 10000;
            Store(save, GameSaves.Version);
            yield return OpenMenu();
            yield return SpaceJunkyardTests.AwaitChange(() => _home.Q("continue").enabledInHierarchy);
            SpaceJunkyardTests.Submit(_home.Q<Button>("continue"));
            var manager = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            yield return SpaceJunkyardTests.AwaitChange(() => GameWorld.Has<OwnedClay>(manager) &&
                GameWorld.Has<ShipSelection>(manager));
            var ship = GameWorld.Get<ShipSelection>(manager).Ship;
            Assert.IsTrue(manager.HasComponent<Grounded>(ship));
            Assert.AreEqual(16, manager.GetComponentData<ShipDesign>(ship).BurnSeconds);
            yield return FlyToRefit(manager, ship);
            yield return Repair(manager, ship);
        }

        private static IEnumerator FlyToRefit(EntityManager manager, Entity ship)
        {
            var clock = GameWorld.Get<GameDynamics>(manager);
            clock.RequestedSpeed = 120;
            GameWorld.Set(manager, clock);
            yield return TestClock.Trip(65, () => manager.GetComponentData<OrbitTransfer>(ship).Burning &&
                manager.GetComponentData<EngineExhaust>(ship).Visible);
            var engines = manager.GetBuffer<ShipEngine>(ship, true);
            var nozzles = manager.GetBuffer<EngineNozzle>(ship, true);
            Assert.AreEqual(2, nozzles.Length);
            var first = EngineNozzle.Length(engines[nozzles[0].Engine].Throttle);
            var second = EngineNozzle.Length(engines[nozzles[1].Engine].Throttle);
            Assert.Greater(first, 0);
            Assert.AreEqual(first, second, "The borrowed burn lights both existing nozzles equally");
            yield return TestClock.Trip(65, () => RefitBay.Admits(manager, ship), 0.1f);
            Assert.IsFalse(manager.GetComponentData<EngineExhaust>(ship).Visible);
        }

        private static IEnumerator Repair(EntityManager manager, Entity ship)
        {
            Assert.IsTrue(RefitBay.TryOpen(manager, ship));
            var blueprint = ShipBlueprintTests.Mochi();
            var catalog = ShipBlueprintTests.Catalog();
            var job = new ShipBalanceJob(blueprint, catalog);
            var work = job.Schedule();
            work.Complete();
            var drive = job.Drive();
            job.Dispose(work);
            var specs = ShipBlueprintTests.Derive(blueprint);
            specs.Balance(drive.Balance.BurnSeconds);
            var refit = new ShipRefit { Ship = ship, Name = ShipName.From("Repaired"), Specs = specs };
            Entity request = default;
            ClayMeshTests.WithLight(ShipClay.Build(blueprint), mesh =>
                request = ClayShipSystem.Send(manager, refit, blueprint, UnityEngine.Object.Instantiate(mesh), drive: drive));
            yield return SpaceJunkyardTests.AwaitChange(() => !manager.Exists(request) || manager.GetComponentData<ShipRefit>(request).Refused);
            Assert.IsFalse(manager.Exists(request), "The repaired ship wears its refit");
            Assert.IsFalse(manager.HasComponent<Grounded>(ship));
            Assert.AreEqual(2, manager.GetBuffer<ShipEngine>(ship, true).Length);
            Assert.AreEqual(1, manager.GetBuffer<ShipEngine>(ship, true)[0].Throttle, 0.001f);
            RefitBay.Close(manager);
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
            var stored = Load(new AutoSlot(_disk));
            var clay = new FleetClay(stored.Save) { Revision = stored.Revision };
            yield return SpaceJunkyardTests.AwaitChange(() =>
            {
                clay.Update();
                return clay.Ready;
            });
            clay.Save.Designs[0].Blueprint.Parts[1].Id = "drive.warp";
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("cannot be loaded"));
            manager.World.GetExistingSystemManaged<GameLoadSystem>().Await(clay, ShipBlueprintTests.Catalog());
            var flight = SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return SpaceJunkyardTests.AwaitChange(() => flight.isDone);
            yield return SpaceJunkyardTests.AwaitChange(() =>
            {
                Assert.IsFalse(GameWorld.Has<ShipNumber>(manager), "A ship in its place");
                return SceneManager.GetActiveScene().name == SceneNames.Launcher;
            });
            yield return AwaitMenu();
            yield return SpaceJunkyardTests.AwaitChange(() => _home.ClassListContains("offered"));
            Assert.AreEqual(("Couldn't be loaded", false), (_home.Q<Label>("continue-reason").text, _home.Q("continue").enabledSelf));
            CollectionAssert.AreEqual(bytes, Read(AutoSlot.Name));
            CheckStays(GameStore.Auto, bytes);
            SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
            yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
            CollectionAssert.AreEqual(bytes, Read(AutoSlot.Name));
            CheckTakesANewGame(GameStore.Auto);

            yield return OpenMenu();
            Assert.IsTrue(_home.Q("continue").enabledSelf, "Another game is stored by now");
        }

        [UnityTest]
        public IEnumerator AGameThatCannotBeLoadedSaysWhyAndLeavesOnlyANewOne([Values] bool earlier)
        {
            yield return new EnterPlayMode();
            var save = Take(Flying());
            save.Designs[0].Blueprint.Parts[1].Id = earlier ? "drive.booster" : "drive.warp";
            GameStore.Use(_disk = new StubbornBackend());
            Store(save, earlier ? GameSaves.Version - 1 : GameSaves.Version);
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return AwaitMenu();
            yield return SpaceJunkyardTests.AwaitChange(() => _home.ClassListContains("offered"));
            Assert.IsFalse(_home.Q("continue").enabledSelf);
            Assert.AreEqual((earlier ? "Damaged" : "Unknown part", "New game"), (_home.Q<Label>("continue-reason").text, _home.Q<Button>("play").text));
            Assert.IsTrue(_home.Q("play").enabledInHierarchy);
        }

        private IEnumerator AwaitMenu()
        {
            yield return null;
            _home = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement.Q("home");
            Assert.IsTrue(_home.Q("play").enabledInHierarchy, "No menu after entering Launcher directly");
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
            var type = new SaveType<GameSave>(AutoSlot.Name, version);
            if (version > GameSaves.Version)
            {
                type.Upgrade<GameSave, GameSave>(GameSaves.Version, old => old);
            }
            var document = new Saves(_disk).Open(type);
            Done(document.LoadAsync());
            Assert.AreEqual(SaveStatus.Done, Done(document.SaveAsync(save)).Status);
        }

        private byte[] Read(string name)
        {
            return Done(_disk.ReadAsync(name, false)).Bytes;
        }

        // A store in memory answers at once. Waiting for one that does not would stop the editor.
        private static T Done<T>(Task<T> task)
        {
            Assert.IsTrue(task.IsCompleted, "Still waiting");
            return task.GetAwaiter().GetResult();
        }

        internal sealed class StubbornBackend : ISaveBackend
        {
            private readonly ISaveBackend _store;
            private volatile bool _writing;
            private volatile bool _reading;

            internal bool Full { get; set; }
            internal int StopAfter { get; set; } = int.MaxValue;
            internal int Refused { get; private set; }
            // As a file that another program holds.
            internal bool Locked { get; set; }
            // Only the state before the last one.
            internal bool OlderLocked { get; set; }
            internal bool Breaks { get; set; }
            // As a real disk, which a worker writes to. Counts for what is opened from then on.
            internal bool Slow { get; set; }
            internal bool HoldOwnReads { get; set; }
            // A slow disk keeps what it writes for as long as this is closed.
            internal System.Threading.ManualResetEventSlim Gate { get; } = new(true);
            // And what it reads.
            internal System.Threading.ManualResetEventSlim ReadGate { get; } = new(true);
            internal bool Writing => _writing;
            internal bool Reading => _reading;
            internal bool ReadTimedOut { get; private set; }
            internal int Written { get; private set; }
            public BackendTraits Traits => Slow || HoldOwnReads ? BackendTraits.Inline | BackendTraits.AnyThread : _store.Traits;

            internal StubbornBackend(ISaveBackend store = null)
            {
                _store = store ?? new MemoryBackend();
            }

            public Task<BackendAnswer> ReadAsync(string name, bool older)
            {
                if (Slow || HoldOwnReads && name.StartsWith(OwnSaves.Prefix, StringComparison.Ordinal))
                {
                    _reading = true;
                    ReadTimedOut |= !ReadGate.Wait(10000);
                    _reading = false;
                }
                return Locked || (older && OlderLocked)
                    ? Task.FromResult(new BackendAnswer(SaveStatus.Failed, detail: "Locked."))
                    : _store.ReadAsync(name, older);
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
                if (Locked)
                {
                    return Task.FromResult(new BackendAnswer(SaveStatus.Failed, detail: "Locked."));
                }
                var full = Full || Written >= StopAfter;
                Refused += full ? 1 : 0;
                Written += full ? 0 : 1;
                return full ? Task.FromResult(new BackendAnswer(SaveStatus.Failed, detail: "Full.")) : _store.WriteAsync(name, bytes, expected);
            }

            public Task<BackendAnswer> DeleteAsync(string name, string expected)
            {
                return Locked ? Task.FromResult(new BackendAnswer(SaveStatus.Failed, detail: "Locked.")) : _store.DeleteAsync(name, expected);
            }

            public Task<SaveList> ListAsync(string prefix)
            {
                return _store.ListAsync(prefix);
            }
        }
    }
}
