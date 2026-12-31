using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using Shared.Persistence;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Tests.SavedGames;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The card is the same in flight, the yard and the launcher; measure it in one panel.
    public partial class ShipyardTests
    {
        private static readonly (string Name, int Width, int Height, float Dpi, int Size)[] QuestionScreens =
        {
            ("desktop", 1600, 900, 96, 100), ("phone", 2402, 1082, 420, 100), ("phone", 2402, 1082, 420, 130),
            ("Small Android", 1280, 720, 320, 100), ("Small Android", 1280, 720, 320, 130)
        };

        [UnityTest]
        public IEnumerator TheLauncherQuestionFitsInEveryLanguage()
        {
            yield return new EnterPlayMode();
            var disk = new MemoryBackend();
            GameStore.Use(disk);
            PutGame(disk, AutoSlot.Name);
            for (var number = 1; number <= OwnSaves.Most; number++)
            {
                PutGame(disk, OwnSaves.Prefix + number);
            }
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                SpaceJunkyardTests.Submit(menu.Q<Button>("back"));
                yield return Within(10, () => menu.Q("home").ClassListContains("offered"));
                var text = (Localizer)LocalizerHost.Current;
                foreach (var full in new[] { false, true })
                {
                    if (full)
                    {
                        text.Use(text.Set.All.Single(language => language.Code == "en"));
                    }
                    SpaceJunkyardTests.Submit(menu.Q<Button>("play"));
                    yield return Within(5, () => Shown(menu.Q("ask")));
                    if (full)
                    {
                        yield return Seconds(Question.SettleSeconds);
                        SpaceJunkyardTests.Submit(menu.Q<Button>("ask-save"));
                        yield return Within(5, () => !Shown(menu.Q("ask-save")));
                    }
                    yield return OnEveryScreen(menu, settings, full ? "full" : "usual");
                    yield return LocksSettle(menu);
                    AssertAnswers(menu, ButtonRole.Take, "The game before is gone for good");
                    SpaceJunkyardTests.Submit(menu.Q<Button>("ask-cancel"));
                    yield return Within(2, () => !Shown(menu.Q("ask")));
                }
            }
        }

        [UnityTest]
        public IEnumerator TheLauncherQuestionFitsWhenNothingCouldBeRead()
        {
            yield return new EnterPlayMode();
            GameStore.Use(new GameAutoSaveTests.StubbornBackend { Locked = true });
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Locked"));
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Locked"));
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                SpaceJunkyardTests.Submit(menu.Q<Button>("back"));
                yield return Within(10, () => menu.Q("home").ClassListContains("offered"));
                SpaceJunkyardTests.Submit(menu.Q<Button>("play"));
                yield return Within(5, () => Shown(menu.Q("ask")));
                yield return OnEveryScreen(menu, settings, "unread");
                yield return LocksSettle(menu);
                AssertAnswers(menu, ButtonRole.Plain, "The game before stays stored");
            }
        }

        [UnityTest]
        public IEnumerator NamedQuestionsFitInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                var text = (Localizer)LocalizerHost.Current;
                var host = new VisualElement();
                host.StretchToParentSize();
                menu.Add(host);
                using var card = new Question(host);
                foreach (var trade in new[] { false, true })
                {
                    card.Ask(menu.Q("settings"), () => new QuestionText
                    {
                        Level = trade ? MessageLevel.Info : MessageLevel.Warning,
                        Title = name => text.Format(trade ? "fleet.buyAsk" : "yard.deleteAsk", "name", name),
                        Name = "The <b>longest</b> " + new string('W', 48),
                        Reason = trade ? text.Format("fleet.buyLeaves", "n", 12345678) : text.Get("yard.deleteNewer"),
                        Do = trade ? text.Format("fleet.buy", "n", 12345678) : text.Get("yard.delete"),
                        Role = trade ? ButtonRole.Trade : ButtonRole.Take,
                        Sign = trade ? Question.Coins : Question.Bin
                    }, () => Assert.Fail("Measuring never answers a question"), keyboard: true);
                    yield return OnEveryScreen(host, settings, trade ? "buy" : "delete", () => card.Refresh(text.Language));
                    var title = host.Q<Label>("ask-question");
                    Assert.IsFalse(title.enableRichText);
                    StringAssert.Contains("<b>", title.text);
                    StringAssert.Contains("…", title.text);
                    card.Close();
                }
            }
        }

        private IEnumerator OnEveryScreen(VisualElement menu, PanelSettings settings, string kind, Action refresh = null)
        {
            var text = (Localizer)LocalizerHost.Current;
            foreach (var screen in QuestionScreens)
            {
                UiSize.Choose(screen.Size);
                yield return UsePanelScreen(settings, null, menu, screen.Width, screen.Height, screen.Dpi);
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    refresh?.Invoke();
                    yield return null;
                    yield return null;
                    var where = $"{screen.Name} at {screen.Size}%, {language.Code}, {kind}";
                    CheckQuestion(menu, where);
                    var reason = menu.Q<Label>("continue-reason");
                    if (reason != null && Shown(reason))
                    {
                        CheckWords(menu.Q("home"), reason, where);
                    }
                }
            }
        }

        private void CheckQuestion(VisualElement menu, string where)
        {
            var card = menu.Q("ask-box");
            Assert.IsTrue(Inside(menu.Q("ask-safe").worldBound, card.worldBound), $"{where}: {card.worldBound} leaves the safe area");
            CheckFingers(card, where);
            var widths = card.Query<Button>().Where(Shown).ToList().Select(button => button.layout.width).ToArray();
            // Both edges are snapped independently, so widths may differ by two physical pixels.
            Assert.AreEqual(widths.Max(), widths.Min(), 2 / card.scaledPixelsPerPoint + 0.01f, $"{where}: answers share the row equally");
            foreach (var words in card.Query<TextElement>().Where(Shown).ToList())
            {
                CheckWords(card, words, where);
            }
            var title = card.Q<Label>("ask-question");
            Assert.Less(title.layout.height, 2.5f * RoleText.SizeOf(title, "A").y, $"{where}: two title lines");
        }

        private static void CheckWords(VisualElement around, TextElement words, string where)
        {
            Assert.IsTrue(Inside(around.worldBound, words.worldBound), $"{where}: {words.name} at {words.worldBound} leaves {around.worldBound}");
            var room = words.contentRect;
            var size = words.MeasureTextSize(words.text, room.width, VisualElement.MeasureMode.AtMost, 0, VisualElement.MeasureMode.Undefined);
            var pixel = 1 / words.scaledPixelsPerPoint + 0.01f;
            Assert.LessOrEqual(size.y, room.height + pixel, $"{where}: '{words.text}' is cut");
            foreach (var word in words.text.Split(' ', '\n'))
            {
                var width = words.MeasureTextSize(word, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                var breaks = word.Any(letter => letter >= 0x2E80);
                Assert.IsTrue(breaks || width <= room.width + pixel, $"{where}: '{word}' is {width} wide in {room.width}");
            }
        }

        private static void PutGame(ISaveBackend disk, string name)
        {
            var fleet = new FleetTests();
            fleet.SetUp();
            try
            {
                fleet.Launch();
                Assert.AreEqual(SaveMoment.Ready, new GameSnapshot(fleet.Manager).TryTake(out var save));
                var saving = new Saves(disk).Open(GameSaves.Named(name)).SaveAsync(save);
                Assert.IsTrue(saving.IsCompleted);
                Assert.AreEqual(SaveStatus.Done, saving.Result.Status);
            }
            finally
            {
                fleet.TearDown();
            }
        }
    }
}
