namespace SpaceJunkyard.Presentation
{
    internal enum MessageLevel
    {
        Info,
        // It works, but the player should know, or it is not finished.
        Warning,
        // Built wrong, or what the player asked for failed.
        Error
    }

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
