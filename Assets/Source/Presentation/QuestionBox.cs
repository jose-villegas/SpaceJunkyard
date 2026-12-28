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
        // How long it takes no answer once it is there, and how long it takes to fade away, in seconds.
        private readonly float _settles;
        private readonly float _fades;
        // Where Cancel and Escape arrive once a tap beside the answers has taken the keys away.
        private VisualElement _keys;
        private Focusable _asked;
        private double _answersFrom;
        // Where the last press went down. None if that was too early, or if the question has changed since.
        private VisualElement _pressed;

        internal event Action Closed;

        internal bool IsOpen { get; private set; }

        internal QuestionBox(VisualElement dim, Button cancel, float settles = 0, float fades = 0)
        {
            _dim = dim;
            _cancel = cancel;
            _settles = settles;
            _fades = fades;
            _dim.RegisterCallback<PointerDownEvent>(Wait, TrickleDown.TrickleDown);
            _dim.RegisterCallback<NavigationSubmitEvent>(Wait, TrickleDown.TrickleDown);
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
            _dim.UnregisterCallback<PointerDownEvent>(Wait, TrickleDown.TrickleDown);
            _dim.UnregisterCallback<NavigationSubmitEvent>(Wait, TrickleDown.TrickleDown);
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
            Settle();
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

        // Whether the press on this answer was meant for the question as it is, however late the finger lifts.
        internal bool Takes(Button answer)
        {
            return IsOpen && (_pressed == answer || answer.Contains(_pressed));
        }

        // Takes no answer for a moment, in real time, and none from a finger that is already down.
        internal void Settle()
        {
            _pressed = null;
            _answersFrom = Time.realtimeSinceStartupAsDouble + _settles;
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
            _dim.RemoveFromClassList("seen");
            if (_fades > 0)
            {
                _dim.schedule.Execute(() => _dim.EnableInClassList("open", IsOpen)).ExecuteLater((long)(1000 * _fades));
            }
            else
            {
                _dim.RemoveFromClassList("open");
            }
            _keys.UnregisterCallback<FocusInEvent>(KeepKeys);
            _asked?.Focus();
            Closed?.Invoke();
        }

        private void Wait(EventBase evt)
        {
            _pressed = IsOpen && Time.realtimeSinceStartupAsDouble >= _answersFrom ? evt.target as VisualElement : null;
            if (_pressed == null)
            {
                evt.StopImmediatePropagation();
            }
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
            if (evt.target == _dim && _pressed == _dim)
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
