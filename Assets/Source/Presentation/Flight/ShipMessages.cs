using System;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Messages;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Flight
{
    // What there is to say about the ship in view: that its battery is empty, and what a habitat paid. Also that the game
    // cannot save itself. The list decides how it is shown. What the state line on the ship's panel already says only counts
    // on the icon.
    internal sealed class ShipMessages : IDisposable
    {
        // Each try measures the words, so not in every frame.
        private const double TrySeconds = 0.25;
        private const string CannotSave = "hud.cannotSave";

        private readonly SalvageHudSystem _bridge;
        private readonly AutoSaveSystem _saving;
        private readonly MessageList.Line _unsaved;
        private readonly MessageList.Line _empty;
        private readonly MessageList.Line _paid;
        private readonly Func<string> _stateLine;
        private ILocalizer _text;
        private Entity _ship;
        private int _sale;
        // The key of what the state line said last, or null while it was out of sight.
        private string _said;
        private bool _stale;
        // Its battery is empty and stops it. FleetShip.Empty has the rule, for the badge and the state line as well.
        private bool _stopped;
        // The last sale of a ship in view, and until when it is news.
        private (Entity Ship, int Number, double Until) _receipt;
        private bool _covered;
        // It cannot save, and nobody has read so yet.
        private bool _unheard;
        private string _savingWarning;
        private double _nextTry;

        internal MessageList List { get; }
        // For what must be read though the list is folded.
        internal ScreenToast Toast { private get; set; }
        internal bool HasReceipt => _paid.Counts;
        internal PopUp Receipt => _paid.View;
        internal bool ReceiptLeaving => !Receipt.Shown && (Receipt.Running || _paid.Place.layout.height > 0.5f);

        // Nobody sees the flight. What is over before it comes back is never said.
        internal bool Covered
        {
            set
            {
                _covered = value;
                TellSaving();
            }
        }

        internal ShipMessages(MessageList list, SalvageHudSystem bridge, Func<string> stateLine, AutoSaveSystem saving)
        {
            List = list;
            _bridge = bridge;
            _stateLine = stateLine;
            _saving = saving;
            _unsaved = list.Add(stays: true);
            _empty = list.Add();
            _paid = list.Add(receipt: true);
            _empty.Elsewhere = () => _stateLine() == "hud.noEnergy";
            _saving.FailingChanged += TellSaving;
            GameStore.OldGameChanged += TellSaving;
        }

        public void Dispose()
        {
            _saving.FailingChanged -= TellSaving;
            GameStore.OldGameChanged -= TellSaving;
            List.Dispose();
        }

        internal bool YieldReceipt()
        {
            if (_unsaved.Shown || _empty.Shown || !ReasonLink.Visible(Receipt))
            {
                return false;
            }
            // First, as the ship's panel grows back once no line is left.
            List.Lends = true;
            if (!_paid.YieldReceipt())
            {
                List.Lends = false;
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

        // Something about the ship is new. It shows once the state line is up to date as well.
        internal void Refresh()
        {
            _stale = true;
        }

        // Every frame, once the state line is up to date.
        internal void Follow(bool stopped)
        {
            List.Lends &= Toast.Answering;
            var said = _stateLine();
            if (_stale || said != _said || stopped != _stopped)
            {
                _stale = false;
                _said = said;
                _stopped = stopped;
                Show();
            }
            if (!_covered)
            {
                Toast.DeliverDesignFailure();
            }
            SayAloud();
        }

        // Lost progress is worth more than a badge. It tries until there was room for it and nothing took its place.
        private void SayAloud()
        {
            _unheard &= !_unsaved.Shown;
            if (!_unheard)
            {
                Toast.Withdraw();
                return;
            }
            var now = Time.realtimeSinceStartupAsDouble;
            if (!_covered && now >= _nextTry)
            {
                _nextTry = now + TrySeconds;
                Toast.Tell(MessageLevel.Error, _text.Get(_savingWarning), Hear);
            }
        }

        private void Hear(MessageEnd why)
        {
            if (why is MessageEnd.Over or MessageEnd.SentAway)
            {
                _unheard = false;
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
            else if (_paid.Waits)
            {
                // Nobody has read it yet.
                _receipt.Until = double.PositiveInfinity;
            }
        }

        private void Show()
        {
            TellSaving();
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
        }

        private void TellSaving()
        {
            var warning = GameStore.OldGameFailed ? GameStore.OldGameFailedKey : _saving.Failing ? CannotSave : null;
            if (warning == null)
            {
                _unsaved.End();
                _unheard = false;
            }
            else if (!_covered && _text != null)
            {
                _unheard |= !_unsaved.Counts || warning != _savingWarning;
                _unsaved.Tell(GameStore.OldGameFailed ? 2 : 1, MessageLevel.Error, _text.Get(warning));
            }
            _savingWarning = warning;
        }
    }
}
