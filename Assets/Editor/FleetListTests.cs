using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The fleet as rows of pictures, the tile that buys in front of them, and the question it asks.
    public partial class ShipyardTests
    {
        private VisualElement Asked => _flight.panel.visualTree.Q("ask-dim");

        // Yes to the question of the first tile, once it takes an answer.
        private IEnumerator AskToBuy()
        {
            PressFlight("again");
            Assert.IsTrue(Asked.ClassListContains("open"), "It asks first");
            yield return Seconds(Question.SettleSeconds + 0.05f);
        }

        private void AnswerBuy()
        {
            SpaceJunkyardTests.Submit(Asked.Q<Button>("ask-do"));
        }

        private IEnumerator BuyAnother()
        {
            yield return AskToBuy();
            AnswerBuy();
        }

        [TestCase(0, "")]
        [TestCase(800, "$800")]
        [TestCase(9999, "$9999")]
        [TestCase(12999, "$12k")]
        public void ALongPriceIsShortOnItsTile(int price, string words)
        {
            Assert.AreEqual(words, FleetControls.PriceOnTile(price));
        }

        [UnityTest]
        public IEnumerator BuyingAsksFirstAndFollowsWhatChanges()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var first = Ship(World);
            SetSale(first);
            SetCash(2500);
            var again = _flight.Q<Button>("again");
            yield return Within(5, () => Shown(again) && again.enabledSelf);
            yield return LayoutSettles();
            string Words(string name) => Asked.Q<TextElement>(name).text;

            // The finger that opened it taps once more, where the answer that buys now lies.
            Tap(again.worldBound.center);
            Assert.IsTrue(Asked.ClassListContains("open"));
            yield return null;
            yield return null;
            var buy = Asked.Q<Button>("ask-do");
            Tap(buy.worldBound.center);
            Tap(new Vector2(4, 4));
            Assert.IsTrue(Asked.ClassListContains("open"), "Too early for an answer");
            Assert.AreEqual(0, Launches());
            Assert.AreEqual(("Buy another Mochi?", "You keep $1700.", "Cancel", "Buy $800"),
                (Words("ask-title"), Words("ask-reason"), Words("ask-no"), Words("ask-do")));
            Assert.IsTrue(buy.ClassListContains(ButtonRole.Trade), "It moves money");
            Assert.AreEqual(_flight.panel.visualTree.worldBound, Asked.worldBound, "Over everything, also the money");

            SetCash(2600);
            yield return Within(5, () => Words("ask-reason") == "You keep $1800.");
            yield return Seconds(Question.SettleSeconds);
            Tap(new Vector2(4, 4));
            Assert.IsFalse(Asked.ClassListContains("seen"), "A tap beside it changes nothing");
            yield return Within(2, () => !Asked.ClassListContains("open"));
            Assert.AreEqual((2600L, 0), (Cash(World), Launches()));

            yield return AskToBuy();
            SetCash(100);
            yield return Within(5, () => !Asked.ClassListContains("open"));
            Assert.IsTrue(again.ClassListContains(ButtonRole.Refused) && !again.enabledSelf, "The tile says the rest");
            CheckWhy(again, "Not enough money for this ship");

            SetCash(2500);
            yield return Within(5, () => again.enabledSelf);
            yield return AskToBuy();
            Tap(buy.worldBound.center);
            yield return TestClock.Trip(10, () => Ship(World) != first);
            Assert.AreEqual(1700, Cash(World));
            // The number of its own is not part of the name.
            yield return Within(5, () => !again.enabledSelf && !again.ClassListContains("buying"));
            Assert.IsTrue(Shown(again) && again.ClassListContains(ButtonLock.Locked) && !again.ClassListContains(ButtonRole.Refused), "Two are all there is room for");
            // The question may still be fading over it.
            yield return Within(5, () => !Asked.ClassListContains("open") && again.Q<Label>("again-price").text == "$800");
            CheckWhy(again, "Your fleet is full");
            Assert.AreEqual(0, again.parent.IndexOf(again), "It keeps its place");
            CollectionAssert.AreEqual(new[] { "Mochi", "Mochi 2" }, ShipTiles().Select(tile => tile.tooltip));
        }

        // The grey tile says why at the first tap.
        private void CheckWhy(Button again, string words)
        {
            Tap(again.worldBound.center);
            var toast = _flight.Q<PopUp>("screen-toast");
            Assert.AreEqual((true, words), (toast.Shown, toast.Q<RoleText>(className: "words").Words));
        }

        // Buy is only pressed once the finger lifts. By then the question may be gone, or ask for another price.
        [UnityTest]
        public IEnumerator AFingerHeldOnBuyOnlyAnswersWhatItWasPutOn([Values] bool closed)
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            SetSale(ship);
            SetCash(2500);
            yield return Within(5, () => _flight.Q("again").enabledSelf);
            yield return LayoutSettles();
            yield return AskToBuy();
            var buy = Asked.Q<Button>("ask-do");
            var at = buy.worldBound.center;
            Touch(0, at, TouchPhase.Began);
            if (closed)
            {
                SpaceJunkyardTests.Submit(Asked.Q<Button>("ask-no"));
            }
            else
            {
                yield return AskMore(ship, buy, "Buy $900");
            }
            Touch(0, at, TouchPhase.Ended);
            Assert.AreEqual((0, 2500L, !closed), (Launches(), Cash(World), Asked.ClassListContains("seen")), "It was paid for");
            if (!closed)
            {
                yield return Seconds(Question.SettleSeconds + 0.05f);
                Touch(0, at, TouchPhase.Began);
                yield return AskMore(ship, buy, "Buy $1000");
                // Another finger could answer by now.
                yield return Seconds(Question.SettleSeconds + 0.05f);
                Touch(0, at, TouchPhase.Ended);
                Assert.AreEqual((0, 2500L, true), (Launches(), Cash(World), Asked.ClassListContains("seen")), "It was paid for later");
                // The flight goes with the question still there.
                yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
                yield return Within(25, () => GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement.Q("play").enabledInHierarchy);
                Assert.AreEqual(0, Launches());
            }
        }

        private static IEnumerator AskMore(Unity.Entities.Entity ship, Button buy, string words)
        {
            var design = World.GetComponentData<ShipDesign>(ship);
            design.Price += 100;
            World.SetComponentData(ship, design);
            yield return Within(5, () => buy.text == words);
        }

        // Rows from the left, as many as the ships need, until the panel comes close to the ship in view. Then it scrolls, and
        // neither a drag nor the tap that stops it picks a ship.
        [UnityTest]
        public IEnumerator TheFleetGrowsByRowsAndThenScrolls()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var tracker = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<Tools.Camera.CameraTrackerSystem>();
            var first = Ship(World);
            HoldBattery(first);
            SetSale(first);
            yield return Within(5, () => Shown(_root.Q("fleet-panel")));
            var list = _root.Q<ScrollView>("fleet-list");
            var panel = _root.Q("fleet-panel");
            var map = _root.Q("orbit-panel");
            var screens = FlightScreens().Where(screen => screen.Name.Contains("Pixel") && screen.Size == 100)
                .Append(FlightScreens().Where(screen => screen.Cutout == 0).OrderBy(screen => screen.Height / screen.Dpi / screen.Size).First()).ToList();
            var ships = 1;
            PressesTakeNoTime();
            var (glides, scrolled, again) = (0, false, false);
            list.RegisterCallback<TransitionRunEvent>(evt => glides += evt.target == list ? 1 : 0);
            try
            {
                foreach (var count in new[] { 2, 7, 9, 10, 18 })
                {
                    for (; ships < count; ships++)
                    {
                        World.AddComponentData(AddShip(first), new ShipNumber { Value = ships + 1 });
                    }
                    yield return Within(5, () => ShipTiles().Count == count);
                    yield return LayoutSettles();
                    // Still open from the screen before.
                    Assert.IsTrue(count != 7 || glides > 0, "New rows are there at once");
                    // Ten fit on the first screen, scroll on the second, and fit once more.
                    foreach (var screen in count == 10 ? screens.Append(screens[0]) : screens)
                    {
                        var where = $"{count} ships, {screen.Name} at {screen.Size}%";
                        glides = 0;
                        yield return UseFlightScreen(screen, resources);
                        Assert.AreEqual(0, glides, $"{where}: it glides to its size on another screen");
                        yield return Fold(resources, "orbit-toggle", PanelSize.Icon);
                        yield return Fold(resources, "fleet-toggle", PanelSize.Open);
                        yield return Seconds(0.3f);
                        list.scrollOffset = Vector2.zero;
                        yield return LayoutSettles();
                        var tiles = ShipTiles().Prepend(_root.Q<Button>("again")).Select(tile => tile.worldBound).ToList();
                        var columns = tiles.Count(tile => Mathf.Abs(tile.y - tiles[0].y) < 1);
                        for (var i = 0; i < tiles.Count; i++)
                        {
                            Assert.AreEqual(tiles[0].x + 46 * (i % Columns(list)), tiles[i].x, 1, $"{where}: from the left, {i}");
                            Assert.AreEqual(tiles[0].y + 46 * (i / Columns(list)), tiles[i].y, 1, $"{where}: from the top, {i}");
                        }
                        Assert.AreEqual(Mathf.Min(tiles.Count, Columns(list)), columns, where);
                        Assert.IsFalse(panel.worldBound.Overlaps(ShipOnScreen(Camera.main, tracker.TrackedEntity)), $"{where}: covers the ship in view");
                        Assert.IsFalse(panel.worldBound.Overlaps(_root.Q("selection-panel").worldBound), $"{where}: covers the ship's panel");
                        yield return Fold(resources, "ship-toggle", PanelSize.Line);
                        Assert.IsFalse(panel.worldBound.Overlaps(_root.Q("selection-panel").worldBound), $"{where}: covers the ship's line");
                        yield return Fold(resources, "ship-toggle", PanelSize.Open);
                        Assert.IsFalse(panel.worldBound.Overlaps(map.worldBound), $"{where}: covers the map");
                        Assert.IsFalse(Shown(list.verticalScroller), $"{where}: a scroll bar");
                        var needed = 2 + 46 * Mathf.CeilToInt(tiles.Count / (float)Columns(list));
                        Assert.LessOrEqual(panel.layout.height, needed + 0.6f, $"{where}: higher than its rows");
                        if (panel.layout.height < needed - 1)
                        {
                            // Fingers, taps and what they stop are real.
                            PressesTakeTime();
                            yield return CheckScrolling(list, where);
                            PressesTakeNoTime();
                            scrolled = true;
                        }
                        else
                        {
                            CheckWhole(list, where);
                            again |= scrolled;
                            Assert.Less(count, 18, $"{where}: nothing to scroll");
                        }
                        yield return Fold(resources, "orbit-toggle", PanelSize.Open);
                        yield return Seconds(0.3f);
                        Assert.IsFalse(panel.worldBound.Overlaps(map.worldBound), $"{where}: the map came last");
                        yield return Fold(resources, "fleet-toggle", PanelSize.Open);
                        yield return Seconds(0.3f);
                        Assert.IsFalse(panel.worldBound.Overlaps(map.worldBound), $"{where}: the list came last");
                    }
                }
                Assert.IsTrue(again, "None fitted again after it had scrolled");
                PressesTakeTime();
                yield return CheckStart(commands);
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
        }

        // The panels are built anew, as when a flight begins, with the list open and the last ship in view.
        private IEnumerator CheckStart(UIDocument commands)
        {
            using var numbers = World.CreateEntityQuery(typeof(ShipNumber));
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            // Nothing of the array may live on into the next frame.
            selection.SetSingleton(new ShipSelection { Ship = numbers.ToEntityArray(Unity.Collections.Allocator.Temp).ToArray().OrderBy(ship => World.GetComponentData<ShipNumber>(ship).Value).Last() });
            var money = GameObject.Find("Resources");
            commands.gameObject.SetActive(false);
            money.SetActive(false);
            yield return null;
            money.SetActive(true);
            commands.gameObject.SetActive(true);
            _root = _flight = commands.rootVisualElement;
            yield return Within(5, () => ShipTiles().Count == 18);
            yield return LayoutSettles();
            var list = _root.Q<ScrollView>("fleet-list");
            Assert.AreEqual(PanelSize.Open, SizeOf(_root.Q("fleet-panel")));
            Assert.IsTrue(ShipTiles()[17].ClassListContains("chosen") && Inside(list.worldBound, ShipTiles()[17].worldBound), "It begins far from the ship in view");
        }

        // Nothing of the one before it, when it scrolled: the badges of the first row reach over the panel.
        private void CheckWhole(ScrollView list, string where)
        {
            Assert.IsFalse(list.ClassListContains("cut"), $"{where}: it still cuts");
            Assert.AreEqual(0, list.resolvedStyle.borderTopLeftRadius, $"{where}: it is still round");
            var tile = ShipTiles()[0];
            var badge = tile.Q<PanelBadge>().worldBound;
            Assert.IsTrue(Inside(list.contentViewport.worldBound, badge), $"{where}: the badge at {badge} is cut by {list.contentViewport.worldBound}");
            // A finger on the badge means the picture under it.
            AssertHit(tile, tile.worldBound);
        }

        private static int Columns(ScrollView list)
        {
            return Mathf.RoundToInt((list.layout.width - 52) / 46);
        }

        private IEnumerator CheckScrolling(ScrollView list, string where)
        {
            var ship = Ship(World);
            var edge = _root.Q("fleet-panel").worldBound;
            Assert.IsTrue(list.worldBound.yMin > edge.yMin + 0.4f && list.worldBound.yMax < edge.yMax - 0.4f, $"{where}: a picture on its way out shows at the edge");
            var fade = list.hierarchy.Children().Single(child => child.name == "fade-bottom");
            Assert.IsTrue(fade.ClassListContains("shown"), $"{where}: a soft edge says that it goes on");
            // The second ship, not the one in view.
            var at = ShipTiles()[1].worldBound.center;
            Touch(0, at, TouchPhase.Began);
            for (var step = 1; step <= 6; step++)
            {
                Touch(0, at + 8 * step * Vector2.down, TouchPhase.Moved);
                yield return null;
            }
            Assert.Greater(list.scrollOffset.y, 5, $"{where}: it does not follow the finger");
            Touch(0, at + 48 * Vector2.down, TouchPhase.Ended);
            yield return null;
            Assert.AreEqual(ship, Ship(World), $"{where}: a drag picked a ship");

            // Still running, and this finger only stops it.
            list.verticalScroller.value += list.scrollOffset.y > 1 ? -1 : 1;
            Tap(ShipTiles().First(tile => tile.worldBound.center.y > list.worldBound.yMin + 10 && !tile.ClassListContains("chosen")).worldBound.center);
            yield return null;
            Assert.AreEqual(ship, Ship(World), $"{where}: the tap that stops it picked a ship");
            yield return Seconds(0.4f);

            var other = ShipTiles().First(tile => tile.worldBound.yMin > list.worldBound.yMin + 4 && !tile.ClassListContains("chosen"));
            var offset = list.scrollOffset.y;
            // A finger drifts a little, and it is still a tap.
            Touch(0, other.worldBound.center, TouchPhase.Began);
            Touch(0, other.worldBound.center + 6 * Vector2.right, TouchPhase.Moved);
            Touch(0, other.worldBound.center + 6 * Vector2.right, TouchPhase.Ended);
            yield return Within(5, () => Ship(World) != ship);
            yield return LayoutSettles();
            Assert.AreEqual(offset, list.scrollOffset.y, 0.6f, $"{where}: it moved under the finger");
            using var selection = World.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = ship });
            yield return Within(5, () => ShipTiles()[0].ClassListContains("chosen"));

            // Opened again, it is at the ship in view.
            list.verticalScroller.value = list.verticalScroller.highValue;
            SpaceJunkyardTests.Submit(_root.Q<Button>("fleet-toggle"));
            yield return LayoutSettles();
            SpaceJunkyardTests.Submit(_root.Q<Button>("fleet-toggle"));
            yield return LayoutSettles();
            Assert.IsTrue(Inside(list.worldBound, ShipTiles()[0].worldBound), $"{where}: opened far from the ship in view");
        }

        // Every language, with a name that is far too long, on every phone at every size. A short one needs less of everything.
        [UnityTest]
        public IEnumerator TheQuestionFitsEveryPhone()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var text = (Localizer)LocalizerHost.Current;
            var ship = Ship(World);
            HoldBattery(ship);
            SetSale(ship);
            SetCash(12345678);
            yield return Within(5, () => _flight.Q("again").enabledSelf);
            const string name = "The <b>longest</b> junk hauler of all the seven seas ever";
            var misses = new List<string>();
            try
            {
                World.SetComponentData(ship, ShipName.From(name));
                PressFlight("again");
                foreach (var screen in FlightScreens())
                {
                    yield return UseFlightScreen(screen, resources);
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        yield return null;
                        yield return null;
                        var where = $"{screen.Name} at {screen.Size}%, {language.Code}";
                        var card = Asked.Q(className: "question-card");
                        var title = Asked.Q<TextElement>("ask-title");
                        Check(misses, () => Assert.IsTrue(Inside(card.panel.visualTree.worldBound, card.worldBound), $"{where}: the card"));
                        Check(misses, () => Assert.IsTrue(Inside(card.worldBound, Asked.Q(className: "question-answers").worldBound), $"{where}: the answers"));
                        Check(misses, () => Assert.LessOrEqual(title.layout.height, 2.6f * 1.4f * title.resolvedStyle.fontSize, $"{where}: three lines"));
                        CheckFit(card, where, misses);
                        foreach (var answer in card.Query<Button>().ToList())
                        {
                            Check(misses, () => Assert.GreaterOrEqual(answer.layout.height, 47.4f, $"{where}: {answer.name}"));
                        }
                    }
                }
                SpaceJunkyardTests.Submit(Asked.Q<Button>("ask-no"));
                yield return Within(2, () => !Asked.ClassListContains("open"));
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
            Assert.AreEqual(0, misses.Count, string.Join("\n", misses.Take(40)));
        }
    }
}
