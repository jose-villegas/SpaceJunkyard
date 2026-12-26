using System;
using Shared.Localization;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // What there is to say about the ship in view: why its order is stuck, that its battery is empty, and what a habitat
    // paid. The list decides how it is shown. What the state line on the ship's panel already says only counts on the icon.
    internal sealed class ShipMessages : IDisposable
    {
        private readonly SalvageHudSystem _bridge;
        private readonly MessageList.Line _stuck;
        private readonly MessageList.Line _empty;
        private readonly MessageList.Line _paid;
        private ILocalizer _text;
        private Entity _ship;
        private Entity _ordered;
        private int _sale;
        // The key of what the state line says, or null while it is out of sight.
        private string _said;
        private bool _stale;
        // The last sale of a ship in view, and until when it is news.
        private (Entity Ship, int Number, double Until) _receipt;

        internal MessageList List { get; }

        internal ShipMessages(MessageList list, SalvageHudSystem bridge)
        {
            List = list;
            _bridge = bridge;
            _stuck = list.Add();
            _empty = list.Add();
            _paid = list.Add();
            // Read and sent away, it does not come back with its ship.
            _paid.SentAway += () => _receipt = default;
        }

        public void Dispose()
        {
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

        // Something about the ship is new. It shows once the state line is up to date as well.
        internal void Refresh()
        {
            _stale = true;
        }

        // Every frame, with what the state line says now.
        internal void Follow(string said)
        {
            if (_stale || said != _said)
            {
                _stale = false;
                _said = said;
                Show();
            }
        }

        // With the state line out of sight, what it said before is no news.
        private bool IsSaid(MessageList.Line line, int reason, string key)
        {
            return _said == key || _said == null && line.IsQuiet(reason);
        }

        private void Show()
        {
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
            var paid = $"<money><coins/>+${sale.Paid}</money>";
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
                _empty.Tell(1, MessageLevel.Warning, _text.Get("hud.noEnergy"), quiet: IsSaid(_empty, 1, "hud.noEnergy"));
            }
            else
            {
                _empty.End();
            }
            var phase = _bridge.Phase;
            if (phase is CollectionPhase.NoFuelRoute or CollectionPhase.NoBuyer)
            {
                var key = phase == CollectionPhase.NoBuyer ? "hud.noBuyer" : "hud.noFuelRoute";
                _stuck.Tell((int)phase, MessageLevel.Error, _text.Get(key), answer: _ordered == _ship,
                    quiet: IsSaid(_stuck, (int)phase, key));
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
    }
}
