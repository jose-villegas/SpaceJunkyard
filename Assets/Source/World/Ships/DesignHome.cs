namespace SpaceJunkyard.World.Ships
{
    // Which design the ship on the bench is. Every step of the draft knows its home, so Undo never leaves one design's ship
    // under another one's file.
    internal sealed class DesignHome
    {
        // Null while the ship is in no file.
        internal string Path { get; private set; }
        internal string Name { get; private set; }
        // The player chose the name of this unsaved ship, so saving asks about a conflict instead of numbering it.
        internal bool Named { get; set; }

        internal DesignHome(string name)
        {
            Name = name;
        }

        internal void Keep(string path, string name)
        {
            (Path, Name) = (path, name);
        }

        // Its file is gone. The ship stays, and is now in no file.
        internal void Forget()
        {
            Path = null;
        }
    }
}
