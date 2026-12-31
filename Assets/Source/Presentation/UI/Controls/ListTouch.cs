using System;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // A list of buttons under a finger, with soft edges in place of a scroll bar. It tells a tap on a button from one that scrolls the
    // list or stops it. The keys bring a button into sight, a finger on a cut row does not.
    internal sealed class ListTouch : IDisposable
    {
        private const float Slack = 0.5f;
        // A list that moved this long ago was still running when the finger stopped it.
        private const float RunningSeconds = 0.1f;

        private readonly ScrollView _list;
        private readonly Func<bool> _scrolls;
        private float _ran = float.NegativeInfinity;
        private int _landing = -1;
        private Vector2 _landed;
        private float _offset;
        private bool _stray;
        private VisualElement _still;

        // Whether the last press was for the button under it.
        internal bool Meant => !_stray;

        internal ListTouch(ScrollView list, Func<bool> scrolls)
        {
            _list = list;
            _scrolls = scrolls;
            EdgeFades.Watch(_list, false);
            _list.verticalScroller.valueChanged += Follow;
            _list.RegisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
            _list.RegisterCallback<FocusInEvent>(FollowKeys);
        }

        public void Dispose()
        {
            _list.verticalScroller.valueChanged -= Follow;
            _list.UnregisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
            _list.UnregisterCallback<FocusInEvent>(FollowKeys);
        }

        // A button of this list, which hears its finger before the button does.
        internal void Watch(Button button)
        {
            button.RegisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
            button.RegisterCallback<NavigationSubmitEvent>(_ => _stray = false, TrickleDown.TrickleDown);
        }

        // The list stays where it is, even if that cuts the button. Unity may put off a scroll, so none is asked for.
        internal void FocusInPlace(VisualElement button)
        {
            _still = button;
            button.Focus();
        }

        private void Follow(float offset)
        {
            _ran = Time.realtimeSinceStartup;
        }

        private void Land(PointerDownEvent evt)
        {
            _landing = Time.frameCount;
            _landed = evt.position;
            _offset = _list.scrollOffset.y;
            _stray = _scrolls() && Time.realtimeSinceStartup - _ran < RunningSeconds;
        }

        // As far as a press goes on feeling like one.
        private void Lift(PointerUpEvent evt)
        {
            _stray |= _scrolls() && (Vector2.Distance(evt.position, _landed) > ClayTouch.Soft.SlideReach ||
                Mathf.Abs(_list.scrollOffset.y - _offset) > Slack);
        }

        private void FollowKeys(FocusInEvent evt)
        {
            var still = evt.target == _still;
            _still = null;
            if (!still && _landing != Time.frameCount && evt.target is VisualElement button && _list.contentContainer.Contains(button))
            {
                _list.ScrollTo(button);
            }
        }
    }
}
