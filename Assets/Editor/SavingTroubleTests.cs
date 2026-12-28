using System.Collections;
using System.Collections.Generic;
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
        private const string CannotSave = "Can't save. Storage full?";

        private static AutoSaveSystem Saving =>
            Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<AutoSaveSystem>();

        // How far the clock of the saves is ahead of the real one.
        private static double _ahead;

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
            yield return NextTry(() => Said() == CannotSave);
            Assert.AreEqual(2, disk.Refused);
            Assert.IsTrue(Says(badge, "error"));
            Assert.AreEqual("1", MessageCount);

            // The words leave, and their sign stays.
            yield return Arrive();
            CheckSeen(Lines()[0], "It cannot save");
            Release();
            PassLines(20);
            Assert.AreEqual(("", "1"), (Said(), MessageCount));
            yield return NextTry(() => disk.Refused == 3);
            yield return NextTry(() => disk.Refused == 4);
            yield return null;
            Assert.AreEqual("", Said(), "Not at every try");
            Assert.IsTrue(Shown(panel) && Says(badge, "error"));
            SpaceJunkyardTests.Submit(MessageIcon);
            Assert.AreEqual(CannotSave, Said());

            // It is over with the first save that works, and the next time is news again.
            disk.Full = false;
            yield return NextTry(() => !Saving.Failing);
            Assert.AreEqual("", Said());
            yield return Within(5, () => !Shown(panel));
            yield return FailOnce(disk);
            Assert.AreEqual("", Said());
            yield return NextTry(() => Said() == CannotSave);

            // It is about the game, so another ship in view changes nothing.
            yield return Arrive();
            Release();
            PassLines(20);
            var other = AddShip(ship);
            HoldBattery(other);
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return Within(5, () => _flight.Q<Label>("ship-name").text == "");
            // On its way out, the sign would keep its number.
            yield return Holds(() => Said() == "" && panel.ClassListContains("here"), "Another ship changes nothing");
            Assert.AreEqual("1", MessageCount);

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
            // Right behind the flight's own, before any news about the ship.
            string atOnce = null;
            Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>().YardClosed += () => atOnce = Said();
            foreach (var mended in new[] { true, false })
            {
                yield return Within(30, () => _flight.Q("refit").enabledSelf);
                yield return FailOnce(disk);
                yield return OpenBay();
                yield return NextTry(() => Saving.Failing);
                yield return null;
                StringAssert.DoesNotContain(CannotSave, Said());
                if (mended)
                {
                    disk.Full = false;
                    yield return NextTry(() => !Saving.Failing);
                }
                Press("cancel");
                yield return LeaveBay();
                Assert.AreEqual(!mended, atOnce.Contains(CannotSave), mended ? "Over before the flight came back" : "Said as the flight comes back");
                yield return LayoutSettles();
                Assert.AreEqual(!mended, Said().Contains(CannotSave), mended ? "It was over before anyone could see it" : "It still lasts");
            }
        }

        // The smallest phone at the largest size, beside everything the flight can show.
        [UnityTest]
        public IEnumerator ThatItCannotSaveFitsInEveryLanguage()
        {
            yield return new EnterPlayMode();
            var disk = new GameAutoSaveTests.StubbornBackend();
            GameStore.Use(disk);
            yield return LaunchMochi();
            _root = _flight;
            HoldBattery(Ship(World));
            yield return FailOnce(disk);
            yield return NextTry(() => Saving.Failing);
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
                yield return NextTry(() => Said() == CannotSave);
                yield return Arrive();
                Assert.AreEqual(PanelSize.Open, SizeOf(ship), "One line always has room");
                SetSale(entity);
                yield return Within(5, () => Lines().Count == 2);
                yield return Arrive();
                Assert.IsFalse(FlightToast().YieldReceipt(), "Without the receipt there is no more room than with it");
                // The ship's panel has given way, so it no longer says these two itself.
                yield return SetCharge(entity, 0);
                yield return Within(5, () => Lines().Count == 3);
                yield return Arrive();
                SetPhase(entity, CollectionPhase.NoFuelRoute);
                yield return Within(5, () => Lines().Count == 4);
                yield return Arrive();
                Assert.AreEqual($"{Sold} | {Flat} | {CannotSave} | {Stuck}", Said());
                Assert.AreEqual("4", MessageCount);

                // The list follows a new line to its last pixel. The line opens slowly here, so that each of the last pixels has
                // frames of its own: at full speed it is chance whether a list that stops too early misses them.
                var place = Lines()[3].parent;
                SetPhase(entity, CollectionPhase.Idle);
                yield return Within(5, () => Lines().Count == 3 && place.layout.height < 0.5f);
                var opened = false;
                // The end of its closing may still come, and does not count.
                EventCallback<TransitionEndEvent> open = evt => opened |= evt.target == place && place.layout.height > 51;
                place.RegisterCallback(open);
                place.style.transitionDuration = new List<TimeValue> { new(2) };
                SetPhase(entity, CollectionPhase.NoFuelRoute);
                yield return Within(10, () => opened);
                yield return Arrive();
                place.UnregisterCallback(open);
                place.style.transitionDuration = StyleKeyword.Null;
                Assert.AreEqual(4, Lines().Count);
                Assert.AreEqual(rows.worldBound.yMax, Lines()[3].worldBound.yMax, 0.01f, "The end of the newest line");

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
                // A receipt may have two lines.
                Assert.AreEqual(Lines().Max(line => line.parent.layout.height), rows.layout.height, 0.6f, where);
                CheckLeftColumn(resources, rows, ship, where);
                yield return CheckScroll(rows, where);
                Assert.IsTrue(Lines().Take(3).All(line => !line.worldBound.Overlaps(ship.worldBound)), where);

                var order = World.GetComponentData<Collector>(entity);
                order.LastSale = new CargoSale { Number = 2, Cells = 7, Paid = 80 };
                World.SetComponentData(entity, order);
                yield return Within(5, () => Lines()[0].Q<RoleText>(className: "value").Words == "+$80");
                yield return Arrive();
                Assert.AreEqual(4, Lines().Count, where);
                Assert.IsTrue(Inside(rows.worldBound, Lines()[3].worldBound), "A receipt covers what still lasts");

                // One whose place has to open first.
                var above = Lines()[0].parent;
                Lines()[0].Leave(MessageEnd.SentAway);
                yield return Within(5, () => Lines().Count == 3 && above.layout.height < 0.5f);
                order = World.GetComponentData<Collector>(entity);
                order.LastSale = new CargoSale { Number = 3, Cells = 7, Paid = 90 };
                World.SetComponentData(entity, order);
                yield return Within(5, () => Lines().Count == 4 && above.layout.height > 51);
                yield return Arrive();
                Assert.IsTrue(Inside(rows.worldBound, Lines()[3].worldBound), "A receipt that opens pushes away what still lasts");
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

        // The app loses the focus while a save is under way, and again once there is room. Then a flight ends before its last save
        // has an answer, which comes only in the next one.
        [UnityTest]
        public IEnumerator AnswersOfOneMomentCountOnceAndOnlyInTheirFlight()
        {
            yield return new EnterPlayMode();
            var disk = new GameAutoSaveTests.StubbornBackend { Slow = true, Full = true };
            GameStore.Use(disk);
            yield return LaunchMochi();
            HoldBattery(Ship(World));
            // The answers come a frame later, so the second save does not know of the first one.
            yield return Within(15, () =>
            {
                Saving.SaveNow();
                if (disk.Refused == 1)
                {
                    Clock(World).ValueRW.Tick(0.02f);
                    Saving.SaveNow();
                }
                return disk.Refused > 0;
            });
            Assert.AreEqual(2, disk.Refused);
            yield return Within(5, () => Saving.Problem != null);
            for (var i = 0; i < 3; i++)
            {
                yield return null;
            }
            Assert.IsFalse(Saving.Failing, "One moment is one failure");

            // The app may end now, so this does not wait for the next try.
            disk.Full = false;
            Saving.SaveNow();
            Assert.AreEqual(1, disk.Written, "There is room again");
            yield return Within(5, () => Saving.Problem == null);

            disk.Full = true;
            disk.Gate.Reset();
            Saving.Clock = () => Time.realtimeSinceStartupAsDouble + SaveRhythm.Usual;
            yield return Within(5, () => disk.Writing);
            Saving.Enabled = false;
            Saving.Update();
            Saving.Enabled = true;
            Saving.Update();
            disk.Gate.Set();
            yield return Within(5, () => !GameStore.Auto.IsFree);
            Assert.IsNull(Saving.Problem, "Of the flight before");
        }

        // The next try comes by itself, a few seconds later. Nobody waits for these here.
        private static IEnumerator NextTry(System.Func<bool> done)
        {
            _ahead += SaveRhythm.Soon;
            yield return Within(5, done);
        }

        private static IEnumerator FailOnce(GameAutoSaveTests.StubbornBackend disk)
        {
            Saving.Clock = () => Time.realtimeSinceStartupAsDouble + _ahead;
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
