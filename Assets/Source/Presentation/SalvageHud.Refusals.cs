using System;
using Shared.Press;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class SalvageHud
    {
        private ScreenToast _toast;
        private ReasonLink<FlightRefusal> _why;
        private Pulse _cargoBeat;
        private Pulse _statusBeat;
        private FlightRefusal? _statusReason;

        private void SetUpRefusals(VisualElement commands, VisualElement resources)
        {
            var area = commands.Q<SafeArea>();
            var money = resources.Q("resources-panel");
            _toast = new ScreenToast(area, money, commands.Q("simulation-panel"),
                _orbitPanel, _selection, commands.Q("message-panel"), commands.Q("messages"), commands.Q("fleet-panel"), commands.Q("refusal"))
            {
                SideRoom = () => ReceiptRoom(area, money),
                YieldReceipt = () => TightPhone(area) && _messages.YieldReceipt(),
                ReceiptLeaving = () => _messages.ReceiptLeaving
            };
            _messages.Toast = _toast;
            _why = new ReasonLink<FlightRefusal>(_toast);

            _lowFuel = MeterPulse(_fuel.Q<Label>("fuel-label"), _fill, _fuel.Q("tank"));
            // The sun only grows: a lighter yellow would come close to white.
            _lowEnergy = MeterPulse(_energy.Q<Label>("energy-label"), _energyFill, _energy.Q("eclipse"));
            _cargoBeat = MeterPulse(_selection.Q<Label>("cargo-label"), _cargoFill);
            _statusBeat = new Pulse(_status.parent).AddPlate(_status.parent.Q("status-beat"));

            _why.Speaks(FlightRefusal.Busy, _status, () => BeatStatus(FlightRefusal.Busy), SaysBusy);
            _why.Speaks(FlightRefusal.NoBuyer, _status, () => BeatStatus(FlightRefusal.NoBuyer), () => StateLine() == "hud.noBuyer");
            _why.Speaks(FlightRefusal.NoFuelRoute, _status, () => BeatStatus(FlightRefusal.NoFuelRoute),
                () => StateLine() == "hud.noFuelRoute");
            _why.Speaks(FlightRefusal.NoEnergy, _energy, _lowEnergy.Answer, () => _bridge.EnergyPercent == 0);
            _why.Speaks(FlightRefusal.Empty, _cargoFill.parent.parent, _cargoBeat.Answer, () => _bridge.Cargo.Count == 0);
        }

        private void DisposeRefusals()
        {
            _toast.Dispose();
            _lowFuel.Dispose();
            _lowEnergy.Dispose();
            _cargoBeat.Dispose();
            _statusBeat.Dispose();
        }

        private (Rect Space, Rect? Ship, bool TwoLines)? ReceiptRoom(VisualElement area, VisualElement money)
        {
            if (!_messages.HasReceipt || !TightPhone(area) || _flight == null)
            {
                return null;
            }
            var receipt = _messages.Receipt;
            var cash = money.worldBound;
            // Leave a physical sliver at the edges when the layout rounds to pixels.
            var top = cash.yMax + 0.25f;
            var bottom = receipt.Shown ? receipt.worldBound.yMin : _selection.worldBound.yMin;
            var right = ReasonLink.Visible(_orbitPanel) ? _orbitPanel.worldBound.xMin : area.worldBound.center.x;
            var space = Rect.MinMaxRect(area.worldBound.xMin + 8, top, right - 1, bottom - 0.25f);
            return (space, _flight.ShipBounds(area), receipt.Shown);
        }

        private static bool TightPhone(VisualElement area)
        {
            return UiSize.TouchDpi > 0 && UiSize.Percent == 130 && area.ClassListContains("narrow");
        }

        private static Pulse MeterPulse(Label label, VisualElement fill, VisualElement tint = null)
        {
            var bar = fill.parent;
            return new Pulse(bar.parent)
                .AddCaption(label.parent, label, bar, tint)
                .Add(bar, 0.16f, 0.26f, tint != null ? fill : null, bar: true, forced: 0.4f);
        }

        private bool SaysBusy()
        {
            return StateLine() is "hud.search" or "hud.wait" or "hud.collecting" or "hud.buyer" or
                "hud.matching" or "hud.depot" or "hud.refueling";
        }

        private void BeatStatus(FlightRefusal reason)
        {
            _statusReason = reason;
            _statusBeat.Answer();
        }

        private void FollowStatusBeat(CollectionPhase phase)
        {
            if (_statusReason == null)
            {
                return;
            }
            var current = phase switch
            {
                CollectionPhase.NoBuyer => FlightRefusal.NoBuyer,
                CollectionPhase.NoFuelRoute => FlightRefusal.NoFuelRoute,
                _ => _bridge.Busy ? FlightRefusal.Busy : (FlightRefusal?)null
            };
            if (_statusReason != current || !_statusBeat.Moving)
            {
                ResetStatusBeat();
            }
        }

        private void ResetStatusBeat()
        {
            _statusReason = null;
            _statusBeat.Meet();
        }

        private void ExplainLocked(VisualElement control, PressSource _)
        {
            if (control == _collect)
            {
                ExplainOrder(_collect, OrderAction.Collect);
            }
            else if (control == _sell)
            {
                ExplainOrder(_sell, OrderAction.Sell);
            }
            else if (control == _refit)
            {
                ExplainOrder(_refit, OrderAction.Refit);
            }
            else if (_fleet.Refuses(control))
            {
                ExplainOffer(_fleet.Offer);
            }
        }

        // Why there is not one more ship like this one.
        private void ExplainOffer(Button button)
        {
            if (OfferReason() is not { } reason)
            {
                return;
            }
            var ship = _bridge.Selected;
            Explain(button, reason, () => _bridge.Selected == ship && ReasonLink.Visible(button) && OfferReason() == reason);
        }

        // None while one is being built, which the tile shows by itself.
        private FlightRefusal? OfferReason()
        {
            return _bridge.Buying ? null : _bridge.AgainBlock switch
            {
                Refusal.Money => FlightRefusal.Money,
                Refusal.FleetFull => FlightRefusal.FleetFull,
                Refusal.NoYard => FlightRefusal.NoBerth,
                _ => null
            };
        }

        private void ExplainOrder(Button button, OrderAction action)
        {
            if (OrderReason(action) is not { } reason)
            {
                return;
            }
            var ship = _bridge.Selected;
            Explain(button, reason, () => _bridge.Selected == ship && !button.enabledSelf &&
                ReasonLink.Visible(button) && OrderReason(action) == reason);
        }

        private FlightRefusal? OrderReason(OrderAction action)
        {
            if (!_bridge.TryOrderBlock(action, out var block, out var phase) || block == OrderBlock.None)
            {
                return null;
            }
            return (block, phase) switch
            {
                (OrderBlock.Empty, _) => FlightRefusal.Empty,
                (OrderBlock.NoEnergy, _) => FlightRefusal.NoEnergy,
                (_, CollectionPhase.NoBuyer) => FlightRefusal.NoBuyer,
                (_, CollectionPhase.NoFuelRoute) => FlightRefusal.NoFuelRoute,
                _ => FlightRefusal.Busy
            };
        }

        private void Explain(Button button, FlightRefusal reason, Func<bool> stillTrue)
        {
            var (level, words) = reason switch
            {
                FlightRefusal.Busy => (MessageLevel.Info, _text.Get("hud.orderBusy")),
                FlightRefusal.Empty => (MessageLevel.Info, _text.Get("hud.orderEmpty")),
                FlightRefusal.NoEnergy => (MessageLevel.Warning, _text.Get("hud.orderBattery")),
                FlightRefusal.NoBuyer => (MessageLevel.Error, Retry("hud.noBuyer")),
                FlightRefusal.Money => (MessageLevel.Error, _text.Get("tip.refusedMoney")),
                FlightRefusal.FleetFull => (MessageLevel.Error, _text.Get("tip.refusedFull")),
                FlightRefusal.NoBerth => (MessageLevel.Error, _text.Get("tip.refusedYard")),
                _ => (MessageLevel.Error, Retry("hud.noFuelRoute"))
            };
            GameSound.Act(GameSound.Book?.Refuse);
            _why.Explain(button, reason, level, words, stillTrue);
        }

        private string Retry(string state)
        {
            return _text.Format("hud.orderRetries", "reason", _text.Get(state));
        }

        private enum FlightRefusal : byte
        {
            Busy,
            Empty,
            NoEnergy,
            NoBuyer,
            NoFuelRoute,
            Money,
            FleetFull,
            NoBerth
        }
    }
}
