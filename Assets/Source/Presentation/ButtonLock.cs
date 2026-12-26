using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Locks a button, or all on a panel, and sets them free. Their colours change softly, but only then: a press, the mouse,
    // another role and the lump of a row are followed at once, as ever.
    internal static class ButtonLock
    {
        private const string Changing = "locking";
        // The sheet takes 0.15 s, and the first frames can be long.
        private const long Milliseconds = 250;

        internal static void Set(VisualElement element, bool enabled)
        {
            if (element.enabledSelf == enabled)
            {
                return;
            }
            element.AddToClassList(Changing);
            element.SetEnabled(enabled);
            element.schedule.Execute(() => element.RemoveFromClassList(Changing)).StartingIn(Milliseconds);
        }
    }
}
