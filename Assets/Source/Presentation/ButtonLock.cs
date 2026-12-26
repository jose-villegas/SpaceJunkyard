using System.Runtime.CompilerServices;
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
