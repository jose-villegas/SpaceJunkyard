using System;
using SpaceJunkyard.Presentation.UI.Messages;

namespace SpaceJunkyard.Presentation.Yard
{
    internal readonly struct YardMessage
    {
        internal readonly MessageLevel Level;
        internal readonly string Text;
        internal readonly Action Focus;

        internal YardMessage(MessageLevel level, string text, Action focus = null)
        {
            Level = level;
            Text = text;
            Focus = focus;
        }
    }
}
