using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // A question over a screen that dims and waits behind it. Back, Cancel, Escape or a tap on the dim change nothing. What it
    // asks and what its other answers do is up to the screen.
    internal sealed class QuestionBox : IDisposable
    {
        private readonly VisualElement _dim;
        private readonly VisualElement _behind;
        private readonly Button _back;
        // Where Cancel and Escape arrive once a tap beside the answers has taken the keys away.
        private VisualElement _keys;
        private Focusable _asked;

        internal bool IsOpen { get; private set; }

        internal QuestionBox(VisualElement dim, Button back, VisualElement behind)
        {
            _dim = dim;
            _back = back;
            _behind = behind;
            _back.clicked += Close;
            _dim.RegisterCallback<ClickEvent>(CloseOnDim);
            _dim.RemoveFromClassList("open");
            _dim.RemoveFromClassList("seen");
        }

        public void Dispose()
        {
            Close();
            _back.clicked -= Close;
            _dim.UnregisterCallback<ClickEvent>(CloseOnDim);
        }

        // The keys start on Back, so that Enter or a stray key changes nothing, and return to where they were.
        internal void Open()
        {
            if (IsOpen)
            {
                return;
            }
            IsOpen = true;
            _keys = _dim.panel.visualTree;
            _asked = _dim.panel.focusController.focusedElement;
            _keys.RegisterCallback<NavigationCancelEvent>(CloseOnCancel);
            _keys.RegisterCallback<KeyDownEvent>(CloseOnEscape);
            _behind.SetEnabled(false);
            _dim.AddToClassList("open");
            // Fades in once it is laid out.
            _dim.schedule.Execute(() => _dim.EnableInClassList("seen", IsOpen));
            _back.Focus();
        }

        // After an answer that did not work.
        internal void FocusBack()
        {
            _back.Focus();
        }

        internal void Close()
        {
            if (!IsOpen)
            {
                return;
            }
            IsOpen = false;
            _keys.UnregisterCallback<NavigationCancelEvent>(CloseOnCancel);
            _keys.UnregisterCallback<KeyDownEvent>(CloseOnEscape);
            _dim.RemoveFromClassList("open");
            _dim.RemoveFromClassList("seen");
            _behind.SetEnabled(true);
            _asked?.Focus();
        }

        private void CloseOnDim(ClickEvent evt)
        {
            if (evt.target == _dim)
            {
                Close();
            }
        }

        private void CloseOnCancel(NavigationCancelEvent evt)
        {
            Close();
            evt.StopPropagation();
        }

        private void CloseOnEscape(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Escape)
            {
                Close();
                evt.StopPropagation();
            }
        }
    }
}
