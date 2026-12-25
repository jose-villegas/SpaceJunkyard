using System;
using Shared.Localization;
using SpaceJunkyard.World.Ships;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Steps through the player's ships and buys one more like the one in view.
    internal sealed class FleetControls : IDisposable
    {
        private readonly SalvageHudSystem _bridge;
        private readonly VisualElement _panel;
        private readonly Button _previous;
        private readonly Button _next;
        private readonly PanelBadge _help;
        private readonly Button _again;
        private readonly Label _words;
        private readonly Label _price;
        private readonly WaitingDots _buying;
        private readonly SalvageGuide _guide;

        internal FleetControls(VisualElement root, SalvageHudSystem bridge, SalvageGuide guide)
        {
            _bridge = bridge;
            _guide = guide;
            _panel = root.Q("selection-panel");
            _previous = _panel.Q<Button>("previous-ship");
            _next = _panel.Q<Button>("next-ship");
            _help = _next.Q<PanelBadge>("help");
            _again = root.Q<Button>("again");
            _words = _again.Q<Label>("again-words");
            _price = _again.Q<Label>("again-price");
            _buying = _again.Q<WaitingDots>("again-buying");
            _previous.clicked += ShowPrevious;
            _next.clicked += ShowNext;
            _again.clicked += Buy;
            _bridge.FleetChanged += Refresh;
            _bridge.Bought += Answer;
            Refresh();
        }

        public void Dispose()
        {
            _previous.clicked -= ShowPrevious;
            _next.clicked -= ShowNext;
            _again.clicked -= Buy;
            _bridge.FleetChanged -= Refresh;
            _bridge.Bought -= Answer;
        }

        internal void Translate(ILocalizer text)
        {
            _again.tooltip = _words.text = text.Get("hud.again");
            _previous.tooltip = _next.tooltip = text.Get("hud.switchShip");
        }

        private void Refresh()
        {
            _panel.EnableInClassList("fleet", _bridge.Ships > 1);
            _help.Show(_bridge.HelpElsewhere ? MessageLevel.Warning : null);
            var offered = _bridge.AgainPrice > 0;
            _again.style.display = offered ? DisplayStyle.Flex : DisplayStyle.None;
            _again.SetEnabled(offered && !_bridge.Buying);
            _price.text = $"${_bridge.AgainPrice}";
            _price.EnableInClassList("buying", _bridge.Buying);
            _buying.Waiting = _bridge.Buying;
        }

        private void ShowPrevious()
        {
            _bridge.ShowShip(-1);
        }

        private void ShowNext()
        {
            _bridge.ShowShip(1);
        }

        private void Buy()
        {
            _bridge.BuyAgain();
        }

        private void Answer(Refusal reason)
        {
            var accepted = reason == Refusal.None;
            GameSound.Play(accepted ? GameSound.Book.Launch : GameSound.Book.Refuse);
            if (!accepted)
            {
                ClayTouch.Refuse();
                _guide.Refuse(reason);
            }
            Refresh();
        }
    }
}
