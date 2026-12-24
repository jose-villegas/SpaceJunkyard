#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Cheats;
using Shared.Localization;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // One menu for the whole game, opened with three fingers or backquote. Every screen brings its own cheats while it is
    // shown. Nothing here is saved: cheats end with the game that is running.
    internal static class GameCheats
    {
        internal const long Plenty = 999_999;
        private static readonly float[] Paces = { 0, 0.25f, 1, 4 };
        private static readonly List<CheatScreen> Screens = new();
        // What takes no fingers or keys while the menu is open.
        private static readonly List<VisualElement> Stopped = new();
        // The money there was before it became unlimited.
        private static long _own;

        internal static CheatMenu Menu { get; private set; }
        internal static bool Held { get; private set; }
        internal static bool Rich { get; private set; }
        private static CheatScreen Current => Screens.Count > 0 ? Screens[^1] : null;
        private static EntityManager Manager => Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;

        internal static long Cash
        {
            get
            {
                using var query = Manager.CreateEntityQuery(typeof(GameResources));
                return query.TryGetSingleton<GameResources>(out var resources) ? resources.Cash : 0;
            }
            private set
            {
                using var query = Manager.CreateEntityQuery(typeof(GameResources));
                if (!query.IsEmpty)
                {
                    query.SetSingleton(new GameResources { Cash = value });
                }
            }
        }

        // The launcher comes first in a build and brings the skin. In the editor any scene can come first.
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
                Diagnostic.Reading("game.cash", "Game", "Money", text => text.Append('$').Append(Current?.Funds?.Invoke() ?? Cash)),
                Diagnostic.Reading("game.speed", "Game", "Time speed", text => text.Append(Time.timeScale).Append('x')),
                Diagnostic.Reading("game.words", "Game", "Language", () => LocalizerHost.Current?.Language.Code ?? ""));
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
                _own = screen.Funds?.Invoke() ?? _own;
                Cash = Math.Max(Cash, Plenty);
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
            if (rich)
            {
                _own = Current?.Funds?.Invoke() ?? Cash;
            }
            Rich = rich;
            Cash = rich ? Plenty : _own;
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
            _own = 0;
            Screens.Clear();
            Stopped.Clear();
        }
    }
}
#endif
