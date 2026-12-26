using System;
using Shared.Localization;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // What there is to say about the ship in view: why its order is stuck, that its battery is empty, and what a habitat
    // paid. Also that the game cannot save itself. The list decides how it is shown.
    internal sealed class ShipMessages : IDisposable
    {
        private readonly SalvageHudSystem _bridge;
        private readonly AutoSaveSystem _saving;
        private readonly MessageList.Line _stuck;
        private readonly MessageList.Line _unsaved;
        private readonly MessageList.Line _empty;
        private readonly MessageList.Line _paid;
        private ILocalizer _text;
        private Entity _ship;
        private Entity _ordered;
        private int _sale;
        // The last sale of a ship in view, and until when it is news.
        private (Entity Ship, int Number, double Until) _receipt;
        private bool _covered;

        internal MessageList List { get; }

        // Nobody sees the flight. What is over before it comes back is never said.
        internal bool Covered
        {
            set
            {
                _covered = value;
                TellSaving();
            }
        }

        internal ShipMessages(MessageList list, SalvageHudSystem bridge, AutoSaveSystem saving)
        {
            List = list;
            _bridge = bridge;
            _saving = saving;
            _stuck = list.Add();
            _unsaved = list.Add(true);
            _empty = list.Add();
            _paid = list.Add();
            _saving.FailingChanged += TellSaving;
        }

        public void Dispose()
        {
            _saving.FailingChanged -= TellSaving;
            List.Dispose();
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            Refresh();
        }

        // The player just gave the ship an order. If it cannot be carried out, the player hears why.
        internal void AwaitAnswer()
        {
            _ordered = _bridge.Selected;
        }

        internal void Refresh()
        {
            TellSaving();
            var sale = _bridge.Sale;
            if (_ship != _bridge.Selected)
            {
                _ship = _bridge.Selected;
                _sale = sale.Number;
                List.Forget();
                if (Time.realtimeSinceStartupAsDouble >= _receipt.Until)
                {
                    _receipt = default;
                }
            }
            var words = _text.Format("tip.paid", "n", sale.Cells);
            var paid = $"+${sale.Paid}";
            if (_sale != sale.Number)
            {
                _sale = sale.Number;
                _receipt = (_ship, _sale, Time.realtimeSinceStartupAsDouble + MessageTime.Seconds(MessageLevel.Info, words + paid, false));
            }
            if (_ship == Entity.Null)
            {
                return;
            }
            if (_receipt.Ship == _ship && _receipt.Number == _sale && _bridge.Paid && sale.Cells > 0)
            {
                _paid.Tell(_sale, MessageLevel.Info, words, paid, true);
            }
            else
            {
                _paid.End();
            }
            if (_bridge.EnergyPercent == 0)
            {
                _empty.Tell(1, MessageLevel.Warning, _text.Get("hud.noEnergy"));
            }
            else
            {
                _empty.End();
            }
            var phase = _bridge.Phase;
            if (phase is CollectionPhase.NoFuelRoute or CollectionPhase.NoBuyer)
            {
                _stuck.Tell((int)phase, MessageLevel.Error, _text.Get(phase == CollectionPhase.NoBuyer ? "hud.noBuyer" : "hud.noFuelRoute"),
                    answer: _ordered == _ship);
            }
            else
            {
                _stuck.End();
            }
            // Under way, or stuck later on, is no answer any more.
            if (phase != CollectionPhase.Idle)
            {
                _ordered = Entity.Null;
            }
        }

        private void TellSaving()
        {
            if (!_saving.Failing)
            {
                _unsaved.End();
            }
            else if (!_covered)
            {
                _unsaved.Tell(1, MessageLevel.Warning, _text.Get("hud.cannotSave"));
            }
        }
    }
}
