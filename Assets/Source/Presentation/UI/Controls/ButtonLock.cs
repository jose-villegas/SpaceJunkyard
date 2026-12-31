using System.Runtime.CompilerServices;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // Locks a button, which turns grey, or a whole screen, which dims as one while its buttons keep their look. That changes
    // softly, but only then: a press, the mouse, another role and the lump of a row are followed at once, as ever.
    internal static class ButtonLock
    {
        // Unity's own class for it goes while the screen around the button is locked too.
        internal const string Locked = "locked";
        private const string Changing = "locking";
        // As long as in the sheet.
        internal const long Milliseconds = 150;
        // One for each element, begun anew by every change, or the first would end the second.
        private static readonly ConditionalWeakTable<VisualElement, IVisualElementScheduledItem> Ends = new();

        internal static void Set(VisualElement element, bool enabled)
        {
            if (element.enabledSelf == enabled)
            {
                return;
            }
            Soften(element);
            element.SetEnabled(enabled);
            if (element is Button)
            {
                element.EnableInClassList(Locked, !enabled);
            }
        }

        // The colours of what changes now go over softly. Set does it by itself.
        internal static void Soften(VisualElement element)
        {
            element.AddToClassList(Changing);
            if (!Ends.TryGetValue(element, out var end))
            {
                end = element.schedule.Execute(() => element.RemoveFromClassList(Changing));
                Ends.Add(element, end);
            }
            end.ExecuteLater(Milliseconds);
        }
    }
}
