using System;
using Shared.Sound;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;

namespace SpaceJunkyard.Presentation
{
    // Listens to the selected ship. Only changes make a sound, never what was already so when it came into view.
    internal sealed class FlightSounds : IDisposable
    {
        private const int LowCharge = 20;
        // The battery has to recover this far before it can run low again.
        private const int SafeCharge = 30;
        // Fast-forward shortens a burn to a puff. Keep those in the background.
        private const float PuffVolume = 0.7f;

        private readonly SalvageHudSystem _bridge;
        private SoundHandle _burn;
        private SoundHandle _warning;
        private Entity _ship;
        private CollectionPhase _phase;
        private int _cells;
        private int _sale;
        private int _fuel;
        private int _charge;
        private bool _burning;
        private bool _filling;
        private bool _low;

        internal FlightSounds(SalvageHudSystem bridge)
        {
            _bridge = bridge;
            _bridge.Updated += Follow;
            _bridge.YardClosed += Forget;
        }

        public void Dispose()
        {
            _bridge.Updated -= Follow;
            _bridge.YardClosed -= Forget;
            StopBurn();
        }

        internal void StopBurn()
        {
            if (_burning)
            {
                _burning = false;
                GameSound.Player?.Stop(_burn);
            }
        }

        internal void Follow()
        {
            FollowBurn();
            // Until a ship arrives its meters read zero, which says nothing about a battery.
            if (_ship != Entity.Null && _ship == _bridge.Selected)
            {
                HearHold();
                HearTank();
                HearBattery();
                if (Stuck(_bridge.Phase) && !Stuck(_phase))
                {
                    GameSound.Play(GameSound.Book.Refuse);
                }
            }
            Remember();
        }

        // A refit may change anything about the ship, and it had its own sound.
        private void Forget()
        {
            _ship = Entity.Null;
        }

        private void FollowBurn()
        {
            if (!_bridge.Burning)
            {
                StopBurn();
            }
            else if (!_burning)
            {
                _burning = true;
                _burn = GameSound.Play(GameSound.Book.Burn, _bridge.Speed > 1 ? PuffVolume : 1);
            }
        }

        private void HearHold()
        {
            if (_bridge.Cargo.Count > _cells)
            {
                // Higher as the hold fills. Cells that arrive together share a sound.
                var fill = (float)_bridge.Cargo.Count / Math.Max(1, _bridge.Cargo.Capacity);
                GameSound.Play(GameSound.Book.Cell, 1, 0.9f + 0.35f * fill);
            }
            if (_bridge.Sale.Number > _sale)
            {
                GameSound.Play(GameSound.Book.Sale);
            }
        }

        // Fast-forward can fill the tank within one step, so listen to the level rather than to the order.
        private void HearTank()
        {
            if (_bridge.FuelPercent > _fuel && !_filling)
            {
                _filling = true;
                GameSound.Play(GameSound.Book.Refuel);
            }
            _filling &= _bridge.Phase is CollectionPhase.Refueling or CollectionPhase.PausedRefill;
        }

        private void HearBattery()
        {
            if (_bridge.EnergyPercent == 0 && _charge > 0)
            {
                GameSound.Player?.Stop(_warning, 0.1f);
                _warning = GameSound.Play(GameSound.Book.BatteryEmpty);
            }
            else if (_bridge.EnergyPercent <= LowCharge && !_low)
            {
                _warning = GameSound.Play(GameSound.Book.BatteryLow);
            }
        }

        private void Remember()
        {
            _ship = _bridge.Selected;
            _phase = _bridge.Phase;
            _cells = _bridge.Cargo.Count;
            _sale = _bridge.Sale.Number;
            _fuel = _bridge.FuelPercent;
            _charge = _bridge.EnergyPercent;
            _low = _charge <= LowCharge || _low && _charge < SafeCharge;
        }

        // The order was accepted, but there is no way to carry it out.
        private static bool Stuck(CollectionPhase phase)
        {
            return phase is CollectionPhase.NoFuelRoute or CollectionPhase.NoBuyer;
        }
    }
}
