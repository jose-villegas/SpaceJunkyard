using System;
using System.Collections.Generic;

namespace SpaceJunkyard.Presentation
{
    // A tip about how the game is used, by the name it is remembered under.
    internal readonly struct TipEntry
    {
        internal readonly string Id;
        internal readonly MessageLevel Level;
        // One showing says it all, as there is nothing the player could do to show it has been understood.
        internal readonly bool Once;

        internal TipEntry(string id, MessageLevel level, bool once = false)
        {
            Id = id;
            Level = level;
            Once = once;
        }
    }

    // Why a tip left.
    internal enum TipEnd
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
        // A newer error took its place.
        Replaced
    }

    // Which tip may come, how long it stays, what takes its place and what is remembered. It draws nothing and reads no
    // clock: whoever shows the tips calls Tick every frame. One for the whole run of the game, across all screens.
    //
    // When something happens that a tip is about: Happen says whether it may come, the caller looks for a place, and only
    // with one does Show count it. An error without a place waits in Due.
    internal sealed class TipRules
    {
        // Between two tips, and before an error that was sent away may come again.
        internal const double Rest = 20;
        internal const int MostShowings = 3;
        internal const string Switch = "SpaceJunkyard.Tips";
        internal const string Memory = "SpaceJunkyard.Tip.";
        private const double Glance = 3;
        private const double PerLetter = 0.06;
        // Stands in the store in place of the number of showings.
        private const int Known = -1;

        private readonly IPreferences _store;
        private readonly Dictionary<string, State> _tips = new();
        private State _current;
        private State _waiting;
        private double _now;
        private double _left;
        private double _ended = double.NegativeInfinity;
        private bool _started;
        private bool _covered;

        internal event Action<string, TipEnd> Left;

        // The player's switch in the settings.
        internal bool On { get; private set; }

        // The tip on the screen. While a part is in the hand it is out of sight, and comes back for the rest of its time.
        internal string Current => _current?.Entry.Id;
        internal bool Visible => _current != null && !PartInHand;
        // Until its reason is gone. Only such a tip shows a handle to push it off with.
        internal bool Lasts => _current != null && _current.IsError;
        // An error that still needs a place.
        internal string Due => Free ? _waiting?.Entry.Id : null;

        // A finger or the mouse moves something. Nobody reads then, but an error answers what was just tried.
        internal bool Dragging { get; set; }
        internal bool PartInHand { get; set; }
        // The pointer has moved onto the tip, or a finger holds it.
        internal bool Held { get; set; }

        // A menu, a question or a list is open.
        internal bool Covered
        {
            get => _covered;
            set
            {
                _covered = value;
                if (value)
                {
                    StepAside();
                }
            }
        }

        private bool Free => On && !Covered && !PartInHand;

        internal TipRules(IEnumerable<TipEntry> tips, IPreferences store)
        {
            _store = store;
            On = store.GetInt(Switch, 1) != 0;
            foreach (var tip in tips)
            {
                var saved = store.GetInt(Memory + tip.Id, 0);
                _tips.Add(tip.Id, new State { Entry = tip, Showings = Math.Max(saved, 0), Done = saved == Known });
            }
        }

        // How long an info or a warning stays, in seconds.
        internal static double Seconds(MessageLevel level, string words, bool readAloud)
        {
            var letters = 0;
            foreach (var letter in words)
            {
                // A sign of these scripts says about as much as two letters. The second half of a pair is no letter.
                letters += char.IsLowSurrogate(letter) ? 0 : IsDense(letter) ? 2 : 1;
            }
            var seconds = Glance + PerLetter * letters;
            seconds *= level == MessageLevel.Warning ? 2 : 1;
            return readAloud ? 2 * seconds : seconds;
        }

        // Real time in seconds, also while the game runs faster or stands still.
        internal void Tick(double now)
        {
            var passed = _started ? Math.Max(now - _now, 0) : 0;
            _started = true;
            _now = now;
            if (_current == null || _current.IsError || Held || PartInHand)
            {
                return;
            }
            _left -= passed;
            if (_left <= 0)
            {
                End(TipEnd.Over);
            }
        }

        // Something happened that this tip is about. Says whether it may be shown now. An error that has to wait is kept,
        // everything else waits for its next occasion.
        internal bool Happen(string id)
        {
            var tip = _tips[id];
            if (!tip.IsError)
            {
                return MayCome(tip);
            }
            if (!On || tip.Done || tip == _current || _now - tip.SentAway < Rest)
            {
                return false;
            }
            _waiting = tip;
            return Free;
        }

        // It has a place and is on the screen now.
        internal void Show(string id, string words, bool readAloud = false)
        {
            var tip = _tips[id];
            if (tip.IsError ? Due != id : !MayCome(tip))
            {
                throw new InvalidOperationException($"The tip {id} may not come now");
            }
            if (_current != null)
            {
                TakeBack(_current);
                End(TipEnd.Replaced);
            }
            _waiting = null;
            _current = tip;
            Held = false;
            if (!tip.IsError)
            {
                _left = Seconds(tip.Entry.Level, words, readAloud);
                tip.ThisRun = true;
                tip.Showings++;
                Remember(tip);
            }
        }

        // The player did what the tip says, whether it was ever shown or not.
        internal void MarkDone(string id)
        {
            var tip = _tips[id];
            if (!tip.Done)
            {
                tip.Done = true;
                Remember(tip);
            }
            Drop(tip, TipEnd.Done);
        }

        // The reason for an error is gone. Other tips leave by themselves.
        internal void Solve(string id)
        {
            var tip = _tips[id];
            if (tip.IsError)
            {
                Drop(tip, TipEnd.Solved);
            }
        }

        // Swiped off, or its x was clicked. That is not the same as done.
        internal void SendAway()
        {
            if (_current != null)
            {
                _current.SentAway = _now;
                End(TipEnd.SentAway);
            }
        }

        // There is no room for it any more. An error comes back once there is.
        internal void StepAside()
        {
            if (_current == null)
            {
                return;
            }
            if (_current.IsError)
            {
                _waiting ??= _current;
            }
            End(TipEnd.Aside);
        }

        // Another screen opens. What was wrong on this one is over.
        internal void LeaveScreen()
        {
            _waiting = null;
            if (_current != null)
            {
                End(TipEnd.Aside);
            }
            Dragging = PartInHand = Held = _covered = false;
        }

        // Switched on again, all tips begin anew.
        internal void Choose(bool on)
        {
            if (on == On)
            {
                return;
            }
            On = on;
            _store.SetInt(Switch, on ? 1 : 0);
            _waiting = null;
            if (on)
            {
                foreach (var (id, tip) in _tips)
                {
                    tip.Forget();
                    _store.Delete(Memory + id);
                }
            }
            else if (_current != null)
            {
                End(TipEnd.Aside);
            }
            _store.Save();
        }

        private static bool IsDense(char letter)
        {
            // Kana to the Chinese signs, then Hangul.
            return letter is >= '\u3040' and <= '\u9fff' or >= '\uac00' and <= '\ud7af';
        }

        // An info or a warning. An error goes first.
        private bool MayCome(State tip)
        {
            return Free && !Dragging && _current == null && _waiting == null && !tip.Done && !tip.ThisRun &&
                tip.Showings < (tip.Entry.Once ? 1 : MostShowings) && _now - _ended >= Rest;
        }

        private void Drop(State tip, TipEnd why)
        {
            if (tip == _waiting)
            {
                _waiting = null;
            }
            if (tip == _current)
            {
                End(why);
            }
        }

        private void End(TipEnd why)
        {
            var id = Current;
            _current = null;
            _ended = _now;
            Held = false;
            Left?.Invoke(id, why);
        }

        // It was not there long enough to count.
        private void TakeBack(State tip)
        {
            if (!tip.IsError)
            {
                tip.ThisRun = false;
                tip.Showings--;
                Remember(tip);
            }
        }

        private void Remember(State tip)
        {
            _store.SetInt(Memory + tip.Entry.Id, tip.Done ? Known : tip.Showings);
            _store.Save();
        }

        private sealed class State
        {
            internal TipEntry Entry;
            internal int Showings;
            internal bool Done;
            internal bool ThisRun;
            internal double SentAway = double.NegativeInfinity;

            internal bool IsError => Entry.Level == MessageLevel.Error;

            internal void Forget()
            {
                Showings = 0;
                Done = ThisRun = false;
                SentAway = double.NegativeInfinity;
            }
        }
    }
}
