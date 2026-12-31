using System.Collections.Generic;

namespace SpaceJunkyard.Presentation.UI.Messages
{
    internal enum MessageLevel
    {
        Info,
        // It works, but the player should know, or it is not finished.
        Warning,
        // Built wrong, or what the player asked for failed.
        Error
    }

    internal static class MessageLevels
    {
        // The style of each level.
        internal static readonly Dictionary<MessageLevel, string> Looks = new()
        {
            [MessageLevel.Info] = "info", [MessageLevel.Warning] = "warning", [MessageLevel.Error] = "error"
        };
    }
}
