#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace SpaceJunkyard.Presentation.App
{
    // What the cheat menu needs to know of a screen while it is shown.
    internal sealed class CheatScreen : IDisposable
    {
        // Fingers that land within this many seconds of the first belong to one gesture.
        private const float Together = 0.5f;
        private readonly VisualElement[] _areas;
        private IDisposable _entries;
        private Action _left;
        private Action _before;
        private float _since = float.NegativeInfinity;
        private int _landed;

        // Beside its own document, the others of the screen, where fingers land too. All of them share one panel.
        internal CheatScreen(VisualElement root, params VisualElement[] others)
        {
            Root = root;
            _areas = new List<VisualElement>(others) { root }.ToArray();
            foreach (var area in _areas)
            {
                area.RegisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
            }
        }

        internal VisualElement Root { get; }
        // The free part of the screen, in shares of its size from the top left.
        internal Func<Rect> ChipArea { get; set; }
        // Lets go of whatever the player holds.
        internal Action LetGo { get; set; }
        // Notes how things are, and returns what puts them back that way.
        internal Func<Action> Remember { get; set; }
        // The player's own money for a new ship, where that is not the money of the flight.
        internal Func<long> Funds { get; set; }
        internal Action MoneyChanged { get; set; }

        public void Dispose()
        {
            foreach (var area in _areas)
            {
                area.UnregisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
            }
            _left?.Invoke();
            _entries?.Dispose();
            _left = null;
            _entries = null;
        }

        internal void Attach(IDisposable entries, Action left)
        {
            _entries = entries;
            _left = left;
        }

        // The first two of three fingers may have begun to turn, pinch or drag before the third opened the menu.
        internal void PutBack()
        {
            LetGo?.Invoke();
            if (_landed > 1 && Time.unscaledTime - _since <= Together)
            {
                _before?.Invoke();
            }
            _landed = 0;
        }

        private void Land(PointerDownEvent evt)
        {
            if (evt.pointerType != PointerType.touch || GameCheats.Held)
            {
                return;
            }
            if (_landed == 0 || Time.unscaledTime - _since > Together)
            {
                _before = Remember?.Invoke();
                _since = Time.unscaledTime;
                _landed = 0;
            }
            _landed++;
        }
    }
}
#endif
