using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The game cannot save itself, and the player hears of it once.
    public partial class ShipyardTests
    {
        private const string CannotSave = "Can't save. Is the storage full?";

        private static AutoSaveSystem Saving =>
            Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<AutoSaveSystem>();

        [UnityTest]
        public IEnumerator TheFlightSaysOnceThatItCannotSave()
        {
            yield return new EnterPlayMode();
            var disk = new GameAutoSaveTests.StubbornBackend();
            GameStore.Use(disk);
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            var panel = _flight.Q("message-panel");
            var badge = _flight.Q("message-state");
            HoldBattery(ship);
            yield return FailOnce(disk);
            yield return null;
            Assert.AreEqual((1, false, ""), (disk.Refused, Saving.Failing, Said()), "Once may be chance");
            yield return Within(15, () => Said() == CannotSave);
            Assert.AreEqual(2, disk.Refused);
            Assert.IsTrue(Says(badge, "warning"));
            Assert.AreEqual("1", MessageCount);

            // The words leave, and their sign stays.
            yield return Arrive();
            CheckSeen(Lines()[0], "It cannot save");
            Release();
            PassLines(20);
            Assert.AreEqual(("", "1"), (Said(), MessageCount));
            yield return Within(20, () => disk.Refused >= 4);
            yield return null;
            Assert.AreEqual("", Said(), "Not at every try");
            Assert.IsTrue(Shown(panel) && Says(badge, "warning"));
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual(CannotSave, Said());

            // It is over with the first save that works, and the next time is news again.
            disk.Full = false;
            yield return Within(15, () => !Saving.Failing);
            Assert.AreEqual("", Said());
            yield return Within(5, () => !Shown(panel));
            yield return FailOnce(disk);
            Assert.AreEqual("", Said());
            yield return Within(15, () => Said() == CannotSave);

            // It is about the game, so another ship in view changes nothing.
            yield return Arrive();
            Release();
            PassLines(20);
            var other = AddShip(ship);
            HoldBattery(other);
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return Within(5, () => _flight.Q<Label>("ship-name").text == "");
            yield return null;
            Assert.AreEqual(("", "1"), (Said(), MessageCount), "Said again");

            // A game with a cheat in it is not saved on purpose.
            var ledger = GameWorld.Get<Ledger>(World);
            ledger.Cheated = true;
            GameWorld.Set(World, ledger);
            yield return Within(5, () => !Shown(panel));
            Assert.AreEqual("", Said());
        }

        [UnityTest]
        public IEnumerator UnderTheYardNothingIsSaidOfSaving()
        {
            yield return new EnterPlayMode();
            var disk = new GameAutoSaveTests.StubbornBackend();
            GameStore.Use(disk);
            yield return LaunchMochi();
            yield return Sell(Ship(World), 5);
            foreach (var mended in new[] { true, false })
            {
                yield return Within(30, () => _flight.Q("refit").enabledSelf);
                yield return FailOnce(disk);
                yield return OpenBay();
                yield return Within(15, () => Saving.Failing);
                yield return null;
                StringAssert.DoesNotContain(CannotSave, Said());
                if (mended)
                {
                    disk.Full = false;
                    yield return Within(15, () => !Saving.Failing);
                }
                Press("cancel");
                yield return LeaveBay();
                yield return LayoutSettles();
                Assert.AreEqual(!mended, Said().Contains(CannotSave), mended ? "It was over before anyone could see it" : "It still lasts");
            }
        }

        // The smallest phone at the largest size, beside everything the flight can show.
        [UnityTest]
        public IEnumerator ThatItCannotSaveFitsInEveryLanguage()
        {
            yield return new EnterPlayMode();
            GameStore.Use(new GameAutoSaveTests.StubbornBackend { Full = true });
            yield return LaunchMochi();
            _root = _flight;
            HoldBattery(Ship(World));
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var tracker = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<Tools.Camera.CameraTrackerSystem>();
            var camera = Camera.main;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var checks = 0;
            try
            {
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, camera, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Fold(resources, "orbit-toggle", PanelSize.Open);
                yield return OpenTime();
                yield return Within(20, () => Saving.Failing);
                if (Said() == "")
                {
                    SpaceJunkyardTests.Submit(MessageIcon);
                }
                yield return Arrive();
                yield return CheckSlimFlight(null, resources, camera, tracker, () =>
                {
                    checks++;
                    Assert.AreEqual(RoleText.Bare(text.Get("hud.cannotSave")), Said());
                });
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                camera.targetTexture = null;
                LeavePhone(saved);
            }
            Assert.AreEqual(text.Set.All.Count, checks);
        }

        // The most there can be to say at once, on the smallest phone at the largest size, in the language with the longest words.
        [UnityTest]
        public IEnumerator FourMessagesAndTheShipMakeRoomForEachOther()
        {
            yield return new EnterPlayMode();
            var disk = new GameAutoSaveTests.StubbornBackend();
            GameStore.Use(disk);
            yield return LaunchMochi();
            _root = _flight;
            var entity = Ship(World);
            HoldBattery(entity);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var ship = _root.Q("selection-panel");
            var rows = _root.Q<ScrollView>("messages");
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Fold(resources, "ship-toggle", PanelSize.Open);
                // A phone has no x, so the words have its room.
                _flight.Query<PopUp>().ForEach(message => message.Closable = false);
                yield return FailOnce(disk);
                yield return Within(15, () => Said() == CannotSave);
                yield return Arrive();
                Assert.AreEqual(PanelSize.Open, SizeOf(ship), "One line always has room");
                SetSale(entity);
                yield return Within(5, () => Lines().Count == 2);
                yield return Arrive();
                // The ship's panel has given way, so it no longer says these two itself.
                yield return SetCharge(entity, 0);
                yield return Within(5, () => Lines().Count == 3);
                yield return Arrive();
                SetPhase(entity, CollectionPhase.NoFuelRoute);
                yield return Within(5, () => Lines().Count == 4);
                yield return Arrive();
                Assert.AreEqual($"{Sold} | {Flat} | {CannotSave} | {Stuck}", Said());
                Assert.AreEqual("4", MessageCount);

                var (longest, most) = (text.Source, 0f);
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    yield return LayoutSettles();
                    var width = Lines()[2].Q<Label>(className: "words").layout.width;
                    (longest, most) = width > most ? (language, width) : (longest, most);
                }
                text.Use(longest);
                yield return Arrive();
                var where = $"four lines, {longest.Code}";
                Assert.AreEqual(4, Lines().Count, where);
                Assert.AreEqual(PanelSize.Line, SizeOf(ship), $"{where}: the ship gives way");
                Assert.IsTrue(Shown(_root.Q("collect")) && Shown(_root.Q("sell")), where);
                CheckLeftColumn(resources, rows, ship, where);
                yield return CheckScroll(rows, where);

                // The player wants the ship. One line stays, and the others scroll.
                SpaceJunkyardTests.Submit(_root.Q<Button>("ship-toggle"));
                yield return Arrive();
                where += " beside the open ship";
                Assert.AreEqual(PanelSize.Open, SizeOf(ship), where);
                Assert.AreEqual(52, rows.layout.height, 0.6f, where);
                CheckLeftColumn(resources, rows, ship, where);
                yield return CheckScroll(rows, where);
                Assert.IsTrue(Lines().Take(3).All(line => !line.worldBound.Overlaps(ship.worldBound)), where);
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // The worst is in sight, and the others are a swipe away.
        private IEnumerator CheckScroll(ScrollView rows, string where)
        {
            Assert.IsTrue(Inside(rows.worldBound, Lines()[3].worldBound), $"{where}: the worst");
            Assert.IsFalse(Shown(rows.verticalScroller), $"{where}: a scroll bar");
            var bottom = rows.scrollOffset;
            rows.scrollOffset = Vector2.zero;
            yield return LayoutSettles();
            Assert.IsTrue(Inside(rows.worldBound, Lines()[0].worldBound), $"{where}: the least");
            rows.scrollOffset = bottom;
            yield return LayoutSettles();
        }

        // A place without a line would be a hole in the list.
        [UnityTest]
        public IEnumerator ALineThatIsRefusedOnlyCountsUntilItIsAskedFor()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return CloseShip();
            var ship = Ship(World);
            HoldBattery(ship);
            // The receipt, the battery, the saving and the order, from the top.
            var line = _flight.Q("messages").Query<PopUp>().ToList()[1];
            line.Show(MessageLevel.Warning, "Busy", true);
            yield return SetCharge(ship, 0);
            yield return Within(5, () => MessageCount == "1");
            Assert.AreEqual("Busy", Said());
            Assert.IsFalse(line.parent.ClassListContains("taken"), "A place for nothing");
            line.Leave(MessageEnd.Solved);
            yield return LayoutSettles();
            Assert.AreEqual(("", "1"), (Said(), MessageCount));
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual(Flat, Said());
            Assert.IsTrue(line.parent.ClassListContains("taken"));
        }

        // The next try comes by itself, a few seconds later.
        private static IEnumerator FailOnce(GameAutoSaveTests.StubbornBackend disk)
        {
            disk.Full = true;
            yield return Within(10, () =>
            {
                if (Saving.Problem == null)
                {
                    Saving.SaveNow();
                }
                return Saving.Problem != null;
            });
        }
    }
}
