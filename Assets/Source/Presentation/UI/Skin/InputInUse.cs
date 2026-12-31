using System;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // Marks a screen with what it is used with, for its sheets. With keys or a controller a frame shows what they are on, until a
    // finger or the mouse is used, also where the game itself has put the focus. With a mouse a button answers when it is pointed
    // at. Unity's own :hover also holds below a finger.
    internal sealed class InputInUse : IDisposable
    {
        internal const string Keys = "with-keys";
        internal const string Mouse = "with-mouse";

        private readonly VisualElement _root;
        private readonly bool _hideOnMouseMove;

        internal InputInUse(VisualElement root, bool hideOnMouseMove = false)
        {
            _root = root;
            _hideOnMouseMove = hideOnMouseMove;
            // From the last time that the same screen was there. When it goes away it keeps its looks.
            _root.RemoveFromClassList(Keys);
            _root.RemoveFromClassList(Mouse);
            _root.RegisterCallback<NavigationMoveEvent>(UseKeys, TrickleDown.TrickleDown);
            _root.RegisterCallback<NavigationSubmitEvent>(UseKeys, TrickleDown.TrickleDown);
            if (_hideOnMouseMove)
            {
                _root.RegisterCallback<KeyDownEvent>(UseKeys, TrickleDown.TrickleDown);
            }
            _root.RegisterCallback<PointerDownEvent>(Press, TrickleDown.TrickleDown);
            _root.RegisterCallback<PointerMoveEvent>(Move, TrickleDown.TrickleDown);
        }

        public void Dispose()
        {
            _root.UnregisterCallback<NavigationMoveEvent>(UseKeys, TrickleDown.TrickleDown);
            _root.UnregisterCallback<NavigationSubmitEvent>(UseKeys, TrickleDown.TrickleDown);
            if (_hideOnMouseMove)
            {
                _root.UnregisterCallback<KeyDownEvent>(UseKeys, TrickleDown.TrickleDown);
            }
            _root.UnregisterCallback<PointerDownEvent>(Press, TrickleDown.TrickleDown);
            _root.UnregisterCallback<PointerMoveEvent>(Move, TrickleDown.TrickleDown);
        }

        internal static bool UsedKeys(VisualElement element)
        {
            for (var each = element; each != null; each = each.parent)
            {
                if (each.ClassListContains(Keys))
                {
                    return true;
                }
            }
            return false;
        }

        private void UseKeys(EventBase evt)
        {
            if (!ClayTouch.FromPointer(evt))
            {
                _root.AddToClassList(Keys);
            }
        }

        private void Press(PointerDownEvent evt)
        {
            _root.RemoveFromClassList(Keys);
            Point(evt.pointerType);
        }

        private void Move(PointerMoveEvent evt)
        {
            if (_hideOnMouseMove && evt.pointerType == PointerType.mouse && evt.deltaPosition.sqrMagnitude > 0)
            {
                _root.RemoveFromClassList(Keys);
            }
            Point(evt.pointerType);
        }

        private void Point(string pointer)
        {
            _root.EnableInClassList(Mouse, pointer == PointerType.mouse);
        }
    }
}
