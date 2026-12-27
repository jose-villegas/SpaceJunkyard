using Shared.Press;
using SpaceJunkyard.World.Garbage;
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
        private IVisualElementScheduledItem _afterReceipt;
        private (MessageLevel Level, string Words) _waitingToast;

        private void SetUpRefusals(VisualElement commands, VisualElement resources)
        {
            var area = commands.Q<SafeArea>();
            var money = resources.Q("resources-panel");
            _toast = new ScreenToast(area, money, commands.Q("simulation-panel"),
                _orbitPanel, _selection, commands.Q("message-panel"), commands.Q("messages"), commands.Q("fleet-panel"))
            {
                SideRoom = () => ReceiptRoom(area, money),
                Crowded = AnswerAfterReceipt,
                ReplaceWaiting = ReplaceWaiting
            };
            _afterReceipt = commands.schedule.Execute(AfterReceipt).Every(0);
            _afterReceipt.Pause();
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
            _afterReceipt.Pause();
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

        private bool AnswerAfterReceipt(MessageLevel level, string words)
        {
            if (!TightPhone(_selection.parent) || !_messages.YieldReceipt())
            {
                return false;
            }
            _waitingToast = (level, words);
            _afterReceipt.Resume();
            return true;
        }

        private bool ReplaceWaiting(MessageLevel level, string words)
        {
            if (!_afterReceipt.isActive)
            {
                return false;
            }
            _waitingToast = (level, words);
            return true;
        }

        private void AfterReceipt()
        {
            if (_messages.Receipt.Shown)
            {
                _afterReceipt.Pause();
                return;
            }
            if (_messages.Receipt.Running)
            {
                return;
            }
            _afterReceipt.Pause();
            _toast.Say(_waitingToast.Level, _waitingToast.Words);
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
        }

        private void ExplainOrder(Button button, OrderAction action)
        {
            if (!_bridge.TryOrderBlock(action, out var block, out var phase) || block == OrderBlock.None)
            {
                return;
            }
            var reason = (block, phase) switch
            {
                (OrderBlock.Empty, _) => FlightRefusal.Empty,
                (OrderBlock.NoEnergy, _) => FlightRefusal.NoEnergy,
                (_, CollectionPhase.NoBuyer) => FlightRefusal.NoBuyer,
                (_, CollectionPhase.NoFuelRoute) => FlightRefusal.NoFuelRoute,
                _ => FlightRefusal.Busy
            };
            Explain(button, reason);
        }

        private void Explain(Button button, FlightRefusal reason)
        {
            var (level, words) = reason switch
            {
                FlightRefusal.Busy => (MessageLevel.Info, _text.Get("hud.orderBusy")),
                FlightRefusal.Empty => (MessageLevel.Info, _text.Get("hud.orderEmpty")),
                FlightRefusal.NoEnergy => (MessageLevel.Warning, _text.Get("hud.orderBattery")),
                FlightRefusal.NoBuyer => (MessageLevel.Error, Retry("hud.noBuyer")),
                _ => (MessageLevel.Error, Retry("hud.noFuelRoute"))
            };
            GameSound.Act(GameSound.Book?.Refuse);
            _why.Explain(button, reason, level, words);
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
            NoFuelRoute
        }
    }
}
