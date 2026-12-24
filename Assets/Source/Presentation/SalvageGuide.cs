using System;
using Shared.Localization;
using Shared.Odometer;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal enum Tip
    {
        None,
        Collect,
        Sell,
        Buyer,
        Paid,
        Refitted,
        Refused,
        Charge
    }

    // One short line above the selected ship: what to do next, what it waits for, what a habitat paid, what a refit
    // changed, or that a purchase came to nothing.
    internal sealed class SalvageGuide : IDisposable
    {
        // Real time, so fast-forward cannot skip the receipt of a ship that leaves straight away.
        private const long ReceiptMilliseconds = 6000;

        private readonly SalvageHudSystem _bridge;
        private readonly VisualElement _panel;
        private readonly Label _message;
        private readonly Label _amount;
        private readonly NumberDrum _paid;
        private readonly IVisualElementScheduledItem _receiptTimer;
        private readonly IVisualElementScheduledItem _refusalTimer;
        private ILocalizer _text;
        private Entity _ship;
        private int _sale;
        private bool _fresh;
        private Refusal _refusal;

        internal Tip Shown { get; private set; }

        internal SalvageGuide(VisualElement panel, SalvageHudSystem bridge)
        {
            _bridge = bridge;
            _panel = panel;
            _message = panel.Q<Label>("tip-message");
            _amount = panel.Q<Label>("tip-amount");
            _paid = new NumberDrum(_amount);
            _receiptTimer = panel.schedule.Execute(ForgetReceipt);
            _receiptTimer.Pause();
            _refusalTimer = panel.schedule.Execute(ForgetRefusal);
            _refusalTimer.Pause();
        }

        public void Dispose()
        {
            _receiptTimer.Pause();
            _refusalTimer.Pause();
            _paid.Dispose();
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            Refresh();
        }

        // The habitat did not build another ship.
        internal void Refuse(Refusal reason)
        {
            _refusal = reason;
            _receiptTimer.Pause();
            _refusalTimer.ExecuteLater(ReceiptMilliseconds);
            Refresh();
        }

        internal void Refresh()
        {
            var sale = _bridge.Sale;
            if (_ship != _bridge.Selected)
            {
                _ship = _bridge.Selected;
                _fresh = false;
            }
            else if (sale.Number != _sale)
            {
                _fresh = true;
                // A refusal keeps its time. The receipt comes after it.
                if (_refusal == Refusal.None)
                {
                    _receiptTimer.ExecuteLater(ReceiptMilliseconds);
                }
            }
            _sale = sale.Number;
            Shown = Choose();
            _panel.style.display = Shown == Tip.None ? DisplayStyle.None : DisplayStyle.Flex;
            _panel.EnableInClassList("paid", Shown == Tip.Paid);
            _panel.EnableInClassList("error", Shown == Tip.Refused);
            _amount.style.display = Shown == Tip.Paid ? DisplayStyle.Flex : DisplayStyle.None;
            _message.text = Write(sale);
            if (Shown == Tip.Paid)
            {
                _paid.Show($"+${sale.Paid}");
            }
        }

        private void ForgetReceipt()
        {
            _fresh = false;
            Refresh();
        }

        private void ForgetRefusal()
        {
            _refusal = Refusal.None;
            if (_fresh)
            {
                _receiptTimer.ExecuteLater(ReceiptMilliseconds);
            }
            Refresh();
        }

        private Tip Choose()
        {
            if (_bridge.Selected == Entity.Null)
            {
                return Tip.None;
            }
            if (_refusal != Refusal.None)
            {
                return Tip.Refused;
            }
            // The receipt first: a ship that returns to its pocket may be short of energy the moment it is paid.
            if (_bridge.LowBattery && !_fresh)
            {
                return Tip.Charge;
            }
            if (_bridge.Refitted)
            {
                return Tip.Refitted;
            }
            if (_bridge.Sale.Number > 0)
            {
                return _fresh || _bridge.Berthed ? Tip.Paid : Tip.None;
            }
            if (_bridge.Phase == CollectionPhase.FlyingToBuyer)
            {
                return Tip.Buyer;
            }
            return _bridge.CanSell ? Tip.Sell : _bridge.CanCollect ? Tip.Collect : Tip.None;
        }

        private string Write(in CargoSale sale)
        {
            switch (Shown)
            {
                case Tip.None:
                    return "";
                case Tip.Paid:
                    var sold = _text.Format("tip.paid", "n", sale.Cells);
                    return _bridge.CanRefit ? $"{sold}\n{_text.Get("tip.refit")}" : sold;
                case Tip.Refused:
                    return _text.Get(_refusal switch
                    {
                        Refusal.Money => "tip.refusedMoney",
                        Refusal.FleetFull => "tip.refusedFull",
                        Refusal.NoYard => "tip.refusedYard",
                        _ => "tip.refused"
                    });
                case Tip.Refitted:
                    return Compare();
                default:
                    return _text.Get("tip." + Shown.ToString().ToLowerInvariant());
            }
        }

        private string Compare()
        {
            var before = _bridge.Before;
            var cargo = Change("hud.cargo", $"{before.CargoCapacity}", $"{_bridge.Cargo.Capacity}");
            var flights = Change("yard.flights", _text.Flights(before.FlightsPerRefuel), _text.Flights(_bridge.FlightsPerRefuel));
            return cargo.Length > 0 && flights.Length > 0 ? $"{cargo}\n{flights}" : cargo + flights;
        }

        private string Change(string label, string before, string after)
        {
            return before == after ? "" : $"{_text.Get(label)}  {before} -> {after}";
        }
    }
}
