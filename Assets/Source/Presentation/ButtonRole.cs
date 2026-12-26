using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // What the tap on a button does, as the class that gives it its colours. Every button has exactly one. Pick it by what
    // happens, never by the colour, and if two fit, take the heavier loss.
    internal static class ButtonRole
    {
        // Goes on, or keeps.
        internal const string Go = "does-go";
        // Keeps, beside a stronger step.
        internal const string GoLight = "sign-go";
        // Moves money at once.
        internal const string Trade = "does-trade";
        // Takes away for good. Only as an answer.
        internal const string Take = "does-take";
        // Takes away what Undo brings back, or asks first.
        internal const string TakeLight = "sign-take";
        // Nothing is won or lost.
        internal const string Plain = "plain";
        // Does not work now, and a tap says why.
        internal const string Refused = "refused";
        // One of several, or on and off. The chosen one lights up.
        internal const string Choice = "choice";

        internal static readonly IReadOnlyList<string> All = new[] { Go, GoLight, Trade, Take, TakeLight, Plain, Refused, Choice };

        // Chosen, open or set, or no longer, as the class that the sheet knows for it.
        internal static void Mark(VisualElement button, string state, bool on)
        {
            if (button.ClassListContains(state) != on)
            {
                button.EnableInClassList(state, on);
                // For the corners of its lower edge: ButtonLock.
                button.MarkDirtyRepaint();
            }
        }

        // In place of the one it had.
        internal static void Give(Button button, string role)
        {
            if (button.ClassListContains(role))
            {
                return;
            }
            foreach (var each in All)
            {
                button.EnableInClassList(each, each == role);
            }
            // For the corners of its lower edge: ButtonLock.
            button.MarkDirtyRepaint();
        }
    }
}
