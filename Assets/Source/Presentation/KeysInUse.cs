using System;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Marks a screen while it is used with keys or a controller, so that only then a frame shows what they are on. A finger or
    // the mouse takes the mark away again, also where the game itself has put the focus.
    internal sealed class KeysInUse : IDisposable
    {
        internal const string Mark = "with-keys";

        private readonly VisualElement _root;

        internal KeysInUse(VisualElement root)
        {
            _root = root;
            _root.RegisterCallback<NavigationMoveEvent>(Begin, TrickleDown.TrickleDown);
            _root.RegisterCallback<NavigationSubmitEvent>(Begin, TrickleDown.TrickleDown);
            _root.RegisterCallback<PointerDownEvent>(End, TrickleDown.TrickleDown);
        }

        public void Dispose()
        {
            _root.UnregisterCallback<NavigationMoveEvent>(Begin, TrickleDown.TrickleDown);
            _root.UnregisterCallback<NavigationSubmitEvent>(Begin, TrickleDown.TrickleDown);
            _root.UnregisterCallback<PointerDownEvent>(End, TrickleDown.TrickleDown);
            _root.RemoveFromClassList(Mark);
        }

        private void Begin(EventBase evt)
        {
            _root.AddToClassList(Mark);
        }

        private void End(PointerDownEvent evt)
        {
            _root.RemoveFromClassList(Mark);
        }
    }
}
