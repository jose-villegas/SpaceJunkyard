using System;
using Shared.Press;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    internal sealed partial class SalvageHud
    {
        private const string NeedHabitat = "hud.needHabitat";
        private const string EmptyForRefit = "hud.emptyForRefit";
        private const string RefitDesign = "hud.refitDesign";

        private ScreenToast _toast;
        private ReasonLink<FlightRefusal> _why;
        private Pulse _statusBeat;
        private FlightRefusal? _statusReason;

        private void SetUpRefusals(VisualElement commands, VisualElement resources)
        {
            var area = commands.Q<SafeArea>();
            var money = resources.Q("resources-panel");
            _toast = new ScreenToast(area, money, commands.Q("simulation-panel"),
                _orbitPanel, _selection, _frame.Head.Panel, commands.Q("message-panel"), commands.Q("messages"), commands.Q("fleet-panel"), commands.Q("refusal"))
            {
                SideRoom = () => ReceiptRoom(area, money),
                YieldReceipt = () => TightPhone(area) && _messages.YieldReceipt(),
                ReceiptLeaving = () => _messages.ReceiptLeaving
            };
            _messages.Toast = _toast;
            _why = new ReasonLink<FlightRefusal>(_toast);
            _frame.List.Closed += LeaveReasons;

            _statusBeat = new Pulse(_frame.Head.State).AddPlate(_frame.Head.Plate);

            _why.Speaks(FlightRefusal.Busy, _frame.Head.State, () => BeatStatus(FlightRefusal.Busy), SaysBusy);
        }

        // What an arrow said was about a row that is gone. Anything else has nothing to do with the list.
        private void LeaveReasons(bool sent)
        {
            _toast.TakeBack(_frame.List);
        }

        private void DisposeRefusals()
        {
            _frame.List.Closed -= LeaveReasons;
            _toast.Dispose();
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
            var bottom = receipt.Shown ? receipt.worldBound.yMin
                : ReasonLink.Visible(_frame.Head.Panel) ? _frame.Head.Panel.worldBound.yMin : _selection.worldBound.yMin;
            var right = ReasonLink.Visible(_orbitPanel) ? _orbitPanel.worldBound.xMin : area.worldBound.center.x;
            var space = Rect.MinMaxRect(area.worldBound.xMin + 8, top, right - 1, bottom - 0.25f);
            return (space, _flight.ShipBounds(area), receipt.Shown);
        }

        private static bool TightPhone(VisualElement area)
        {
            return UiSize.TouchDpi > 0 && UiSize.Percent == 130 && area.ClassListContains("narrow");
        }

        private bool SaysBusy()
        {
            return StateLine() is { } word && word == FleetShip.Work(_doing.Phase, _doing.Flying, _bridge.Work).Word;
        }

        private void BeatStatus(FlightRefusal reason)
        {
            _statusReason = reason;
            _statusBeat.Answer();
        }

        private void FollowStatusBeat()
        {
            if (_statusReason == null)
            {
                return;
            }
            if (!_bridge.Busy || !_statusBeat.Moving)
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
            var action = _frame.Commands.OrderOf(control);
            if (action != OrderAction.None)
            {
                ExplainOrder(_frame.Commands.Button(action), action);
            }
            else if (!_frame.List.Explain(control) && _fleet.Refuses(control))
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
            return _bridge.TryOrderBlock(action, out var block) ? Reason(block) : null;
        }

        private static FlightRefusal? Reason(OrderBlock block)
        {
            return block switch
            {
                OrderBlock.None => null,
                OrderBlock.Empty => FlightRefusal.Empty,
                OrderBlock.HoldFull => FlightRefusal.HoldFull,
                OrderBlock.TankFull => FlightRefusal.TankFull,
                OrderBlock.NoEnergy => FlightRefusal.NoEnergy,
                OrderBlock.Unfit => FlightRefusal.Unfit,
                OrderBlock.NeedHabitat => FlightRefusal.NeedHabitat,
                OrderBlock.HoldNotEmpty => FlightRefusal.HoldNotEmpty,
                OrderBlock.NoDesign => FlightRefusal.NoDesign,
                _ => FlightRefusal.Busy
            };
        }

        // Why the ship does not go there. Something about the ship comes first, as no other place would help. An offer that only
        // changed under the finger speaks for itself: the row has the new one.
        private void ExplainPlace(Button button, PlaceRow row)
        {
            var (ship, purpose) = (_bridge.Selected, _frame.List.Purpose);
            var about = Reason(row.Order);
            var reason = about ?? row.Block switch
            {
                PlaceBlock.None => null,
                PlaceBlock.LowFuel or PlaceBlock.TooFar => FlightRefusal.Fuel,
                PlaceBlock.NoDepot => FlightRefusal.NoDepot,
                _ => (FlightRefusal?)FlightRefusal.Closed
            };
            if (reason is not { } why)
            {
                GameSound.Act(GameSound.Book?.Refuse);
                return;
            }
            // The fuel for both ways in one figure, as in the row. To a depot there is only one.
            var words = why != FlightRefusal.Fuel ? null :
                $"{_text.Get("hud.fuel")} · {(purpose == OrderAction.Refuel ? "" : _text.Get("hud.onward") + ": ")}{row.Fuel}%";
            Explain(button, why, () => _bridge.Selected == ship && _frame.List.Shown && !button.enabledSelf && ReasonLink.Visible(button), words, _frame.List);
        }

        private void Explain(Button button, FlightRefusal reason, Func<bool> stillTrue, string words = null, object owner = null)
        {
            GameSound.Act(GameSound.Book?.Refuse);
            var (level, key) = Words(reason);
            _why.Explain(button, reason, level, words ?? _text.Get(key), stillTrue, owner);
        }

        private static (MessageLevel Level, string Key) Words(FlightRefusal reason)
        {
            return reason switch
            {
                FlightRefusal.Busy => (MessageLevel.Info, "hud.orderBusy"),
                FlightRefusal.Empty => (MessageLevel.Info, "hud.orderEmpty"),
                FlightRefusal.HoldFull => (MessageLevel.Info, "hud.orderFull"),
                FlightRefusal.TankFull => (MessageLevel.Info, "hud.tankFull"),
                FlightRefusal.NeedHabitat => (MessageLevel.Info, NeedHabitat),
                FlightRefusal.HoldNotEmpty => (MessageLevel.Info, EmptyForRefit),
                FlightRefusal.NoDesign => (MessageLevel.Info, RefitDesign),
                FlightRefusal.Fuel => (MessageLevel.Error, "hud.fuel"),
                FlightRefusal.NoDepot => (MessageLevel.Error, "hud.noDepot"),
                FlightRefusal.Closed => (MessageLevel.Error, "hud.closed"),
                FlightRefusal.Unfit => (MessageLevel.Error, "hud.unfit"),
                FlightRefusal.Money => (MessageLevel.Error, "tip.refusedMoney"),
                FlightRefusal.FleetFull => (MessageLevel.Error, "tip.refusedFull"),
                FlightRefusal.NoBerth => (MessageLevel.Error, "tip.refusedYard"),
                _ => (MessageLevel.Warning, "hud.orderBattery")
            };
        }

        private enum FlightRefusal : byte
        {
            Busy,
            Empty,
            HoldFull,
            TankFull,
            NeedHabitat,
            HoldNotEmpty,
            NoDesign,
            Fuel,
            NoDepot,
            Closed,
            Unfit,
            NoEnergy,
            Money,
            FleetFull,
            NoBerth
        }
    }
}
