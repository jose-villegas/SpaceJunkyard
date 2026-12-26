using System.Runtime.CompilerServices;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Locks a button, which turns grey, or a whole screen, which dims as one while its buttons keep their look. That changes
    // softly, but only then: a press, the mouse, another role and the lump of a row are followed at once, as ever.
    internal static class ButtonLock
    {
        // Unity's own class for it goes while the screen around the button is locked too.
        internal const string Locked = "locked";
        private const string Changing = "locking";
        // As long as in the sheet. Any longer, and the corners of the lower edge show the old colour beside the new one.
        internal const long Milliseconds = 150;
        // One for each element, begun anew by every change, or the first would end the second.
        private static readonly ConditionalWeakTable<VisualElement, IVisualElementScheduledItem> Ends = new();

        internal static void Set(VisualElement element, bool enabled)
        {
            if (element.enabledSelf == enabled)
            {
                return;
            }
            element.AddToClassList(Changing);
            element.SetEnabled(enabled);
            if (element is Button)
            {
                element.EnableInClassList(Locked, !enabled);
            }
            if (!Ends.TryGetValue(element, out var end))
            {
                end = element.schedule.Execute(() => End(element));
                Ends.Add(element, end);
            }
            end.ExecuteLater(Milliseconds);
        }

        // Once an element has changed its colours softly, Unity no longer draws it anew for another colour. It only passes on
        // those of the edges that have a width, and the round corners of the lower edge take theirs from the sides.
        private static void End(VisualElement element)
        {
            element.RemoveFromClassList(Changing);
            element.MarkDirtyRepaint();
        }
    }
}
