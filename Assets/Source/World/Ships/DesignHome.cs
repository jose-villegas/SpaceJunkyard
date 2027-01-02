using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // Which design the ship on the bench is, and what of it was last opened or saved. Every step of the draft knows its home,
    // so Undo never leaves one design's ship under another one's file.
    internal sealed class DesignHome
    {
        private readonly bool _builtIn;
        // Null once its file is gone, when nothing of it is saved.
        private string _kept;

        // Null while the ship is in no file.
        internal string Path { get; private set; }
        internal string Name { get; private set; }
        // The player chose the name of this unsaved ship, so saving asks about a conflict instead of numbering it.
        internal bool Named { get; set; }

        internal DesignHome(ShipBlueprint ship, bool builtIn = false)
        {
            _builtIn = builtIn;
            Accept(ship);
        }

        internal void Keep(string path, ShipBlueprint ship)
        {
            Path = path;
            Accept(ship);
        }

        // Only the name in the file.
        internal void Rename(string name)
        {
            var ship = JsonUtility.FromJson<ShipBlueprint>(_kept);
            ship.Name = name;
            Accept(ship);
        }

        // Its file is gone. The ship stays, and is now in no file.
        internal void Forget()
        {
            (Path, _kept) = (null, null);
        }

        // Whether the ship has something that would be lost with it.
        internal bool Differs(ShipBlueprint ship) => _kept != Words(ship);

        // An edited one is a new ship, and the built-in design can be opened again.
        internal bool IsBuiltIn(ShipBlueprint ship) => _builtIn && Path == null && !Differs(ship);

        private void Accept(ShipBlueprint ship)
        {
            (Name, _kept) = (ship.Name, Words(ship));
        }

        // The join for parts still to come changes nothing on the ship.
        private static string Words(ShipBlueprint ship)
        {
            var copy = JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(ship));
            copy.Join = default;
            return JsonUtility.ToJson(copy);
        }
    }
}
