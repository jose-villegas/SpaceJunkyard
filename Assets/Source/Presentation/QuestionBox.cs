using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // A question over a screen that dims behind it, and stays as it is: the dim takes its taps, and the question keeps the
    // keys. Cancel, Escape or a tap on the dim change nothing. What it asks and what its other answers do is up to the screen.
    internal sealed class QuestionBox : IDisposable
    {
        private readonly VisualElement _dim;
        private readonly Button _cancel;
        // Where Cancel and Escape arrive once a tap beside the answers has taken the keys away.
        private VisualElement _keys;
        private Focusable _asked;

        internal bool IsOpen { get; private set; }

        internal QuestionBox(VisualElement dim, Button cancel)
        {
            _dim = dim;
            _cancel = cancel;
            _cancel.clicked += Close;
            _dim.RegisterCallback<ClickEvent>(CloseOnDim);
            _dim.RegisterCallback<NavigationMoveEvent>(MoveWithin, TrickleDown.TrickleDown);
            _dim.RemoveFromClassList("open");
            _dim.RemoveFromClassList("seen");
        }

        public void Dispose()
        {
            Close();
            _cancel.clicked -= Close;
            _dim.UnregisterCallback<ClickEvent>(CloseOnDim);
            _dim.UnregisterCallback<NavigationMoveEvent>(MoveWithin, TrickleDown.TrickleDown);
        }

        // The keys start on Cancel, so that Enter or a stray key changes nothing, and return to where they were.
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
            _keys.RegisterCallback<FocusInEvent>(KeepKeys);
            _dim.AddToClassList("open");
            // Fades in once it is laid out.
            _dim.schedule.Execute(() => _dim.EnableInClassList("seen", IsOpen));
            _cancel.Focus();
        }

        // After an answer that did not work.
        internal void FocusCancel()
        {
            _cancel.Focus();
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
            _keys.UnregisterCallback<FocusInEvent>(KeepKeys);
            _asked?.Focus();
        }

        // From answer to answer, and nowhere else. Tab goes round.
        private void MoveWithin(NavigationMoveEvent evt)
        {
            evt.StopPropagation();
            _dim.focusController.IgnoreEvent(evt);
            var answers = _dim.Query<Button>().Where(button => button.enabledSelf && button.resolvedStyle.display != DisplayStyle.None).ToList();
            var at = answers.IndexOf(_dim.focusController.focusedElement as Button);
            var next = evt.direction switch
            {
                NavigationMoveEvent.Direction.Left => Mathf.Max(at - 1, 0),
                NavigationMoveEvent.Direction.Right => Mathf.Min(at + 1, answers.Count - 1),
                NavigationMoveEvent.Direction.Previous => (at + answers.Count - 1) % answers.Count,
                NavigationMoveEvent.Direction.Next => (at + 1) % answers.Count,
                _ => at
            };
            (at < 0 ? _cancel : answers[next]).Focus();
        }

        // A tap beside the answers takes the keys away, and the next key would find a button of the screen behind.
        private void KeepKeys(FocusInEvent evt)
        {
            if (!_dim.Contains(evt.target as VisualElement))
            {
                _cancel.Focus();
            }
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
