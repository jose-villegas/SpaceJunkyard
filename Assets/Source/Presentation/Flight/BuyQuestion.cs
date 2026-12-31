using System;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // Asks before the game spends money on one more ship like the one in view. The game goes on meanwhile, so it follows the
    // money and the price, and leaves when that ship can no longer be bought.
    internal sealed class BuyQuestion : IDisposable
    {
        private readonly SalvageHudSystem _bridge;
        private readonly Question _question;
        private ILocalizer _text;
        private Entity _ship;
        private int _price;

        internal event Action<bool> Covers
        {
            add => _question.Covers += value;
            remove => _question.Covers -= value;
        }

        private bool Offered => _bridge.CanBuyAgain && !_bridge.Buying && _bridge.Cash >= _bridge.AgainPrice;

        internal BuyQuestion(VisualElement root, SalvageHudSystem bridge)
        {
            _bridge = bridge;
            _question = new Question(root);
            _bridge.FleetChanged += Follow;
            _bridge.CashChanged += Follow;
        }

        public void Dispose()
        {
            _bridge.FleetChanged -= Follow;
            _bridge.CashChanged -= Follow;
            _question.Dispose();
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            _question.Refresh(text.Language);
        }

        internal void Ask(Button source)
        {
            if (_question.IsOpen || !Offered)
            {
                return;
            }
            (_ship, _price) = (_bridge.Selected, _bridge.AgainPrice);
            _question.Ask(source, Say, () => _bridge.BuyAgain(_price));
        }

        private QuestionText Say()
        {
            return new QuestionText
            {
                Level = MessageLevel.Info,
                Title = name => _text.Format("fleet.buyAsk", "name", name),
                // The new ship gets a number of its own.
                Name = _bridge.ModelNameOf(_ship),
                Reason = _text.Format("fleet.buyLeaves", "n", _bridge.Cash - _price),
                Do = _text.Format("fleet.buy", "n", _price),
                Role = ButtonRole.Trade,
                Sign = Question.Coins
            };
        }

        private void Follow(long cash)
        {
            Follow();
        }

        private void Follow()
        {
            if (!_question.IsOpen)
            {
                return;
            }
            if (!Offered || _bridge.Selected != _ship)
            {
                _question.Close();
                return;
            }
            if (_price != _bridge.AgainPrice)
            {
                _price = _bridge.AgainPrice;
                _question.Settle();
            }
            _question.Refresh();
        }
    }
}
