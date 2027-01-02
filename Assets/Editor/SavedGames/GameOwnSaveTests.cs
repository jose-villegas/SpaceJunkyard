using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shared.Persistence;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Menu;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Tests.Garbage;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.SavedGames
{
    // The player's own saves, and the question before a new game takes the automatic one.
    public partial class GameAutoSaveTests
    {
        [Test]
        public void AGameIsSavedOverItsOwnSaveAndNoOther()
        {
            var own = new OwnSaves(_disk);
            var fleet = Flying();
            var (one, other) = (Take(fleet), Take(Flying()));
            Assert.AreEqual((OwnSaveResult.Done, 1), (Save(own, one), one.OwnSave));
            Assert.AreEqual((OwnSaveResult.Done, 2), (Save(own, other), other.OwnSave));
            var bytes = Read("save-2");
            one.Cash = 4321;
            Assert.AreEqual((OwnSaveResult.Done, 1), (Save(own, one), one.OwnSave));
            Assert.AreEqual(4321, LoadOwn(1).Save.Cash);
            CollectionAssert.AreEqual(bytes, Read("save-2"));
            CollectionAssert.AreEqual(new[] { "save-1", "save-2" }, OwnNames());

            // A game knows its save as long as it runs, and the next one has none.
            var copy = Fleet();
            GameRestore.Apply(copy.Manager, LoadOwn(2).Save, ShipBlueprintTests.Catalog(), design => 0);
            Assert.AreEqual(2, Take(copy).OwnSave);
            copy.Manager.DestroyEntity(copy.ShipAt(1));
            copy.Launch();
            Assert.AreEqual(0, Take(copy).OwnSave);
        }

        // The automatic state is older than the first save made of it, as after "Save" and the way back from the yard.
        [Test]
        public void AStateThatDoesNotKnowItsSaveFindsIt()
        {
            var fleet = Flying();
            var (state, again) = (Take(fleet), Take(fleet));
            Save(new OwnSaves(_disk), Take(Flying()));
            Save(new OwnSaves(_disk), state);
            Save(new OwnSaves(_disk), Take(Flying()));
            Assert.AreEqual(0, again.OwnSave);
            Assert.IsTrue(Holds(new OwnSaves(_disk), again));
            again.Cash++;
            Assert.IsFalse(Holds(new OwnSaves(_disk), again));
            Assert.AreEqual((OwnSaveResult.Done, 2), (Save(new OwnSaves(_disk), again), again.OwnSave));
            Assert.AreEqual(3, OwnNames().Length);
        }

        [Test]
        public void WhatIsNotThisGameIsNeverWrittenOver()
        {
            var unfit = Take(Flying());
            unfit.OwnSave = 1;
            unfit.Designs[0].Blueprint.Parts[1].Id = "drive.warp";
            StoreOwn(1, unfit, GameSaves.Version);
            StoreOwn(2, Take(Flying()), GameSaves.Version);
            StoreOwn(3, Take(Flying()), GameSaves.Version + 1);
            Done(_disk.WriteAsync("save-4", new byte[] { 1, 2, 3 }, null));
            var before = Enumerable.Range(1, 4).Select(number => Read($"save-{number}")).ToArray();
            for (var number = 1; number <= 4; number++)
            {
                var save = Take(Flying());
                save.Game = number == 1 ? unfit.Game : save.Game;
                save.OwnSave = number;
                Assert.IsFalse(Holds(new OwnSaves(_disk), save));
                Assert.AreEqual((OwnSaveResult.Done, 4 + number), (Save(new OwnSaves(_disk), save), save.OwnSave));
            }
            for (var number = 1; number <= 4; number++)
            {
                CollectionAssert.AreEqual(before[number - 1], Read($"save-{number}"));
            }
        }

        [Test]
        public void TenSavesAreAllThereIsRoomFor()
        {
            var own = new OwnSaves(_disk);
            var first = Take(Flying());
            Save(own, first);
            for (var i = 1; i < OwnSaves.Most; i++)
            {
                Assert.AreEqual(OwnSaveResult.Done, Save(own, Take(Flying())));
            }
            var names = OwnNames();
            Assert.AreEqual(10, names.Length);
            var bytes = names.Select(Read).ToArray();
            var late = Take(Flying());
            Assert.AreEqual((OwnSaveResult.Full, 0), (Save(own, late), late.OwnSave));
            CollectionAssert.AreEqual(names, OwnNames());
            for (var i = 0; i < names.Length; i++)
            {
                CollectionAssert.AreEqual(bytes[i], Read(names[i]));
            }
            first.Cash++;
            Assert.AreEqual((OwnSaveResult.Done, 1), (Save(own, first), first.OwnSave), "It has a place");
        }

        [Test]
        public void PreparingAPlaceDoesNotGiveUpWhatArrivesAfterwards()
        {
            var own = new OwnSaves(_disk);
            var save = Take(Flying());
            var (result, number) = Done(own.PrepareAsync(save, ShipBlueprintTests.Catalog()));
            Assert.AreEqual((OwnSaveResult.Done, 1), (result, number));
            Assert.AreEqual(0, save.OwnSave);
            CollectionAssert.IsEmpty(OwnNames());

            var other = Take(Flying());
            StoreOwn(number, other, GameSaves.Version);
            Assert.AreEqual(OwnSaveResult.Failed, Done(own.WriteAsync(save, number)));
            Assert.AreEqual(0, save.OwnSave);
            Assert.AreEqual(other.Game, LoadOwn(number).Save.Game);
        }

        [UnityTest]
        public IEnumerator SaveFirstKeepsTheOldGameAcrossAStorageFailure(
            [Values(0, 1, 2)] int writesBeforeFailure)
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            var old = Take(Flying());
            Store(old, GameSaves.Version);
            yield return OpenMenu();
            yield return SpaceJunkyardTests.AwaitChange(() => !Waits("play"));
            var launcher = Object.FindAnyObjectByType<Launcher>();
            var now = 0d;
            launcher.Clock = () => now;
            SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
            var question = _home.panel.visualTree.Q("ask");
            yield return SpaceJunkyardTests.AwaitChange(() => question.resolvedStyle.display == DisplayStyle.Flex);

            _disk.StopAfter = _disk.Written + writesBeforeFailure;
            now += 1;
            SpaceJunkyardTests.Submit(question.Q<Button>("ask-save"));
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard,
                System.TimeSpan.FromSeconds(4), () => Assert.Fail("Save held the game at the launcher."));
            Assert.AreEqual(SceneNames.Shipyard, SceneManager.GetActiveScene().name, "A failed write may not hold the question open");

            var next = Flying();
            var nextGame = Take(next).Game;
            var autosave = next.World.GetOrCreateSystemManaged<AutoSaveSystem>();
            autosave.SaveNow();
            var auto = Load(new AutoSlot(_disk)).Save.Game;
            Assert.AreEqual(writesBeforeFailure == 2 ? nextGame : old.Game, auto);
            Assert.IsTrue(auto == old.Game || LoadOwn(1).Save?.Game == old.Game, "The old game has a copy");

            _disk.StopAfter = int.MaxValue;
            autosave.SaveNow();
            Assert.AreEqual(old.Game, LoadOwn(1).Save.Game);
            Assert.AreEqual(nextGame, Load(new AutoSlot(_disk)).Save.Game);
        }

        [UnityTest]
        public IEnumerator TheYardOpensBeforeSaveFirstReplacesTheExistingCopyAndPauseFlushesIt()
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            var fleet = Flying();
            var previous = Take(fleet);
            StoreOwn(1, previous, GameSaves.Version);
            var old = Take(fleet);
            old.OwnSave = 1;
            old.Cash++;
            Store(old, GameSaves.Version);
            _disk.Slow = true;
            _disk.Gate.Reset();
            try
            {
                yield return OpenMenu();
                yield return SpaceJunkyardTests.AwaitChange(() => !Waits("play"));
                var now = 0d;
                Object.FindAnyObjectByType<Launcher>().Clock = () => now;
                SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
                var ask = _home.panel.visualTree.Q("ask");
                yield return SpaceJunkyardTests.AwaitChange(() => ask.resolvedStyle.display == DisplayStyle.Flex);
                now += 1;
                SpaceJunkyardTests.Submit(ask.Q<Button>("ask-save"));
                yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard && _disk.Writing);
                Assert.AreEqual(previous.Cash, LoadOwn(1).Save.Cash, "The original copy is still there while the write waits.");
                var yard = GameObject.Find("Shipyard");
                var release = System.Threading.Tasks.Task.Run(() => _disk.Gate.Set());
                yard.SendMessage("OnApplicationPause", true);
                Assert.AreEqual(old.Cash, LoadOwn(1).Save.Cash, "Pause drains the actual write.");
                Assert.AreEqual(old.Game, Load(new AutoSlot(_disk)).Save.Game);
                CollectionAssert.AreEqual(new[] { "save-1" }, OwnNames());
                yield return SpaceJunkyardTests.AwaitChange(() => release.IsCompleted);
            }
            finally
            {
                _disk.Gate.Set();
            }
        }

        [UnityTest]
        public IEnumerator TheOldGameWarningSurvivesEditsAndDesignErrorsUntilStorageRecovers()
        {
            const string warning = "Last game not saved, so this one can't be either. Storage full?";
            yield return new EnterPlayMode();
            var previous = Preferences.Store;
            Preferences.Store = new SessionPreferences();
            GameStore.Use(_disk = new StubbornBackend());
            Store(Take(Flying()), GameSaves.Version);
            LoadingSteps.Choose(LoadingStep.OwnSave, LoadingEffect.Fails);
            try
            {
                yield return OpenMenu();
                yield return SpaceJunkyardTests.AwaitChange(() => !Waits("play"));
                var now = 0d;
                Object.FindAnyObjectByType<Launcher>().Clock = () => now;
                SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
                var ask = _home.panel.visualTree.Q("ask");
                yield return SpaceJunkyardTests.AwaitChange(() => ask.resolvedStyle.display == DisplayStyle.Flex);
                now += 1;
                SpaceJunkyardTests.Submit(ask.Q<Button>("ask-save"));
                yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
                var yard = GameObject.Find("Shipyard").GetComponent<UIDocument>().rootVisualElement;
                yield return SpaceJunkyardTests.AwaitChange(() => Says(yard, warning));
                LoadingSteps.Choose(LoadingStep.Design, LoadingEffect.Fails);
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Could not save the draft"));
                SpaceJunkyardTests.Submit(yard.Q<Button>("save"));
                SpaceJunkyardTests.Submit(yard.Q<Button>("name-save"));
                yield return SpaceJunkyardTests.AwaitChange(() =>
                    Says(yard.Q("screen-toast"), "Could not save the design"));
                Assert.IsTrue(Says(yard.Q("messages"), warning));

                var scene = SceneManager.LoadSceneAsync(SceneNames.SampleScene);
                yield return SpaceJunkyardTests.AwaitChange(() => scene.isDone);
                var flight = Object.FindAnyObjectByType<SalvageHud>().GetComponent<UIDocument>().rootVisualElement;
                yield return SpaceJunkyardTests.AwaitChange(() => Says(flight, warning));
                LoadingSteps.Choose(LoadingStep.OwnSave, LoadingEffect.None);
                Assert.IsTrue(GameStore.CanReplaceOldGame(10, flush: true));
                Assert.IsFalse(GameStore.OldGameFailed);
                yield return SpaceJunkyardTests.AwaitChange(() => !Says(flight, warning));
            }
            finally
            {
                LoadingSteps.ChooseAll(LoadingEffect.None);
                Preferences.Store = previous;
            }

            static bool Says(VisualElement panel, string words) =>
                panel != null && panel.Query<Label>().ToList().Any(label => label.text == words &&
                    label.resolvedStyle.visibility == Visibility.Visible && label.worldBound.height > 0);
        }

        // Of the ten one is of an earlier version, one of a later one, and one has only lost its last state.
        [Test]
        public void OnlyAnUnreadableSaveMakesWayOnceItsPlaceIsNeeded()
        {
            for (var number = 1; number < OwnSaves.Most; number++)
            {
                StoreOwn(number, Take(Flying()), GameSaves.Version + (number == 1 ? -1 : number == 2 ? 1 : 0));
            }
            Damage("save-3");
            var own = new OwnSaves(_disk);
            var (last, next) = (Take(Flying()), Take(Flying()));
            Assert.AreEqual((OwnSaveResult.Done, 10), (Save(own, last), last.OwnSave));
            var names = OwnNames();
            var bytes = names.Select(Read).ToArray();
            _disk.Locked = true;
            Assert.AreEqual(OwnSaveResult.Full, Save(own, next), "Nobody knows what they are");
            _disk.Locked = false;
            _disk.Full = true;
            Assert.AreEqual(OwnSaveResult.Failed, Save(own, next));
            _disk.Full = false;
            CollectionAssert.AreEqual(bytes, names.Select(Read), "Nothing took its place");
            Assert.AreEqual((OwnSaveResult.Done, 1), (Save(own, next), next.OwnSave));
            Assert.AreEqual(next.Game, LoadOwn(1).Save.Game);
            CollectionAssert.AreEqual(names, OwnNames());
            Assert.AreEqual(OwnSaveResult.Full, Save(own, Take(Flying())), "The others count");
        }

        // Its last state is damaged, and the one before it is of a later version or held by another program.
        [Test]
        public void ADamagedSaveKeepsItsPlaceWhileTheOneBeforeItMayBeGood([Values] bool later)
        {
            for (var number = 1; number <= OwnSaves.Most; number++)
            {
                StoreOwn(number, Take(Flying()), GameSaves.Version + (later && number == 1 ? 1 : 0));
            }
            Damage("save-1");
            _disk.OlderLocked = !later;
            var bytes = OwnNames().Select(Read).ToArray();
            Assert.AreEqual(OwnSaveResult.Full, Save(new OwnSaves(_disk), Take(Flying())));
            CollectionAssert.AreEqual(bytes, OwnNames().Select(Read));
        }

        [Test]
        public void OnlyWhatThePlayerWouldMissCountsAsNotSaved()
        {
            var own = new OwnSaves(_disk);
            var fleet = Flying();
            Assert.IsFalse(Holds(own, Take(fleet)));
            Save(own, Take(fleet));
            Assert.IsTrue(Holds(own, Take(fleet)));
            for (var i = 0; i < 10; i++)
            {
                CollectionTests.SolarTick(fleet.World, 1);
            }
            Assert.IsTrue(Holds(own, Take(fleet)), "Time alone");
            var ship = fleet.ShipAt(1);
            fleet.Load(ship, 5);
            Assert.IsFalse(Holds(own, Take(fleet)), "Cargo");
            fleet.Load(ship, 0);
            Assert.IsTrue(Holds(own, Take(fleet)));
            fleet.Order(ship, OrderAction.Collect);
            Assert.IsFalse(Holds(own, Take(fleet)), "An order");
        }

        [Test]
        public void ASaveThatFailsSaysSoAndCanBeTriedAgain()
        {
            var own = new OwnSaves(_disk);
            var save = Take(Flying());
            _disk.Full = true;
            Assert.AreEqual((OwnSaveResult.Failed, 0), (Save(own, save), save.OwnSave));
            StringAssert.Contains("Full.", own.Problem);
            Assert.IsEmpty(OwnNames());
            _disk.Full = false;
            Assert.AreEqual((OwnSaveResult.Done, 1), (Save(own, save), save.OwnSave));
        }

        [UnityTest]
        public IEnumerator ANewGameAsksOnceBeforeItTakesThePlaceOfAnUnsavedOne()
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            var save = Take(Flying());
            Store(save, GameSaves.Version);
            yield return OpenMenu();
            var question = _home.panel.visualTree.Q("ask");
            var play = _home.Q<Button>("play");
            Assert.AreEqual(DisplayStyle.None, question.resolvedStyle.display);
            play.Focus();
            SpaceJunkyardTests.Submit(play);
            yield return null;
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex, question.resolvedStyle.display);
            Assert.AreEqual(("Save first?", "The automatic save will be replaced.", "Save", "Don't save", "Cancel"),
                (Words("ask-question"), Words("ask-note"), Words("ask-save"), Words("ask-yes"), Words("ask-cancel")));
            CollectionAssert.AreEqual(new[] { "ask-save", "ask-cancel", "ask-yes" },
                question.Query<Button>().ToList().Select(button => button.name));
            Assert.IsTrue(_home.enabledInHierarchy, "The screen behind stays as it is");
            foreach (var (direction, name) in new[]
                     {
                         (NavigationMoveEvent.Direction.Left, "ask-save"), (NavigationMoveEvent.Direction.Left, "ask-save"),
                         (NavigationMoveEvent.Direction.Previous, "ask-yes"), (NavigationMoveEvent.Direction.Right, "ask-yes"),
                         (NavigationMoveEvent.Direction.Next, "ask-save"), (NavigationMoveEvent.Direction.Right, "ask-cancel")
                     })
            {
                using var move = NavigationMoveEvent.GetPooled(direction);
                move.target = (VisualElement)_home.panel.focusController.focusedElement;
                ((VisualElement)move.target).SendEvent(move);
                yield return null;
                Assert.AreEqual(name, ((VisualElement)_home.panel.focusController.focusedElement).name, $"{direction}");
            }
            play.Focus();
            yield return null;
            Assert.AreEqual(question.Q("ask-cancel"), _home.panel.focusController.focusedElement);

            SpaceJunkyardTests.Submit(question.Q<Button>("ask-cancel"));
            yield return SpaceJunkyardTests.AwaitChange(() => question.resolvedStyle.display == DisplayStyle.None);
            Assert.AreEqual(DisplayStyle.None, question.resolvedStyle.display);
            Assert.AreEqual(play, _home.panel.focusController.focusedElement);
            Assert.AreEqual(SceneNames.Launcher, SceneManager.GetActiveScene().name);
            Assert.IsEmpty(OwnNames(), "Cancel changes nothing");

            SpaceJunkyardTests.Submit(play);
            yield return new WaitForSecondsRealtime(Question.SettleSeconds);
            SpaceJunkyardTests.Submit(question.Q<Button>("ask-save"));
            yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
            Assert.AreEqual((StoredState.Ready, save.Game), (LoadOwn(1).State, LoadOwn(1).Save.Game));

            // Saved now, so there is nothing to ask.
            yield return OpenMenu();
            SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
            yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
            Assert.AreEqual(1, OwnNames().Length);

            string Words(string name)
            {
                return question.Q<TextElement>(name).text;
            }
        }

        [UnityTest]
        public IEnumerator WithoutAPlaceANewGameOnlyGoesOnIfThePlayerSaysSo()
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            Store(Take(Flying()), GameSaves.Version);
            for (var number = 1; number <= OwnSaves.Most; number++)
            {
                StoreOwn(number, Take(Flying()), GameSaves.Version);
            }
            var names = OwnNames();
            var bytes = names.Select(Read).ToArray();
            yield return OpenMenu();
            SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
            yield return new WaitForSecondsRealtime(Question.SettleSeconds);
            var question = _home.panel.visualTree.Q("ask");
            yield return SpaceJunkyardTests.AwaitChange(() => question.Q<Label>("ask-question").text == "Not saved");
            yield return null;
            StringAssert.StartsWith("All 10 places for your saves are taken.", question.Q<Label>("ask-note").text);
            Assert.AreEqual(DisplayStyle.None, question.Q("ask-save").resolvedStyle.display);
            Assert.AreEqual(SceneNames.Launcher, SceneManager.GetActiveScene().name);
            yield return new WaitForSecondsRealtime(Question.SettleSeconds);
            SpaceJunkyardTests.Submit(question.Q<Button>("ask-yes"));
            yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
            CollectionAssert.AreEqual(names, OwnNames());
            for (var i = 0; i < names.Length; i++)
            {
                CollectionAssert.AreEqual(bytes[i], Read(names[i]));
            }
        }

        [UnityTest]
        public IEnumerator AStoreThatCanBeReadAgainOffersItsGameBeforeANewOne()
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            Store(Take(Flying()), GameSaves.Version);
            _disk.Locked = true;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Locked"));
            yield return OpenMenu();
            Assert.AreEqual(("Couldn't be loaded", "New game", false),
                (_home.Q<Label>("continue-reason").text, _home.Q<Button>("play").text, _home.Q("continue").enabledSelf));
            _disk.Locked = false;
            SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
            var question = _home.panel.visualTree.Q("ask");
            yield return SpaceJunkyardTests.AwaitChange(() => question.resolvedStyle.display == DisplayStyle.Flex);
            Assert.AreEqual("Save first?", question.Q<Label>("ask-question").text);
            Assert.AreEqual(DisplayStyle.Flex, question.Q("ask-save").resolvedStyle.display);
            Assert.IsTrue(_home.Q("continue").enabledSelf, "It is there again");
            Assert.AreEqual(SceneNames.Launcher, SceneManager.GetActiveScene().name);
            yield return new WaitForSecondsRealtime(Question.SettleSeconds);
            _disk.Slow = true;
            SpaceJunkyardTests.Submit(question.Q<Button>("ask-save"));
            // The system may end a paused app without another word.
            GameObject.Find("Launcher").SendMessage("OnApplicationPause", true);
            CollectionAssert.AreEqual(new[] { "save-1" }, OwnNames(), "On the disk already");
            yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
        }

        [UnityTest]
        public IEnumerator AStoreThatNeverAnswersIsNotTakenForAnEmptyOne()
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            Store(Take(Flying()), GameSaves.Version);
            var bytes = Read(AutoSlot.Name);
            _disk.Locked = true;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Locked"));
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Locked"));
            yield return OpenMenu();
            SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
            var question = _home.panel.visualTree.Q("ask");
            yield return SpaceJunkyardTests.AwaitChange(() => question.resolvedStyle.display == DisplayStyle.Flex);
            yield return null;
            Assert.AreEqual(("Couldn't be loaded", "New game"), (question.Q<Label>("ask-question").text, question.Q<Button>("ask-yes").text));
            StringAssert.StartsWith("The save is kept.", question.Q<Label>("ask-note").text);
            Assert.AreEqual(DisplayStyle.None, question.Q("ask-save").resolvedStyle.display);
            Assert.AreEqual(SceneNames.Launcher, SceneManager.GetActiveScene().name);
            yield return new WaitForSecondsRealtime(Question.SettleSeconds);
            SpaceJunkyardTests.Submit(question.Q<Button>("ask-yes"));
            yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
            _disk.Locked = false;
            CheckStays(GameStore.Auto, bytes);
        }

        // The store holds back its answer. The menu is there all the same, and takes taps.
        [UnityTest]
        public IEnumerator TheMenuShowsWhatIsStillLoadingAndSettingsWork()
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            Store(Take(Flying()), GameSaves.Version);
            _disk.Slow = true;
            _disk.ReadGate.Reset();
            try
            {
                yield return OpenMenu();
                Assert.AreEqual((true, true), (Waits("continue"), Waits("play")));
                Assert.IsTrue(_home.Q("continue").ClassListContains(ButtonRole.Plain), "Not ready to go");
                Assert.AreEqual(DisplayStyle.None, _home.Q("continue-reason").resolvedStyle.display);
                SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
                yield return null;
                var menu = _home.panel.visualTree;
                SpaceJunkyardTests.Submit(_home.Q<Button>("settings"));
                yield return null;
                Assert.IsTrue(menu.Q("back").enabledInHierarchy, "A tap that waits does not lock the menu");
                SpaceJunkyardTests.Submit(menu.Q<Button>("back"));
                _disk.ReadGate.Set();
                yield return SpaceJunkyardTests.AwaitChange(() => !Waits("continue") && !Waits("play"));
                Assert.IsTrue(_home.Q("continue").ClassListContains(ButtonRole.Go));
                Assert.AreEqual(DisplayStyle.None, menu.Q("ask").resolvedStyle.display, "Settings took the tap back");
            }
            finally
            {
                _disk.ReadGate.Set();
            }
        }

        [UnityTest]
        public IEnumerator AFailedStartupStepSaysWhyAndLeavesSettingsUsable([Values] bool parts)
        {
            yield return new EnterPlayMode();
            var previous = Preferences.Store;
            Preferences.Store = new SessionPreferences();
            GameStore.Use(_disk = new StubbornBackend());
            Store(Take(Flying()), GameSaves.Version);
            LoadingSteps.Choose(parts ? LoadingStep.PartTables : LoadingStep.Ships, LoadingEffect.Fails);
            try
            {
                yield return OpenMenu();
                var button = parts ? "play" : "continue";
                yield return new WaitUntil(() => !_home.Q<Button>(button).enabledSelf && !Waits(button),
                    System.TimeSpan.FromSeconds(4), () => Assert.Fail("A failed step left its button waiting."));
                Assert.AreEqual("Couldn't be loaded", _home.Q<Label>(button + "-reason").text);
                Assert.AreEqual(!parts, _home.Q<Button>("play").enabledSelf);
                var menu = _home.panel.visualTree;
                SpaceJunkyardTests.Submit(_home.Q<Button>("settings"));
                Assert.AreEqual(DisplayStyle.Flex, menu.Q("sheet").style.display.value);
            }
            finally
            {
                Preferences.Store = previous;
            }
        }

        // Its answer comes only after the player was told that the save is kept, and then a new game must not write over it.
        [UnityTest]
        public IEnumerator AfterTenSecondsANewGameGoesOnAndTheSaveStays([Values] bool answersInTheQuestion)
        {
            yield return new EnterPlayMode();
            var folder = Path.GetFullPath(Path.Combine("Library", $"AbandonedRead-{System.Guid.NewGuid():N}"));
            var store = new FileBackend(folder);
            GameStore.Use(_disk = new StubbornBackend(store));
            var initial = new Saves(store).Open(GameSaves.Named(AutoSlot.Name)).SaveAsync(Take(Flying()));
            yield return SpaceJunkyardTests.AwaitChange(() => initial.IsCompleted);
            Assert.AreEqual(SaveStatus.Done, initial.Result.Status);
            var bytes = Read(AutoSlot.Name);
            _disk.Slow = true;
            _disk.ReadGate.Reset();
            try
            {
                yield return OpenMenu();
                yield return SpaceJunkyardTests.AwaitChange(() => _disk.Reading);
                var now = Time.realtimeSinceStartupAsDouble + 11;
                Object.FindAnyObjectByType<Launcher>().Clock = () => now;
                yield return SpaceJunkyardTests.AwaitChange(() => !Waits("play"));
                Assert.IsTrue(Waits("continue"), "It may still come");
                SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
                var question = _home.panel.visualTree.Q("ask");
                yield return SpaceJunkyardTests.AwaitChange(() => question.resolvedStyle.display == DisplayStyle.Flex);
                StringAssert.StartsWith("The save is kept.", question.Q<Label>("ask-note").text);
                if (answersInTheQuestion)
                {
                    _disk.ReadGate.Set();
                    yield return SpaceJunkyardTests.AwaitChange(() => !Waits("continue"));
                }
                now += 1;
                SpaceJunkyardTests.Submit(question.Q<Button>("ask-yes"));
                yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
                if (!answersInTheQuestion)
                {
                    Assert.IsTrue(GameStore.ReadingAuto);
                    var yard = GameObject.Find("Shipyard");
                    yard.SendMessage("OnApplicationPause", true);
                    var next = Flying();
                    next.World.GetOrCreateSystemManaged<AutoSaveSystem>().SaveNow();
                    Assert.IsTrue(GameStore.ReadingAuto, "Neither path joins the real read.");
                    Assert.IsFalse(_disk.ReadTimedOut, "The read was still gated when pause and the flight save returned.");
                }
                _disk.ReadGate.Set();
                yield return SpaceJunkyardTests.AwaitChange(() => !GameStore.ReadingAuto);
                Assert.IsFalse(GameStore.Auto.IsFree, "The late answer counts for nobody");
                _disk.Slow = false;
                CollectionAssert.AreEqual(bytes, Read(AutoSlot.Name));
            }
            finally
            {
                _disk.ReadGate.Set();
                if (!GameStore.ReadingAuto && Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [UnityTest]
        public IEnumerator ReenablingTheLauncherLeavesOnlyTheCurrentSearch()
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            Store(Take(Flying()), GameSaves.Version);
            _disk.Slow = true;
            _disk.ReadGate.Reset();
            try
            {
                yield return OpenMenu();
                Assert.IsTrue(GameStore.ReadingAuto);
                var launcher = Object.FindAnyObjectByType<Launcher>();
                launcher.enabled = false;
                launcher.enabled = true;
                Assert.IsTrue(Waits("continue"));
                _disk.ReadGate.Set();
                yield return SpaceJunkyardTests.AwaitChange(() => !Waits("continue") && !Waits("play"));
                Assert.IsTrue(_home.Q("continue").enabledSelf);
                Assert.IsFalse(GameStore.ReadingAuto);
            }
            finally
            {
                _disk.ReadGate.Set();
            }
        }

        [UnityTest]
        public IEnumerator ContinuedFlightSavesAndPausesWhileOnlyAnOwnSaveReadIsGated()
        {
            yield return new EnterPlayMode();
            GameStore.Use(_disk = new StubbornBackend());
            var old = Take(Flying());
            StoreOwn(1, old, GameSaves.Version);
            Store(old, GameSaves.Version);
            _disk.HoldOwnReads = true;
            _disk.ReadGate.Reset();
            try
            {
                yield return OpenMenu();
                yield return SpaceJunkyardTests.AwaitChange(() => _disk.Reading && !Waits("continue"));
                Assert.IsFalse(GameStore.ReadingAuto);
                Assert.IsTrue(GameStore.ReadingOwn);
                SpaceJunkyardTests.Submit(_home.Q<Button>("continue"));
                yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.SampleScene);
                var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                var manager = world.EntityManager;
                yield return SpaceJunkyardTests.AwaitChange(() => GameWorld.Has<Ledger>(manager) &&
                    GameWorld.Get<Ledger>(manager).Game == old.Game);
                var now = Time.realtimeSinceStartupAsDouble;
                var save = world.GetExistingSystemManaged<AutoSaveSystem>();
                save.Clock = () => now;
                var cash = old.Cash + 100;
                GameWorld.Set(manager, new GameResources { Cash = cash });
                now += SaveRhythm.Soon + 1;
                yield return SpaceJunkyardTests.AwaitChange(() => Load(new AutoSlot(_disk)).Save.Cash == cash);
                var elapsed = GameWorld.Get<GameDynamics>(manager).ElapsedTime;
                yield return SpaceJunkyardTests.AwaitChange(() => GameWorld.Get<GameDynamics>(manager).ElapsedTime > elapsed);
                GameWorld.Set(manager, new GameResources { Cash = cash + 100 });
                Object.FindAnyObjectByType<SalvageHud>().SendMessage("OnApplicationPause", true);
                Assert.IsTrue(GameStore.ReadingOwn, "Pause does not join the own-save read.");
                Assert.IsFalse(_disk.ReadTimedOut);
                Assert.AreEqual(cash + 100, Load(new AutoSlot(_disk)).Save.Cash);
                _disk.ReadGate.Set();
                yield return SpaceJunkyardTests.AwaitChange(() => !GameStore.ReadingOwn);
            }
            finally
            {
                _disk.ReadGate.Set();
            }
        }

        [UnityTest]
        public IEnumerator AnUnansweredReadOnFreshInstallWarnsUntilItCanSave()
        {
            yield return new EnterPlayMode();
            GameStore.UseFresh();
            GameStore.Use(_disk = new StubbornBackend { Slow = true });
            _disk.ReadGate.Reset();
            try
            {
                var scene = SceneManager.LoadSceneAsync(SceneNames.Launcher);
                yield return SpaceJunkyardTests.AwaitChange(() => scene.isDone);
                yield return AwaitMenu();
                yield return SpaceJunkyardTests.AwaitChange(() => _disk.Reading && !Waits("play"));
                Assert.IsFalse(_home.ClassListContains("offered"));
                SpaceJunkyardTests.Submit(_home.Q<Button>("play"));
                yield return SpaceJunkyardTests.AwaitChange(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
                var flight = Flying();
                var save = flight.World.GetOrCreateSystemManaged<AutoSaveSystem>();
                var now = SaveRhythm.Soon;
                save.Clock = () => now;
                save.Update();
                now += SaveRhythm.Soon;
                save.Update();
                save.Update();
                Assert.IsTrue(save.Failing, "Flight shows its normal save warning after two refusals.");
                save.SaveNow();
                Assert.IsTrue(GameStore.ReadingAuto, "Pause must not wait for the missing answer.");
                Assert.IsFalse(_disk.ReadTimedOut);
                Assert.AreEqual(0, _disk.Written);

                _disk.ReadGate.Set();
                yield return SpaceJunkyardTests.AwaitChange(() => !GameStore.ReadingAuto);
                _disk.Slow = false;
                save.SaveNow();
                yield return SpaceJunkyardTests.AwaitChange(() => save.Problem == null);
                save.Update();
                Assert.IsFalse(save.Failing);
                Assert.AreEqual(Take(flight).Game, Load(new AutoSlot(_disk)).Save.Game);
            }
            finally
            {
                _disk.ReadGate.Set();
                GameStore.EndFresh();
            }
        }

        // The menu of a new player shows no Continue in its first picture, so this has to know the files of the store.
        [Test]
        public void OnlyAStoredGameMakesTheMenuExpectOne()
        {
            var folder = Path.Combine(Path.GetTempPath(), $"SpaceJunkyard-{System.Guid.NewGuid():N}");
            try
            {
                Assert.IsFalse(GameStore.MayHold(folder), "A fresh install");
                var saves = new Saves(new FileBackend(folder));
                Assert.AreEqual(SaveStatus.Done, Done(saves.ListAsync("")).Status);
                Assert.IsFalse(GameStore.MayHold(folder), "Looked at, but empty");
                foreach (var (name, expected) in new[] { ("save-1", false), (AutoSlot.Name, true) })
                {
                    var saving = saves.Open(GameSaves.Named(name)).SaveAsync(Take(Flying()));
                    Assert.IsTrue(saving.Wait(10000));
                    Assert.AreEqual(SaveStatus.Done, saving.Result.Status);
                    Assert.AreEqual(expected, GameStore.MayHold(folder), name);
                }
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        private bool Waits(string button)
        {
            return _home.Q<Button>(button).Q<WaitingDots>().Waiting;
        }

        private IEnumerator OpenMenu()
        {
            // Waited for by hand: an operation yielded from a nested routine isn't.
            var load = SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return SpaceJunkyardTests.AwaitChange(() => load.isDone);
            yield return AwaitMenu();
            yield return SpaceJunkyardTests.AwaitChange(() => _home.ClassListContains("offered"));
        }

        private static OwnSaveResult Save(OwnSaves own, GameSave save)
        {
            return Done(own.SaveAsync(save, ShipBlueprintTests.Catalog()));
        }

        private static bool Holds(OwnSaves own, GameSave save)
        {
            return Done(own.HoldsAsync(save, ShipBlueprintTests.Catalog()));
        }

        private StoredGame LoadOwn(int number)
        {
            return StoredGame.Read(Done(new Saves(_disk).Open(GameSaves.Named($"save-{number}")).LoadAsync()), ShipBlueprintTests.Catalog());
        }

        private void StoreOwn(int number, GameSave save, int version)
        {
            var document = new Saves(_disk).Open(new SaveType<GameSave>($"save-{number}", version));
            Assert.AreEqual(SaveStatus.Done, Done(document.SaveAsync(save)).Status);
        }

        private string[] OwnNames()
        {
            return Done(_disk.ListAsync(OwnSaves.Prefix)).Names.ToArray();
        }
    }
}
