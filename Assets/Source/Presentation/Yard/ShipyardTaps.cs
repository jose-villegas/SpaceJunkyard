using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard
{
    // Parts that were tapped wait here in line until the workers have found a place for the first of them. On a crowded ship
    // that takes longer than a frame.
    internal sealed partial class Shipyard
    {
        private readonly List<PartTap> _taps = new();
        private SpotTask _spot;
        // Revision of the draft that the search is about.
        private int _spotFor;
        // Launch or Save, pressed while parts still wait.
        private Action _afterTaps;
        private int _afterTapsFor;

        internal bool Placing => _taps.Count > 0;

        private struct PartTap
        {
            internal string Id;
            internal int Count;
            internal float Time;
            // The part that was chosen before, in case there is no room, and in which design.
            internal (int Part, bool Fresh) Chosen;
            internal int Revision;
        }

        private void Tap(string id)
        {
            LetGo();
            _taps.Add(new PartTap { Id = id, Count = _count, Time = Time.unscaledTime, Chosen = Chosen, Revision = _draft.Revision });
            // The new part will be the chosen one. Until then no edit is meant for the last one, and the ship does not leave.
            _selected = -1;
            _launching = _departing = false;
            _afterTaps = null;
            // Its place, or that there is none, is heard once it is known.
            GameSound.Await();
            Inspect();
            Search();
        }

        // One at a time, each on the ship with those before it. Not while a part is in hand, which changes the ship all the time.
        private void PlaceTaps()
        {
            if (!Placing)
            {
                return;
            }
            if (!_holding)
            {
                Search();
                if (_spot.Done)
                {
                    Place();
                    return;
                }
            }
            ShowTaps();
        }

        // A design that has changed since needs a new search.
        private void Search()
        {
            if (_spot.Running && _spotFor == _draft.Revision)
            {
                return;
            }
            _spot.Dispose();
            _spotFor = _draft.Revision;
            _spot = new SpotTask(_catalog, _taps[0].Id, _draft.Blueprint, _example, _taps[0].Count);
        }

        private void Place()
        {
            CancelChangedTapAction();
            var (tap, spot) = (_taps[0], _spot.Finish());
            _taps.RemoveAt(0);
            var places = new List<Pose> { spot.Pose };
            foreach (var copy in spot.Copies)
            {
                places.Add(copy);
            }
            if (spot.Found && _draft.TryAdd(tap.Id, places))
            {
                // This was already asked for when Save or Launch was pressed.
                _afterTapsFor = _draft.Revision;
                (_selected, _fresh) = (_draft.Blueprint.Parts.Count - tap.Count, true);
                GameSound.Act(GameSound.Book.Place);
                Refresh();
            }
            else
            {
                Chosen = _selected < 0 && tap.Revision == _draft.Revision ? tap.Chosen : Chosen;
                // Without the part it is not the ship that was to leave.
                _afterTaps = _afterTaps == Launch ? null : _afterTaps;
                Inspect();
                _hud.Notify("yard.full", MessageLevel.Warning);
            }
            ShowTaps();
            if (Placing)
            {
                Search();
            }
            else if (_afterTaps is { } after)
            {
                _afterTaps = null;
                after();
            }
        }

        // The newest one, as if it was never tapped.
        private bool TakeBackTap()
        {
            if (!Placing)
            {
                return false;
            }
            var tap = _taps[^1];
            _taps.RemoveAt(_taps.Count - 1);
            _afterTaps = null;
            if (!Placing)
            {
                DropTaps();
                Chosen = tap.Revision == _draft.Revision ? tap.Chosen : (-1, false);
            }
            ShowTaps();
            Inspect();
            return true;
        }

        private void DropTaps()
        {
            _spot.Dispose();
            _taps.Clear();
            _afterTaps = null;
            _hud?.ShowWaiting(null);
        }

        private bool WaitsForTaps(Action press)
        {
            if (!Placing)
            {
                return false;
            }
            GameSound.Await();
            _afterTaps = press;
            _afterTapsFor = _draft.Revision;
            return true;
        }

        private void CancelChangedTapAction()
        {
            if (_afterTapsFor != _draft.Revision)
            {
                _afterTaps = null;
            }
        }

        private void ShowTaps()
        {
            // Sooner than this the dots would only flicker.
            const float Patience = 0.2f;
            _hud.ShowWaiting(Placing && Time.unscaledTime - _taps[0].Time > Patience ? _taps[0].Id : null);
        }

#if UNITY_EDITOR
        // Existing editor tests can continue in the same frame.
        internal void FinishTaps()
        {
            while (Placing && !_holding)
            {
                Search();
                Place();
            }
        }
#endif
    }
}
