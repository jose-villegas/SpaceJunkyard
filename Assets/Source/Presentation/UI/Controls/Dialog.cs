using System;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    internal sealed class Dialog : IDisposable
    {
        private readonly VisualElement _dim;
        private readonly VisualElement _card;
        private readonly Button _cancel;
        private readonly Action _cancelled;
        private readonly Func<double> _now;
        private readonly InputInUse _input;
        private readonly VisualElement[] _pressed = new VisualElement[PointerId.maxPointers];
        private readonly Glide _motion;
        private readonly IVisualElementScheduledItem _finish;
        private VisualElement _keys;
        private VisualElement _opener;
        private Action _returnFocus;
        private double _answersFrom;
        private VisualElement _activated;
        private bool _keyboard;

        internal event Action<bool> Covers;

        internal bool IsOpen { get; private set; }

        internal Dialog(VisualElement dim, VisualElement card, Button cancel, Action cancelled, Func<double> now)
        {
            (_dim, _card, _cancel, _cancelled, _now) = (dim, card, cancel, cancelled, now);
            _input = new InputInUse(dim, hideOnMouseMove: true);
            _dim.RegisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
            _dim.RegisterCallback<PointerUpEvent>(LiftOnDim, TrickleDown.TrickleDown);
            _dim.RegisterCallback<NavigationSubmitEvent>(Submit, TrickleDown.TrickleDown);
            _dim.RegisterCallback<NavigationMoveEvent>(MoveWithin, TrickleDown.TrickleDown);
            _motion = new Glide(dim, Draw);
            _finish = _dim.schedule.Execute(Finish);
            _finish.Pause();
        }

        public void Dispose()
        {
            IsOpen = false;
            _motion.Stop();
            _finish.Pause();
            _input.Dispose();
            Unbind();
            _dim.RemoveFromHierarchy();
        }

        internal void Open(VisualElement opener, Action returnFocus, bool keyboard)
        {
            _opener = opener;
            _returnFocus = returnFocus;
            _keyboard = keyboard;
            IsOpen = true;
            _finish.Pause();
            Invalidate();
            if (_keys == null)
            {
                _keys = _dim.panel.visualTree;
                _keys.RegisterCallback<NavigationCancelEvent>(Back, TrickleDown.TrickleDown);
                _keys.RegisterCallback<KeyDownEvent>(Key, TrickleDown.TrickleDown);
                _keys.RegisterCallback<FocusInEvent>(KeepKeys);
            }
            ReleaseCaptures();
            Pickable(PickingMode.Position);
            Covers?.Invoke(true);
            _dim.AddToClassList("open");
            _dim.style.display = DisplayStyle.Flex;
            _dim.EnableInClassList(InputInUse.Keys, keyboard);
            Travel(1, UiMotion.Middle);
            _cancel.Focus();
        }

        internal void FocusCancel()
        {
            _cancel.Focus();
        }

        internal void Invalidate()
        {
            Array.Clear(_pressed, 0, _pressed.Length);
            _activated = null;
            _answersFrom = _now() + Question.SettleSeconds;
        }

        internal void Close()
        {
            if (IsOpen)
            {
                IsOpen = false;
                Invalidate();
                Pickable(PickingMode.Ignore);
                ReleaseCaptures();
                Covers?.Invoke(false);
                Travel(0, UiMotion.Short);
            }
        }

        internal void KeepCovered()
        {
            IsOpen = false;
        }

        // Validate the activation before ButtonTaps plays the sound for its answer.
        internal bool Takes(Button answer)
        {
            var target = _activated;
            _activated = null;
            return IsOpen && (target == answer || answer.Contains(target));
        }

        internal void LiftOnAnswer(PointerUpEvent evt)
        {
            _activated = _pressed[evt.pointerId];
            _pressed[evt.pointerId] = null;
        }

        private void ReleaseCaptures()
        {
            for (var pointer = 0; pointer < PointerId.maxPointers; pointer++)
            {
                _keys.panel.GetCapturingElement(pointer)?.ReleasePointer(pointer);
            }
        }

        private void Pickable(PickingMode mode)
        {
            _dim.pickingMode = _card.pickingMode = mode;
            _card.Query<Button>().ForEach(button => button.pickingMode = mode);
        }

        private void Travel(float to, float seconds)
        {
            if (UiMotion.Reduced)
            {
                _motion.Stay(to);
            }
            else
            {
                _motion.Go(to, seconds);
            }
        }

        private void Draw(float share)
        {
            if (_card.layout.width > 0 && !_keyboard && _opener?.panel == _dim.panel)
            {
                var anchor = _card.parent.WorldToLocal(_opener.worldBound.center) - _card.layout.position;
                _card.style.transformOrigin = new TransformOrigin(anchor.x, anchor.y);
            }
            else
            {
                _card.style.transformOrigin = StyleKeyword.Null;
            }
            _card.style.scale = UiMotion.Grown(share);
            _card.style.opacity = UiMotion.Seen(share);
            _dim.style.opacity = Mathf.Clamp01(share * UiMotion.Middle / UiMotion.Short);
            if (!IsOpen && !_motion.Running && share == 0)
            {
                _dim.style.display = DisplayStyle.None;
                if (UiMotion.Reduced)
                {
                    // Escape may also send NavigationCancel before the panel's next tick.
                    _finish.ExecuteLater(0);
                }
                else
                {
                    Finish();
                }
            }
        }

        private void Finish()
        {
            _dim.RemoveFromClassList("open");
            var panel = _keys.panel;
            Unbind();
            if (_returnFocus != null)
            {
                _dim.schedule.Execute(() =>
                {
                    if (_keys == null)
                    {
                        _returnFocus();
                    }
                });
            }
            else if (_opener?.panel == panel && _opener.enabledInHierarchy && _opener.worldBound.width > 0)
            {
                _opener.Focus();
            }
        }

        private void Unbind()
        {
            if (_keys == null)
            {
                return;
            }
            _keys.UnregisterCallback<NavigationCancelEvent>(Back, TrickleDown.TrickleDown);
            _keys.UnregisterCallback<KeyDownEvent>(Key, TrickleDown.TrickleDown);
            _keys.UnregisterCallback<FocusInEvent>(KeepKeys);
            _keys = null;
        }

        private void Land(PointerDownEvent evt)
        {
            var target = evt.target as VisualElement;
            if (CanAnswer(target))
            {
                _pressed[evt.pointerId] = target;
            }
            else
            {
                _pressed[evt.pointerId] = null;
                evt.StopImmediatePropagation();
            }
        }

        private void LiftOnDim(PointerUpEvent evt)
        {
            if (IsOpen && evt.target == _dim && _pressed[evt.pointerId] == _dim)
            {
                _cancelled();
                evt.StopImmediatePropagation();
            }
        }

        private void Submit(NavigationSubmitEvent evt)
        {
            var target = evt.target as VisualElement;
            if (CanAnswer(target))
            {
                _activated = target;
            }
            else
            {
                _activated = null;
                evt.StopImmediatePropagation();
            }
        }

        private bool CanAnswer(VisualElement target)
        {
            return IsOpen && (target == _cancel || _cancel.Contains(target) || _now() >= _answersFrom);
        }

        private void MoveWithin(NavigationMoveEvent evt)
        {
            evt.StopImmediatePropagation();
            _dim.focusController.IgnoreEvent(evt);
            var answers = _card.Query<Button>().Where(button => button.enabledSelf && button.style.display != DisplayStyle.None).ToList();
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

        private void KeepKeys(FocusInEvent evt)
        {
            if (_dim.style.display != DisplayStyle.None && !_dim.Contains(evt.target as VisualElement))
            {
                _cancel.Focus();
            }
        }

        private void Back(EventBase evt)
        {
            evt.StopImmediatePropagation();
            if (IsOpen)
            {
                _cancelled();
            }
        }

        private void Key(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Escape)
            {
                Back(evt);
            }
        }
    }
}
