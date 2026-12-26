namespace SpaceJunkyard.Presentation
{
    internal readonly struct YardMessage
    {
        internal readonly MessageLevel Level;
        internal readonly string Text;

        internal YardMessage(MessageLevel level, string text)
        {
            Level = level;
            Text = text;
        }
    }
}
