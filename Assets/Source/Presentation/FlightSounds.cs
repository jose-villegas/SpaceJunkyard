using System;
using System.Collections.Generic;
using Shared.Sound;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Listens to the selected ship, and to the batteries of the player's others. Only changes make a sound, never what was
    // already so when a ship came into view.
    internal sealed class FlightSounds : IDisposable
    {
        internal const int LowCharge = 20;
        // The battery has to recover this far before it can run low again.
        private const int SafeCharge = 30;
        // Before the same ship gives the same warning again.
        private const float WarningSeconds = 30;
        // Fast-forward shortens a burn to a puff. Keep those in the background.
        private const float PuffVolume = 0.7f;
        // For a burn that was over before its flame could show.
        private const float PuffSeconds = 0.4f;
        // An order that takes longer than this to be answered gets its tap.
        private const float Patience = 0.1f;

        private readonly SalvageHudSystem _bridge;
        private readonly Dictionary<Entity, Battery> _batteries = new();
        private SoundHandle _burn;
        private SoundHandle _warning;
        private Entity _ship;
        private Entity _ordered;
        private float _answerBy;
        private double _ignition;
        private float _puffEnd;
        private CollectionPhase _phase;
        private int _cells;
        private int _sale;
        private int _fuel;
        private bool _burning;
        private bool _filling;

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
            Answer(false);
        }

        internal void StopBurn()
        {
            if (_burning)
            {
                _burning = false;
                GameSound.Player?.Stop(_burn);
            }
        }

        // The last press ordered something. It is heard as a tap, or as a refusal if that comes right away.
        internal void AwaitAnswer()
        {
            _ordered = _bridge.Selected;
            _answerBy = Time.unscaledTime + Patience;
        }

        internal void Follow()
        {
            // Until a ship arrives its meters read zero, which says nothing about a battery.
            var known = _ship != Entity.Null && _ship == _bridge.Selected;
            if (!known)
            {
                Meet();
            }
            FollowBurn();
            var refused = known && Stuck(_bridge.Phase) && !Stuck(_phase);
            if (refused)
            {
                GameSound.Play(GameSound.Book.Refuse);
                // Not when a ship gets stuck by itself.
                if (_ordered == _bridge.Selected)
                {
                    ClayTouch.Refuse();
                }
            }
            if (refused || _ordered != _bridge.Selected || Time.unscaledTime >= _answerBy || !_bridge.HasOrder(_ordered))
            {
                Answer(refused);
            }
            if (known)
            {
                HearHold();
                HearTank();
            }
            if (_bridge.Selected != Entity.Null)
            {
                HearBattery(_bridge.Selected, _bridge.EnergyPercent);
            }
            foreach (var (ship, charge) in _bridge.Others)
            {
                HearBattery(ship, charge);
            }
            Remember();
        }

        private void Answer(bool refused)
        {
            if (_ordered != Entity.Null && !refused)
            {
                GameSound.Play(GameSound.Book.Tap);
            }
            _ordered = Entity.Null;
        }

        // What the last ship went through says nothing about this one.
        private void Meet()
        {
            _filling = Filling(_bridge.Phase);
            _ignition = _bridge.Ignition;
            _puffEnd = 0;
        }

        // A refit may change anything about the ship, and it had its own sound.
        private void Forget()
        {
            _batteries.Remove(_ship);
            _ship = Entity.Null;
        }

        // A burn goes on rather than happens, so it is also heard from a ship that was burning when it came into view.
        private void FollowBurn()
        {
            if (_ignition != _bridge.Ignition)
            {
                _ignition = _bridge.Ignition;
                if (_ignition != 0 && !_bridge.Burning)
                {
                    _puffEnd = Time.unscaledTime + PuffSeconds;
                }
            }
            if (!_bridge.Burning && !(_bridge.Running && Time.unscaledTime < _puffEnd))
            {
                StopBurn();
            }
            else if (!_burning)
            {
                _burning = true;
                _burn = GameSound.Play(GameSound.Book.Burn, _bridge.Speed > 1 || !_bridge.Burning ? PuffVolume : 1);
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
            _filling &= Filling(_bridge.Phase);
        }

        private void HearBattery(Entity ship, int charge)
        {
            if (!_batteries.TryGetValue(ship, out var battery))
            {
                battery.Charge = charge;
                battery.Low = charge <= LowCharge;
            }
            var now = Time.unscaledTime;
            if (charge == 0 && battery.Charge > 0 && now >= battery.NextEmpty)
            {
                GameSound.Player?.Stop(_warning, 0.1f);
                _warning = GameSound.Play(GameSound.Book.BatteryEmpty);
                battery.NextEmpty = now + WarningSeconds;
            }
            else if (charge > 0 && charge <= LowCharge && !battery.Low && now >= battery.NextLow)
            {
                _warning = GameSound.Play(GameSound.Book.BatteryLow);
                battery.NextLow = now + WarningSeconds;
            }
            battery.Charge = charge;
            battery.Low = charge <= LowCharge || battery.Low && charge < SafeCharge;
            _batteries[ship] = battery;
        }

        private void Remember()
        {
            _ship = _bridge.Selected;
            _phase = _bridge.Phase;
            _cells = _bridge.Cargo.Count;
            _sale = _bridge.Sale.Number;
            _fuel = _bridge.FuelPercent;
        }

        private static bool Filling(CollectionPhase phase)
        {
            return phase is CollectionPhase.Refueling or CollectionPhase.PausedRefill;
        }

        // The order was accepted, but there is no way to carry it out.
        private static bool Stuck(CollectionPhase phase)
        {
            return phase is CollectionPhase.NoFuelRoute or CollectionPhase.NoBuyer;
        }

        private struct Battery
        {
            public int Charge;
            public bool Low;
            public float NextLow;
            public float NextEmpty;
        }
    }
}
