using System;
using Shared.Localization;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The clock and its strip: a button for each speed, all of them a single tap away.
    internal sealed class TimeControls : IDisposable
    {
        private readonly SalvageHudSystem _bridge;
        private readonly VisualElement _strip;
        private readonly IconToggle _toggle;
        private readonly TimeSign _sign;
        private readonly Button[] _speeds = new Button[GameDynamics.Speeds.Length];

        internal TimeControls(VisualElement root, SalvageHudSystem bridge)
        {
            _bridge = bridge;
            _strip = root.Q("speeds");
            _toggle = new IconToggle(root.Q("simulation-panel"), "Time");
            _sign = root.Q<TimeSign>("time-sign");
            for (var i = 0; i < _speeds.Length; i++)
            {
                var rate = GameDynamics.Speeds[i];
                _speeds[i] = Add($"speed-{rate}", i + 1, $"{rate}×", () => _bridge.RequestSpeed(rate));
            }
            _bridge.SpeedChanged += Show;
            Show(_bridge.Speed);
        }

        public void Dispose()
        {
            _bridge.SpeedChanged -= Show;
            _toggle.Dispose();
            _strip.Clear();
        }

        internal void Translate(ILocalizer text)
        {
            _toggle.Tooltip = text.Get("hud.speed");
        }

        private Button Add(string name, int triangles, string words, Action work)
        {
            var button = new Button(work) { name = name };
            button.Add(new TimeSign { Triangles = triangles });
            button.Add(new Label(words) { pickingMode = PickingMode.Ignore });
            _strip.Add(button);
            return button;
        }

        private void Show(int speed)
        {
            var step = Array.IndexOf(GameDynamics.Speeds, speed);
            for (var i = 0; i < _speeds.Length; i++)
            {
                _speeds[i].EnableInClassList("chosen", i == step);
                _speeds[i].Q<TimeSign>().MarkDirtyRepaint();
            }
            _sign.Triangles = step + 1;
            _toggle.Value = $"{speed}×";
        }
    }
}
