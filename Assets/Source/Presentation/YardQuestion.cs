using System;

namespace SpaceJunkyard.Presentation
{
    // What the yard asks before it does something that cannot be taken back lightly.
    internal struct YardQuestion
    {
        // Keys of its texts: the question, what to know before answering, and the button that agrees.
        internal string Ask;
        internal string Note;
        internal string Yes;
        internal Action Agreed;
        // What the question is about, for one that asks for a name.
        internal string Name;
        // Tells it from others of that name. Null if there are none.
        internal string Time;
        // Undo does not bring back what goes.
        internal bool ForGood;
        // It was asked from the list of designs, so the keys return there.
        internal bool InList;
    }
}
