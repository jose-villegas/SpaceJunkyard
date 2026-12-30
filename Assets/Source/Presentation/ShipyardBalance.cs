using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class Shipyard
    {
        private const float FaultViewRoom = 52;
        private const float Glance = 0.8f;
        private const float NearPitchLimit = 85;

        private YardBalanceMarks _balanceMarks;
        private YardBalancePreview _balancePreview;
        private int _markedRevision = -1;
        private ShipBalance _verifiedBalance;
        private bool _showedBalance;
        private bool _balanceOverride;
        private bool _balanceFocus;

        private void ShowBalance()
        {
            var mode = _hud.BalanceVisibility;
            var visible = !Closed && (_balanceOverride ||
                YardBalanceMode.Shows(mode, _holding || _selected >= 0 || _hud.BalanceError));
            var point = PerPoint();
            if (!visible || !float.IsFinite(point) || point <= 0)
            {
                if (_showedBalance)
                {
                    _balancePreview.Stop();
                    _showedBalance = false;
                }
                _balanceMarks.Hide(Time.unscaledDeltaTime);
                return;
            }
            _showedBalance = true;
            var excluded = AwayInHand();
            ShipBalance? settled = _markedRevision == _draft.Revision && excluded.IsEmpty ? _verifiedBalance : null;
            _balancePreview.Show(_draft, excluded, _holding, _check.BalanceDone, settled, _inspection.Throttles);
            if (_balancePreview.HasAnswer && _balancePreview.Balance.Flies)
            {
                ClearBalanceOverride();
            }
            if (_balanceFocus && !_holding && _fingers.Count == 0)
            {
                _balanceFocus = false;
                FocusBalance(_balancePreview.Fault);
            }
            _balanceMarks.Show(_balancePreview, _eye.rotation, point, Time.unscaledDeltaTime);
        }

        private void RevealBalance()
        {
            if (_balanceOverride)
            {
                ClearBalanceOverride();
                return;
            }
            _balanceOverride = _hud.BalanceVisibility == YardBalanceMode.Visibility.Off;
            _balanceFocus = true;
        }

        private void ClearBalanceOverride()
        {
            _balanceOverride = _balanceFocus = false;
        }

        private void FocusBalance(in YardThrustFault fault)
        {
            var room = _hud.Bench;
            room.xMin += FaultViewRoom;
            room.xMax -= FaultViewRoom;
            var hidden = !room.Contains(SpotOf(fault.Centre)) || !room.Contains(SpotOf(fault.Centre + fault.Miss));
            var glance = AlongSight(fault.Way) || AlongSight(fault.Miss);
            if (!hidden && !glance)
            {
                return;
            }
            _zoom = 1;
            LookAt(fault.Centre);
            if (glance)
            {
                TurnToBalance(fault);
            }
        }

        private bool AlongSight(Vector3 line)
        {
            return Mathf.Abs(Vector3.Dot(line.normalized, _eye.forward)) > Glance;
        }

        private void TurnToBalance(in YardThrustFault fault)
        {
            var normal = fault.Individual ? Vector3.ProjectOnPlane(_eye.forward, fault.Way) : Vector3.Cross(fault.Way, fault.Miss);
            if (normal == Vector3.zero)
            {
                normal = Vector3.Cross(Vector3.up, fault.Way);
            }
            if (normal == Vector3.zero)
            {
                normal = Vector3.forward;
            }
            if (Vector3.Dot(normal, _eye.forward) < 0)
            {
                normal = -normal;
            }
            var turn = Quaternion.LookRotation(normal).eulerAngles;
            _returnTo = new Vector2(Mathf.Clamp(Mathf.DeltaAngle(0, turn.x), -NearPitchLimit, NearPitchLimit), turn.y);
            _returning = true;
        }

        private PartSet AwayInHand()
        {
            var excluded = new PartSet();
            if (!_holding || !_carried && _handle < 0)
            {
                return excluded;
            }
            for (var i = 0; i < _inHand; i++)
            {
                var hand = _hands[i];
                if (hand.Load == null)
                {
                    continue;
                }
                if (hand.Merged)
                {
                    excluded.Add(hand.Part);
                }
                else if (!hand.Shown.Holds)
                {
                    AddLoad(ref excluded, hand.Load);
                }
            }
            return excluded;
        }

        private static void AddLoad(ref PartSet excluded, ShipLoad load)
        {
            foreach (var part in load.Parts)
            {
                excluded.Add(part);
            }
        }
    }
}
