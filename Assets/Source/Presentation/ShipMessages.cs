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
        private readonly Func<string> _stateLine;
        private ILocalizer _text;
        private Entity _ship;
        private Entity _ordered;
        private int _sale;
        // The key of what the state line said last, or null while it was out of sight.
        private string _said;
        private bool _stale;
        // Its battery is empty and stops it. FleetShip.Empty has the rule, for the badge and the state line as well.
        private bool _stopped;
        // The last sale of a ship in view, and until when it is news.
        private (Entity Ship, int Number, double Until) _receipt;

        internal MessageList List { get; }
        internal bool HasReceipt => _paid.Counts;
        internal PopUp Receipt => _paid.View;
        internal bool ReceiptLeaving => !Receipt.Shown && (Receipt.Running || _paid.Place.layout.height > 0.5f);

        internal ShipMessages(MessageList list, SalvageHudSystem bridge, Func<string> stateLine)
        {
            List = list;
            _bridge = bridge;
            _stateLine = stateLine;
            _stuck = list.Add();
            _empty = list.Add();
            _paid = list.Add(receipt: true);
            _stuck.Elsewhere = () => _stateLine() == StuckKey(_bridge.Phase);
            _empty.Elsewhere = () => _stateLine() == "hud.noEnergy";
        }

        public void Dispose()
        {
            List.Dispose();
        }

        internal bool YieldReceipt()
        {
            if (_stuck.Shown || _empty.Shown || !ReasonLink.Visible(Receipt) || !_paid.YieldReceipt())
            {
                return false;
            }
            _receipt.Until = double.PositiveInfinity;
            return true;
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

        // Every frame, once the state line is up to date.
        internal void Follow(bool stopped)
        {
            var said = _stateLine();
            if (_stale || said != _said || stopped != _stopped)
            {
                _stale = false;
                _said = said;
                _stopped = stopped;
                Show();
            }
        }

        // With the state line out of sight, what it said before is no news.
        private bool IsSaid(MessageList.Line line, int reason, string key)
        {
            return _said == key || _said == null && line.IsQuiet(reason);
        }

        // The player goes to another ship. What was read or sent away does not come back with this one, and the rest only for
        // as long as it would still have been there.
        private void KeepReceipt()
        {
            if (_receipt.Ship != _ship)
            {
                return;
            }
            if (!_paid.Counts)
            {
                _receipt = default;
            }
            else if (_paid.Shown)
            {
                _receipt.Until = Time.realtimeSinceStartupAsDouble + _paid.SecondsLeft;
            }
        }

        private static string StuckKey(CollectionPhase phase)
        {
            return phase == CollectionPhase.NoBuyer ? "hud.noBuyer" : "hud.noFuelRoute";
        }

        private void Show()
        {
            var sale = _bridge.Sale;
            if (_ship != _bridge.Selected)
            {
                KeepReceipt();
                _ship = _bridge.Selected;
                _sale = sale.Number;
                List.Forget();
                // Without the lines of the last ship there may be room for the state line again.
                _said = _stateLine();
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
            if (_stopped)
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
                var key = StuckKey(phase);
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
