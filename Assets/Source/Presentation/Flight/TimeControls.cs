using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // The clock and its strip: a button that stops the time and one for each speed, every state a single tap away. Space
    // stops the time and lets it go on, and the number keys choose a speed.
    internal sealed class TimeControls : IDisposable
    {
        private readonly SalvageHudSystem _bridge;
        private readonly VisualElement[] _roots;
        private readonly VisualElement _space;
        private readonly VisualElement _strip;
        private readonly PanelBadge _stopped;
        private readonly IconToggle _toggle;
        private readonly TimeSign _sign;
        private readonly Button _pause;
        private readonly Button[] _speeds = new Button[GameDynamics.Speeds.Length];
        private readonly ChoiceRow _choice;

        // Beside its own document, the others of the flight, whose buttons Space must not press either.
        internal TimeControls(VisualElement root, SalvageHudSystem bridge, params VisualElement[] others)
        {
            _bridge = bridge;
            _roots = new List<VisualElement>(others) { root }.ToArray();
            _space = root.Q("space");
            _strip = root.Q("speeds");
            _stopped = root.Q<PanelBadge>("time-stopped");
            _toggle = new IconToggle(root.Q("simulation-panel"), "Time");
            _sign = root.Q<TimeSign>("time-sign");
            _pause = Add("pause", 0, null, () => _bridge.RequestPause(true));
            for (var i = 0; i < _speeds.Length; i++)
            {
                var rate = GameDynamics.Speeds[i];
                _speeds[i] = Add($"speed-{rate}", i + 1, $"{rate}×", () => _bridge.RequestSpeed(rate));
            }
            _choice = new ChoiceRow(_strip, _speeds.Prepend(_pause));
            foreach (var area in _roots)
            {
                area.RegisterCallback<NavigationSubmitEvent>(KeepSpace, TrickleDown.TrickleDown);
                area.RegisterCallback<KeyDownEvent>(KeepSpace, TrickleDown.TrickleDown);
            }
            _bridge.TimeChanged += Show;
            _bridge.Updated += ReadKeys;
            Show();
        }

        public void Dispose()
        {
            foreach (var area in _roots)
            {
                area.UnregisterCallback<NavigationSubmitEvent>(KeepSpace, TrickleDown.TrickleDown);
                area.UnregisterCallback<KeyDownEvent>(KeepSpace, TrickleDown.TrickleDown);
            }
            _bridge.TimeChanged -= Show;
            _bridge.Updated -= ReadKeys;
            _toggle.Dispose();
            _choice.Dispose();
            _strip.Clear();
        }

        internal void Translate(ILocalizer text)
        {
            _toggle.Tooltip = text.Get("hud.speed");
            _pause.tooltip = text.Get("hud.pause");
        }

        private Button Add(string name, int triangles, string words, Action work)
        {
            var button = new Button(work) { name = name, usageHints = UsageHints.DynamicColor };
            button.AddToClassList(ButtonRole.Choice);
            var ring = new VisualElement { pickingMode = PickingMode.Ignore };
            ring.AddToClassList("next-ring");
            button.Add(ring);
            button.Add(new TimeSign { Triangles = triangles });
            if (words != null)
            {
                button.Add(new Label(words) { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicColor });
            }
            _strip.Add(button);
            return button;
        }

        // While the time is stopped, a ring marks the speed it goes on with.
        private void Show()
        {
            var step = Array.IndexOf(GameDynamics.Speeds, _bridge.Speed);
            Mark(_pause, _bridge.Paused, false);
            for (var i = 0; i < _speeds.Length; i++)
            {
                Mark(_speeds[i], i == step && !_bridge.Paused, i == step && _bridge.Paused);
            }
            _choice.Choose(_bridge.Paused ? 0 : step < 0 ? ChoiceRow.None : step + 1);
            _sign.Triangles = _bridge.Paused ? 0 : step + 1;
            _toggle.Value = _bridge.Paused ? "" : $"{_bridge.Speed}×";
            _stopped.Show(_bridge.Paused ? MessageLevel.Info : null);
        }

        private static void Mark(VisualElement button, bool chosen, bool next)
        {
            ButtonRole.Mark(button, "chosen", chosen);
            button.EnableInClassList("next", next);
            button.Q<TimeSign>().MarkDirtyRepaint();
        }

        // Runs every frame, so it makes no garbage.
        private void ReadKeys()
        {
            var keys = Keyboard.current;
            // Not while the yard opens over the flight.
            if (keys == null || !_space.enabledInHierarchy)
            {
                return;
            }
            if (keys.spaceKey.wasPressedThisFrame)
            {
                GameSound.Act(GameSound.Book.Tap);
                _bridge.RequestPause(!_bridge.Paused);
            }
            for (var i = 0; i < _speeds.Length; i++)
            {
                if (keys[Key.Digit1 + i].wasPressedThisFrame)
                {
                    GameSound.Act(GameSound.Book.Tap);
                    _bridge.RequestSpeed(GameDynamics.Speeds[i]);
                }
            }
        }

        // Space belongs to the time. It never presses the button that was tapped last.
        private static void KeepSpace(NavigationSubmitEvent evt)
        {
            if (Keyboard.current != null && Keyboard.current.spaceKey.isPressed && !ClayTouch.FromPointer(evt))
            {
                evt.StopImmediatePropagation();
            }
        }

        private static void KeepSpace(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Space || evt.character == ' ')
            {
                evt.StopImmediatePropagation();
            }
        }
    }
}
