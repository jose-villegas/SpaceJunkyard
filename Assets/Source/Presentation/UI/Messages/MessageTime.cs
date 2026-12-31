using System;
using SpaceJunkyard.Presentation.UI.Controls;

namespace SpaceJunkyard.Presentation.UI.Messages
{
    // Why a message left.
    internal enum MessageEnd
    {
        // Its time was up.
        Over,
        // The player did what it says.
        Done,
        // The reason for the error is gone.
        Solved,
        SentAway,
        // Something else needs its place, or its screen closed.
        Aside,
        // A newer one took its place.
        Replaced
    }

    // How long a message stays, for everything that pops up. Whoever shows the message calls Pass every frame with the
    // real time that went by, also while the game runs faster or stands still.
    internal sealed class MessageTime
    {
        // Nobody reads while the app is in the background, so the first frame after it counts no more than this.
        internal const double LongestStep = 0.25;
        private const double Glance = 3;
        private const double PerLetter = 0.06;

        private double _left;
        private double _whole;

        // The pointer has moved onto the message, or a finger holds it.
        internal bool Held { get; set; }
        // Until its reason is gone.
        internal bool Lasts { get; private set; }
        internal bool Over => !Lasts && _left <= 0;
        // Of the time to read it, in seconds.
        internal double Left => Math.Max(_left, 0);

        // How long a message stays that leaves by itself, in seconds.
        internal static double Seconds(MessageLevel level, string words, bool readAloud)
        {
            var letters = 0;
            foreach (var letter in RoleText.Bare(words))
            {
                // A sign of these scripts says about as much as two letters. The second half of a pair is no letter.
                letters += char.IsLowSurrogate(letter) ? 0 : IsDense(letter) ? 2 : 1;
            }
            var seconds = Glance + PerLetter * letters;
            seconds *= level == MessageLevel.Info ? 1 : 2;
            return readAloud ? 2 * seconds : seconds;
        }

        // Every message leaves by itself unless it is asked to stay until its reason is gone.
        internal void Start(MessageLevel level, string words, bool readAloud, bool stays = false, double? remaining = null)
        {
            Held = false;
            Lasts = stays;
            _whole = Seconds(level, words, readAloud);
            _left = remaining ?? _whole;
        }

        internal void Extend()
        {
            _left = Math.Max(_left, _whole);
        }

        internal void Pass(double seconds)
        {
            if (!Held)
            {
                _left -= Math.Clamp(seconds, 0, LongestStep);
            }
        }

        private static bool IsDense(char letter)
        {
            // Kana to the Chinese signs, then Hangul.
            return letter is >= '\u3040' and <= '\u9fff' or >= '\uac00' and <= '\ud7af';
        }
    }
}
