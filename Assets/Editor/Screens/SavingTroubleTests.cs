using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Tests.SavedGames;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The game cannot save itself, and the player hears of it once.
    public partial class ShipyardTests
    {
        private const string CannotSave = "Can't save. Storage full?";

        // Seconds for a line to open, so that a list which stops too early is seen to. Longer than the 60 frames for which Unity
        // itself goes on scrolling to a line.
        private const float Slowly = 1.5f;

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
            Assert.IsFalse(_flight.Q<PopUp>("screen-toast").Shown, "Said twice");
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
                yield return Arrive();
                yield return Fold(resources, "orbit-toggle", PanelSize.Open);
                yield return OpenTime();
                Assert.AreEqual(CannotSave, Said(), "There without a tap");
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

        // The player has folded the messages. Losing progress is worth more than a badge, so it comes up once in words, and the
        // list stays folded.
        [UnityTest]
        public IEnumerator FoldedItSaysOnceInWordsThatItCannotSave()
        {
            yield return new EnterPlayMode();
            var disk = new GameAutoSaveTests.StubbornBackend();
            GameStore.Use(disk);
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var panel = _flight.Q("message-panel");
            var toast = _flight.Q<PopUp>("screen-toast");
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return CloseShip();
                yield return SetCharge(ship, 0, working: true);
                yield return Within(5, () => Said() == Flat);
                SpaceJunkyardTests.Submit(MessageIcon);
                yield return SetCharge(ship, 0.9);
                yield return Within(5, () => !Shown(panel));

                yield return FailOnce(disk);
                yield return NextTry(() => toast.Shown);
                Assert.AreEqual(CannotSave, toast.Q<RoleText>(className: "words").Words);
                yield return Within(5, () => Shown(panel));
                Assert.AreEqual(("", "1", PanelSize.Icon), (Said(), MessageCount, SizeOf(panel)), "The list stays folded");
                Assert.IsTrue(Says(_flight.Q("message-state"), "error"), "Its sign stays");
                toast.Leave(MessageEnd.SentAway, true);
                var refused = disk.Refused;
                yield return NextTry(() => disk.Refused > refused);
                yield return Holds(() => !toast.Shown, "Not at every try");

                // The next time is news again.
                disk.Full = false;
                yield return NextTry(() => !Saving.Failing);
                yield return FailOnce(disk);
                yield return NextTry(() => toast.Shown);

                var panels = new[] { resources.Q("resources-panel"), _flight.Q("simulation-panel"), _flight.Q("orbit-panel"),
                    _flight.Q("selection-panel"), panel, _flight.Q("fleet-panel") };
                foreach (var language in text.Set.All)
                {
                    FlightToast().Hide();
                    text.Use(language);
                    yield return LayoutSettles();
                    var words = text.Get("hud.cannotSave");
                    Assert.IsTrue(FlightToast().Say(MessageLevel.Error, words), $"{language.Code}: no room");
                    yield return LayoutSettles();
                    var line = toast.Q<RoleText>(className: "words");
                    Assert.AreEqual((true, RoleText.Bare(words)), (toast.Shown, line.Words), language.Code);
                    Assert.IsTrue(Inside(toast.worldBound, line.worldBound), $"{language.Code}: the words leave the toast");
                    Assert.IsTrue(Inside(_root.panel.visualTree.worldBound, toast.worldBound), $"{language.Code}: off the screen");
                    foreach (var other in panels.Where(ReasonLink.Visible))
                    {
                        Assert.IsFalse(toast.worldBound.Overlaps(other.worldBound), $"{language.Code}: on {other.name}");
                    }
                }

                SpaceJunkyardTests.Submit(MessageIcon);
                Assert.AreEqual(1, Lines().Count, "A tap shows the line");
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // Folded, on the smallest phone. An answer to a tap comes first, and "Can't save" comes again until somebody has read it.
        [UnityTest]
        public IEnumerator AnAnswerComesBeforeThatItCannotSave()
        {
            yield return new EnterPlayMode();
            var disk = new GameAutoSaveTests.StubbornBackend();
            GameStore.Use(disk);
            yield return LaunchMochi();
            var ship = Ship(World);
            HoldBattery(ship);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var reduced = UiMotion.Reduced;
            const string answer = "The battery recharges in sunlight";
            try
            {
                // Without the beat of a sign close by, every tap has an answer in words.
                UiMotion.Reduced = true;
                yield return FoldMessagesOnAPhone(commands, ship);
                var toast = _flight.Q<PopUp>("screen-toast");
                var collect = _flight.Q<Button>("collect");
                var came = 0;
                toast.Comes += () => came++;
                bool Shows(string words) => toast.Shown && toast.Q<RoleText>(className: "words").Words == words;

                // The clock takes all of the room above.
                var clock = _flight.Q("simulation-panel");
                var width = _flight.Q<SafeArea>().layout.width;
                clock.style.maxWidth = clock.style.width = width;
                clock.style.minHeight = 130;
                yield return Within(5, () => clock.layout.width > width - 1 && clock.layout.height > 129);
                yield return FailOnce(disk);
                yield return NextTry(() => Saving.Failing);
                yield return Holds(() => !toast.Shown, "There is no room");
                yield return SetCharge(ship, 0);
                yield return Within(5, () => !collect.enabledSelf);
                TapRefusal(collect);
                Assert.IsFalse(toast.Shown);
                clock.style.maxWidth = clock.style.width = clock.style.minHeight = StyleKeyword.Null;
                yield return Within(5, () => toast.Shown);
                Assert.IsTrue(Shows(answer), "It silences the answer");
                toast.Leave(MessageEnd.SentAway, true);
                yield return Within(5, () => Shows(CannotSave));

                // It has its time, and the tries that go on do not add to it.
                var left = toast.SecondsLeft;
                yield return Holds(() => Shows(CannotSave), "Its own time");
                Assert.Less(toast.SecondsLeft, left, "It never leaves");
                TapRefusal(collect);
                Assert.IsTrue(Shows(answer), "An answer takes its place");
                toast.Kept = true;
                yield return Holds(() => Shows(answer), "And keeps it");
                toast.Leave(MessageEnd.SentAway, true);
                yield return Within(5, () => Shows(CannotSave));

                // Another ship takes it away unread.
                toast.Kept = true;
                yield return SetCharge(ship, 0.9);
                var other = AddShip(ship);
                HoldBattery(other);
                var before = came;
                using var selection = World.CreateEntityQuery(typeof(ShipSelection));
                selection.SetSingleton(new ShipSelection { Ship = other });
                yield return Within(5, () => came > before && Shows(CannotSave));

                // Now somebody reads it to its end.
                for (var i = 0; i < 80 && toast.Shown; i++)
                {
                    toast.Pass(0.25);
                }
                Assert.IsFalse(toast.Shown);
                var refused = disk.Refused;
                yield return NextTry(() => disk.Refused > refused);
                yield return Holds(() => !toast.Shown, "It was read");

                // Once saving works again it leaves, but an answer in its place stays.
                yield return FailAgain(disk);
                yield return Within(5, () => Shows(CannotSave));
                yield return SetCharge(other, 0);
                yield return Within(5, () => !collect.enabledSelf);
                TapRefusal(collect);
                Assert.IsTrue(Shows(answer));
                toast.Kept = true;
                disk.Full = false;
                yield return NextTry(() => !Saving.Failing);
                yield return Holds(() => Shows(answer), "The answer has nothing to do with saving");
                toast.Leave(MessageEnd.SentAway, true);
                yield return SetCharge(other, 0.9);
                yield return FailAgain(disk);
                yield return Within(5, () => Shows(CannotSave));
                toast.Kept = true;
                disk.Full = false;
                yield return NextTry(() => !Saving.Failing);
                yield return Within(2, () => !toast.Shown);

                // So it does once the list says the same.
                yield return FailAgain(disk);
                yield return Within(5, () => Shows(CannotSave));
                toast.Kept = true;
                SpaceJunkyardTests.Submit(MessageIcon);
                yield return Within(2, () => !toast.Shown);
                Assert.AreEqual(CannotSave, Said());
            }
            finally
            {
                UiMotion.Reduced = reduced;
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator AfterTheYardItSaysAgainThatItCannotSave()
        {
            yield return new EnterPlayMode();
            var disk = new GameAutoSaveTests.StubbornBackend();
            GameStore.Use(disk);
            yield return LaunchMochi();
            var ship = Ship(World);
            yield return Sell(ship, 5);
            HoldBattery(ship);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var view = Camera.main;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                yield return FoldMessagesOnAPhone(commands, ship);
                var toast = _flight.Q<PopUp>("screen-toast");
                yield return FailOnce(disk);
                yield return NextTry(() => toast.Shown);
                toast.Kept = true;
                yield return OpenBay();
                Assert.IsFalse(toast.Shown, "Not under the yard");
                yield return Fold(null, "design-toggle", PanelSize.Open);
                Press("cancel");
                yield return LeaveBay();
                yield return Within(5, () => toast.Shown);
                Assert.AreEqual(CannotSave, toast.Q<RoleText>(className: "words").Words);
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                view.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // The player folds the list on the smallest phone at the largest size. That takes a line to tap away.
        private IEnumerator FoldMessagesOnAPhone(UIDocument commands, Entity ship)
        {
            _root = _flight;
            UiSize.Choose(130);
            yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
            yield return CloseShip();
            yield return SetCharge(ship, 0, working: true);
            yield return Within(5, () => Said().Contains(Flat));
            SpaceJunkyardTests.Submit(MessageIcon);
            yield return SetCharge(ship, 0.9, working: false);
            // With its orders, and nothing about its state.
            yield return Fold(null, "ship-toggle", PanelSize.Line);
            Assert.AreEqual(("", PanelSize.Icon), (Said(), SizeOf(_flight.Q("message-panel"))), "Folded");
        }

        // Another outage, after a save that works.
        private static IEnumerator FailAgain(GameAutoSaveTests.StubbornBackend disk)
        {
            yield return Mend(disk);
            yield return FailOnce(disk);
            yield return NextTry(() => Saving.Failing);
        }

        private static IEnumerator Mend(GameAutoSaveTests.StubbornBackend disk)
        {
            disk.Full = false;
            yield return NextTry(() => !Saving.Failing && Saving.Problem == null);
        }

        // The most there can be to say at once, in the language with the longest words. Alone all three lines fit. Beside the open ship
        // the size leaves room for exactly one, so that even two of them scroll.
        private IEnumerator Crowd(bool beside,
            System.Func<Entity, GameAutoSaveTests.StubbornBackend, ScrollView, IEnumerator> check)
        {
            var disk = new GameAutoSaveTests.StubbornBackend();
            GameStore.Use(disk);
            yield return LaunchMochi();
            _root = _flight;
            var entity = Ship(World);
            HoldBattery(entity);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var ship = _root.Q("selection-panel");
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                UiSize.Choose(beside ? 115 : 100);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[2].Width, Phones[2].Height, Phones[2].Dpi);
                yield return Fold(resources, "ship-toggle", PanelSize.Icon);
                // A phone has no x, so the words have its room.
                _flight.Query<PopUp>().ForEach(message => message.Closable = false);
                yield return FailOnce(disk);
                yield return NextTry(() => Said() == CannotSave);
                yield return Arrive();
                SetSale(entity);
                yield return Within(5, () => Lines().Count == 2);
                // Its time must not end while a slow PC is still at the test: the list moves when it leaves.
                Lines()[0].Kept = true;
                yield return Arrive();
                // The ship's panel is closed, so it does not say this itself.
                yield return SetCharge(entity, 0, working: true);
                yield return Within(5, () => Lines().Count == 3);
                yield return Arrive();
                Assert.AreEqual($"{Sold} | {Flat} | {CannotSave}", Said());
                Assert.AreEqual("3", MessageCount);

                text.Use(Longest(text));
                yield return Arrive();
                if (beside)
                {
                    yield return Fold(resources, "ship-toggle", PanelSize.Open);
                    yield return Arrive();
                }
                yield return check(entity, disk, _root.Q<ScrollView>("messages"));
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // For what the game says when it cannot save.
        private Language Longest(Localizer text)
        {
            var words = Lines()[2].Q<Label>(className: "words");
            var (longest, most) = (text.Source, 0f);
            foreach (var language in text.Set.All)
            {
                text.Use(language);
                var width = words.MeasureTextSize(Plain(text), 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                (longest, most) = width > most ? (language, width) : (longest, most);
            }
            return longest;
        }

        private static string Plain(Localizer text)
        {
            return Regex.Replace(text.Get("hud.cannotSave"), "<[^>]*>", "");
        }

        [UnityTest]
        public IEnumerator ThreeMessagesAndTheShipMakeRoomForEachOther()
        {
            yield return new EnterPlayMode();
            yield return Crowd(false, MakeRoom);
        }

        private IEnumerator MakeRoom(Entity entity, GameAutoSaveTests.StubbornBackend disk, ScrollView rows)
        {
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var ship = _root.Q("selection-panel");
            var where = $"three lines, {((Localizer)LocalizerHost.Current).Language.Code}";
            Assert.AreEqual(3, Lines().Count, where);
            CheckLeftColumn(resources, rows, ship, where);
            yield return CheckScroll(rows, where);

            // The player wants the ship. One line stays, and the others scroll.
            yield return Fold(resources, "ship-toggle", PanelSize.Open);
            yield return Arrive();
            where += " beside the open ship";
            Assert.AreEqual(PanelSize.Open, SizeOf(ship), where);
            // A receipt may have two lines.
            Assert.AreEqual(Lines().Max(line => line.parent.layout.height), rows.layout.height, 0.6f, where);
            CheckLeftColumn(resources, rows, ship, where);
            yield return CheckScroll(rows, where);
            Assert.IsTrue(Lines().Take(2).All(line => !line.worldBound.Overlaps(ship.worldBound)), where);
        }

        [UnityTest]
        public IEnumerator TheListFollowsANewLineToItsLastPixel()
        {
            yield return new EnterPlayMode();
            yield return Crowd(false, FollowANewLine);
        }

        private IEnumerator FollowANewLine(Entity entity, GameAutoSaveTests.StubbornBackend disk, ScrollView rows)
        {
            // The list follows a new line to its last pixel. The line opens slowly here, so that each of the last pixels has
            // frames of its own: at full speed it is chance whether a list that stops too early misses them.
            var place = Lines()[^1].parent;
            yield return Mend(disk);
            yield return Within(5, () => Lines().Count == 2 && place.layout.height < 0.5f);
            var opened = false;
            // The end of its closing may still come, and does not count.
            EventCallback<TransitionEndEvent> open = evt => opened |= evt.target == place && place.layout.height > 51;
            place.RegisterCallback(open);
            place.style.transitionDuration = new List<TimeValue> { new(Slowly) };
            yield return FailAgain(disk);
            yield return Within(10, () => opened);
            yield return Arrive();
            place.UnregisterCallback(open);
            place.style.transitionDuration = StyleKeyword.Null;
            Assert.AreEqual(3, Lines().Count);
            Assert.AreEqual(rows.worldBound.yMax, Lines()[^1].worldBound.yMax, 0.01f, "The end of the newest line");
        }

        [UnityTest]
        public IEnumerator AReceiptPushesAwayWhatStillLasts()
        {
            yield return new EnterPlayMode();
            yield return Crowd(true, TakeReceipts);
        }

        private IEnumerator TakeReceipts(Entity entity, GameAutoSaveTests.StubbornBackend disk, ScrollView rows)
        {
            const string where = "beside the open ship";
            var order = World.GetComponentData<Collector>(entity);
            order.LastSale = new CargoSale { Number = 2, Cells = 7, Paid = 80 };
            World.SetComponentData(entity, order);
            yield return Within(5, () => Lines()[0].Q<RoleText>(className: "value").Words == "+$80");
            yield return Arrive();
            Assert.AreEqual(3, Lines().Count, where);
            Assert.IsTrue(Inside(rows.worldBound, Lines()[^1].worldBound), "A receipt covers what still lasts");

            // One whose place has to open first, slowly: Unity itself goes on scrolling to a line for up to 60 frames, which
            // would hide a list that stops too early.
            var above = Lines()[0].parent;
            yield return SellAgain(entity, above, 3);
            yield return Within(10, () => IsOpen(above));
            yield return Arrive();
            Assert.IsTrue(Inside(rows.worldBound, Lines()[^1].worldBound), "A receipt that opens pushes away what still lasts");
        }

        [UnityTest]
        public IEnumerator AFingerHoldsTheListWhileAReceiptOpens()
        {
            yield return new EnterPlayMode();
            yield return Crowd(true, HoldTheList);
        }

        private IEnumerator HoldTheList(Entity entity, GameAutoSaveTests.StubbornBackend disk, ScrollView rows)
        {
            var above = Lines()[0].parent;
            // A finger scrolls while a receipt opens, and lifts before it is open.
            yield return SellAgain(entity, above, 2);
            // The new receipt takes the room of the ship's panel, so there is little to scroll until its place is half open.
            yield return Within(5, () => above.layout.height > 5 && Hidden(rows) > 31 && rows.scrollOffset.y > 31);
            var held = Grab(rows, 12);
            yield return LayoutSettles();
            Assert.IsFalse(IsOpen(above), "It still opens");
            Assert.AreEqual(held, rows.scrollOffset.y, 0.5f, "The receipt pulls the list from under the finger");
            Touch(0, rows.worldBound.center, TouchPhase.Ended);
            yield return Within(10, () => IsOpen(above));
            yield return LayoutSettles();
            // It may have rolled on a little, the same way.
            Assert.LessOrEqual(rows.scrollOffset.y, held + 0.5f, "The receipt brings the list back");
            above.style.transitionDuration = StyleKeyword.Null;
            yield return FailAgain(disk);
            yield return Within(5, () => Lines().Count == 3 && Inside(rows.worldBound, Lines()[^1].worldBound));
            yield return Arrive();
        }

        [UnityTest]
        public IEnumerator OnlyANewErrorBringsTheListBack()
        {
            yield return new EnterPlayMode();
            yield return Crowd(true, LeaveTheListAlone);
        }

        private IEnumerator LeaveTheListAlone(Entity entity, GameAutoSaveTests.StubbornBackend disk, ScrollView rows)
        {
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var text = (Localizer)LocalizerHost.Current;
            var above = Lines()[0].parent;
            yield return Mend(disk);
            yield return Within(5, () => Lines().Count == 2 && Inside(rows.worldBound, Lines()[^1].worldBound));
            yield return Arrive();

            // Even a new error waits for the finger.
            var held = Grab(rows, 9);
            yield return FailOnce(disk);
            yield return NextTry(() => Lines().Count == 3 && Said().EndsWith(Plain(text)));
            var error = Lines()[^1].parent;
            yield return Within(5, () => IsOpen(error));
            yield return LayoutSettles();
            // The ship's panel gives way to it, so the list grows and has less to scroll. That may only show more of its top.
            Assert.LessOrEqual(rows.scrollOffset.y, held + 0.5f, "The error pulls the list from under the finger");
            Assert.Greater(Hidden(rows), held + 25, "It could have");
            Touch(0, rows.worldBound.center, TouchPhase.Ended);
            yield return Within(5, () => Inside(rows.worldBound, Lines()[^1].worldBound));
            yield return Arrive();

            // The wheel, and a receipt that changes its height afterwards.
            held = Wheel(rows);
            var height = above.layout.height;
            above[0].style.minHeight = above[0].layout.height + 6;
            yield return Within(5, () => above.layout.height > height + 3 && IsOpen(above));
            above[0].style.minHeight = StyleKeyword.Null;
            yield return Within(5, () => above.layout.height < height + 1 && IsOpen(above));
            // Nothing moves any more, so only the new error can bring the list back.
            yield return Arrive();
            Assert.LessOrEqual(rows.scrollOffset.y, held + 0.5f, "A receipt of another height brings the list back");
            yield return FailAgain(disk);
            yield return Within(5, () => Lines().Count == 3 && Inside(rows.worldBound, Lines()[^1].worldBound));
            yield return Arrive();

            // Room for one line only is no news either.
            held = Wheel(rows);
            yield return Fold(resources, "ship-toggle", PanelSize.Line);
            yield return Arrive();
            yield return Fold(resources, "ship-toggle", PanelSize.Open);
            yield return Arrive();
            Assert.AreEqual(3, Lines().Count);
            Assert.LessOrEqual(rows.scrollOffset.y, held + 0.5f, "The ship's panel brings the list back");
        }

        [UnityTest]
        public IEnumerator AFingerPushesPastTheEndsOfTheListAndSwipesWithADrift()
        {
            yield return new EnterPlayMode();
            yield return Crowd(true, PushAndSwipe);
        }

        private IEnumerator PushAndSwipe(Entity entity, GameAutoSaveTests.StubbornBackend disk, ScrollView rows)
        {
            Assert.Greater(Hidden(rows), 25, "There is something to scroll");
            foreach (var (line, offset, way) in new[] { (Lines()[0], 0, 12), (Lines()[^1], rows.verticalScroller.highValue, -12) })
            {
                rows.scrollOffset = new Vector2(0, offset);
                yield return LayoutSettles();
                Assert.IsTrue(Inside(rows.worldBound, line.worldBound), $"The end, before a push by {way}");
                PushPastTheEnd(rows, line, way);
            }
            SwipeWithADrift(rows);
        }

        // One turn towards the lines above, and where the list is then.
        private float Wheel(ScrollView rows)
        {
            var bottom = rows.scrollOffset.y;
            using (var wheel = WheelEvent.GetPooled(new Event
            {
                type = EventType.ScrollWheel, mousePosition = rows.worldBound.center, delta = new Vector2(0, -2)
            }))
            {
                _root.panel.visualTree.SendEvent(wheel);
            }
            Assert.Less(rows.scrollOffset.y, bottom - 10, "The wheel scrolls");
            return rows.scrollOffset.y;
        }

        // The receipt leaves, and that of the next sale begins to open.
        private IEnumerator SellAgain(Entity entity, VisualElement place, int number)
        {
            Lines()[0].Leave(MessageEnd.SentAway);
            yield return Within(5, () => Lines().Count == 2 && place.layout.height < 0.5f);
            place.style.transitionDuration = new List<TimeValue> { new(Slowly) };
            SetSale(entity, number);
            yield return Within(5, () => Lines().Count == 3);
            Lines()[0].Kept = true;
        }

        // A finger lands on the line at the bottom and scrolls up to those above it. It stays down.
        private float Grab(ScrollView rows, float first)
        {
            var (at, start) = (Lines()[^1].worldBound.center, rows.scrollOffset.y);
            Touch(0, at, TouchPhase.Began);
            foreach (var way in new[] { first, 20, 30 })
            {
                Touch(0, at + new Vector2(0, way), TouchPhase.Moved);
            }
            Assert.AreEqual(start - 30, rows.scrollOffset.y, 1, $"The list keeps to the finger, first step {first}");
            Assert.IsFalse(_flight.Q("space").HasPointerCapture(PointerId.touchPointerIdBase), "The game gets nothing of it");
            return rows.scrollOffset.y;
        }

        // The list has nothing left to scroll that way, so it never takes the finger. That is still no tap.
        private void PushPastTheEnd(ScrollView rows, PopUp line, float way)
        {
            var (at, end) = (line.worldBound.center, rows.scrollOffset.y);
            var landed = 0;
            EventCallback<PointerDownEvent> land = _ => landed++;
            _root.panel.visualTree.RegisterCallback(land, TrickleDown.TrickleDown);
            Touch(0, at, TouchPhase.Began);
            Touch(0, at + new Vector2(0, way), TouchPhase.Moved);
            Touch(0, at + new Vector2(0, 2 * way), TouchPhase.Moved);
            Assert.IsFalse(rows.contentContainer.HasPointerCapture(PointerId.touchPointerIdBase), $"Nothing to scroll by {way}");
            Touch(0, at + new Vector2(0, 2 * way), TouchPhase.Ended);
            _root.panel.visualTree.UnregisterCallback(land, TrickleDown.TrickleDown);
            Assert.AreEqual(1, landed, $"A push past the end by {way} taps what lies below");
            Assert.AreEqual(end, rows.scrollOffset.y, 0.5f, "The end stays the end");
            Assert.IsTrue(line.Shown && !line.Held, "The line stays, and nothing holds it");
        }

        // A thumb never goes straight. The list could scroll the way it drifts.
        private void SwipeWithADrift(ScrollView rows)
        {
            var (line, start) = (Lines()[^1], rows.scrollOffset.y);
            var at = line.worldBound.center;
            Touch(0, at, TouchPhase.Began);
            foreach (var way in new[] { new Vector2(-40, 6), new Vector2(-80, 12) })
            {
                Touch(0, at + way, TouchPhase.Moved);
            }
            Assert.AreEqual(start, rows.scrollOffset.y, 0.01f, "The list takes a swipe that drifts");
            Touch(0, at + new Vector2(-80, 12), TouchPhase.Ended);
            Assert.IsFalse(line.Shown, "A swipe that drifts sends the line away");
        }

        // How much of the lines has no room.
        private static float Hidden(ScrollView rows)
        {
            return rows.contentContainer.layout.height - rows.contentViewport.layout.height;
        }

        private static bool IsOpen(VisualElement place)
        {
            return place.layout.height >= place[0].layout.height + 3.5f;
        }

        // The worst is in sight, and the others are a swipe away.
        private IEnumerator CheckScroll(ScrollView rows, string where)
        {
            Assert.IsTrue(Inside(rows.worldBound, Lines()[^1].worldBound), $"{where}: the worst");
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
            var refused = disk.Refused;
            disk.Gate.Set();
            yield return Within(5, () => disk.Refused > refused);
            for (var i = 0; i < 3; i++)
            {
                yield return null;
            }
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
