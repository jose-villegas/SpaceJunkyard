using System;

namespace SpaceJunkyard.Presentation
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
