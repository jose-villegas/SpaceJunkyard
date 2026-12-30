using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class Shipyard
    {
        private YardBalanceMarks _balanceMarks;
        private YardBalancePreview _balancePreview;
        private int _markedRevision = -1;
        private ShipBalance _verifiedBalance;
        private bool _showedBalance;

        private void ShowBalance()
        {
            var visible = !Closed && YardBalanceMode.Shows(_hud.BalanceVisibility, _holding || _selected >= 0);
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
            _balancePreview.Show(_draft, excluded, _holding, !_check.Running || _check.Done, settled);
            var mass = _balancePreview.Mass;
            _balanceMarks.Show((Vector3)(float3)mass.Filled(1, 1), (Vector3)(float3)mass.Filled(0, 0), _balancePreview.Balance,
                _eye.rotation, point, Time.unscaledDeltaTime);
        }

        private PartSet AwayInHand()
        {
            var excluded = new PartSet();
            if (!_holding || !_carried || _handle >= 0)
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
