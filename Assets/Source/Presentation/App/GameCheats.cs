#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Cheats;
using Shared.Localization;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.App
{
    // One menu for the whole game, opened with three fingers or backquote. Every screen brings its own cheats while it is
    // shown. Only the loading choices are kept between starts.
    internal static class GameCheats
    {
        // Lent while money is unlimited, and taken back after.
        internal const long Plenty = 900_000;
        private static readonly float[] Paces = { 0, 0.25f, 1, 4 };
        private static readonly List<CheatScreen> Screens = new();
        // What takes no fingers or keys while the menu is open.
        private static readonly List<VisualElement> Stopped = new();

        internal static CheatMenu Menu { get; private set; }
        internal static bool Held { get; private set; }
        internal static bool Rich { get; private set; }
        internal static long Credit => Rich ? Plenty : 0;
        private static CheatScreen Current => Screens.Count > 0 ? Screens[^1] : null;
        private static EntityManager Manager => Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;

        internal static long Cash
        {
            get
            {
                using var query = Manager.CreateEntityQuery(typeof(GameResources));
                return query.TryGetSingleton<GameResources>(out var resources) ? resources.Cash : 0;
            }
        }

        // Launcher brings the skin on the normal startup path. Direct Editor entry can use the yard skin.
        internal static void Mount(CheatSkin skin)
        {
            if (Menu != null)
            {
                return;
            }
#if UNITY_EDITOR
            if (skin == null)
            {
                skin = UnityEditor.AssetDatabase.LoadAssetAtPath<CheatSkin>("Assets/UI/Cheats/Yard.asset");
            }
#endif
            if (skin == null)
            {
                return;
            }
            Menu = CheatMenu.Create(skin, new CheatOptions
            {
                UiPercent = UiSize.Percent,
                ChipArea = () => Current?.ChipArea?.Invoke() ?? new Rect(0, 0, 1, 1),
                FocusedElement = () => Current?.Root.panel?.focusController.focusedElement as VisualElement
            });
            Menu.Opened += Hold;
            Menu.Closed += Release;
            Menu.Register(
                new CheatRow("game.money", "Game", "Unlimited money", "money").Switch(() => Rich, SetRich),
                new CheatRow("game.pace", "Game", "Time speed", "time")
                    .Choice("Time speed", new[] { "Stop", "1/4", "1x", "4x" }, ReadPace, pace => Time.timeScale = Paces[pace]),
                new CheatRow("game.language", "Game", "Language", "text")
                    .Dropdown("Language", Languages(), ReadLanguage, UseLanguage),
                Diagnostic.Reading("game.cash", "Game", "Money", text => text.Append('$').Append(Current?.Funds?.Invoke() ?? Cash - Credit)),
                Diagnostic.Reading("game.speed", "Game", "Time speed", text => text.Append(Time.timeScale).Append('x')),
                Diagnostic.Reading("game.words", "Game", "Language", () => LocalizerHost.Current?.Language.Code ?? ""));
            Menu.Register(QualityCheats.Rows().ToArray());
            if (Debug.isDebugBuild)
            {
                Menu.Register(LoadingRows().ToArray());
            }
        }

        private static IEnumerable<MenuEntry> LoadingRows()
        {
            const string group = "Loading";
            const string allKey = "loading.all";
            const string icon = "time";
            var choices = new[] { "None", "1 s", "5 s", "Never", "Fails" };
            var names = new[] { "Save file", "Part tables", "Ships", "Backdrop", "Sound", "Way in", "Running game", "Own save", "Design", "Delete" };
            yield return new CheatRow(allKey, group, "All", icon).Dropdown("All", choices,
                () => (int)LoadingSteps.Chosen(LoadingStep.SaveFile), index => LoadingSteps.ChooseAll((LoadingEffect)index));
            foreach (var step in LoadingSteps.Steps)
            {
                var name = names[(int)step];
                yield return new CheatRow($"loading.{step}", group, name, icon).Dropdown(name, choices,
                    () => (int)LoadingSteps.Chosen(step), index => LoadingSteps.Choose(step, (LoadingEffect)index));
            }
        }

        // Shows a screen's cheats until it is disposed. The one below comes back then.
        internal static void Enter(string name, CheatScreen screen, params MenuEntry[] entries)
        {
            Mount(null);
            if (Menu == null)
            {
                return;
            }
            var shown = Menu.Enter(name, entries);
            Screens.Add(screen);
            screen.Attach(shown, () => Screens.Remove(screen));
            Menu.UiPercent = UiSize.Percent;
            if (Rich)
            {
                screen.MoneyChanged?.Invoke();
            }
            if (Held)
            {
                // It opened under the menu, which says so only once.
                Stop(screen);
            }
        }

        private static void SetRich(bool rich)
        {
            if (rich == Rich)
            {
                return;
            }
            Rich = rich;
            CashCredit.Request(Manager, rich ? Plenty : -Plenty);
            foreach (var screen in Screens)
            {
                screen.MoneyChanged?.Invoke();
            }
        }

        private static int ReadPace()
        {
            return Math.Max(0, Array.IndexOf(Paces, Time.timeScale));
        }

        private static string[] Languages()
        {
            return GameLanguage.Selection.Languages.Select(language => language.Code).Prepend("Player's").ToArray();
        }

        private static int ReadLanguage()
        {
            var now = LocalizerHost.Current?.Language;
            var selection = GameLanguage.Selection;
            if (now == (selection.Choice ?? selection.Detected))
            {
                return 0;
            }
            return selection.Languages.ToList().IndexOf(now) + 1;
        }

        // Past the player's choice, which writes itself down.
        private static void UseLanguage(int index)
        {
            var selection = GameLanguage.Selection;
            var language = index == 0 ? selection.Choice ?? selection.Detected : selection.Languages[index - 1];
            ((Localizer)LocalizerHost.Current).Use(language);
        }

        private static void Hold()
        {
            Held = true;
            Menu.UiPercent = UiSize.Percent;
            foreach (var screen in Screens)
            {
                Stop(screen);
            }
        }

        // The whole panel, so that nothing the screen does to its own controls meanwhile gets in the way.
        private static void Stop(CheatScreen screen)
        {
            screen.PutBack();
            var panel = screen.Root.panel;
            if (panel == null || !panel.visualTree.enabledSelf)
            {
                return;
            }
            for (var pointer = 0; pointer < PointerId.maxPointers; pointer++)
            {
                panel.ReleasePointer(pointer);
            }
            Stopped.Add(panel.visualTree);
            panel.visualTree.SetEnabled(false);
        }

        private static void Release()
        {
            Held = false;
            foreach (var panel in Stopped)
            {
                panel.SetEnabled(true);
            }
            Stopped.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Menu = null;
            Held = Rich = false;
            Screens.Clear();
            Stopped.Clear();
        }
    }
}
#endif
