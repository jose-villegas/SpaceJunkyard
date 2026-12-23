using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // Every number that decides how fast a player gets on, in one place to tune. What the parts cost is in the ShipCatalog.
    [CreateAssetMenu(menuName = "Space Junkyard/Economy")]
    internal sealed class Economy : ScriptableObject
    {
        [SerializeField, Min(0), Tooltip("What a new game starts with.")] private int _funds = 1000;
        [SerializeField, Min(1), Tooltip("What a habitat pays for a cell.")] private int _pricePerCell = 10;
        [SerializeField, Min(0), Tooltip("What a station charges for building a ship, on top of its parts.")] private int _yardFee;
        [SerializeField, Min(1), Tooltip("Ships a player can have at once.")] private int _mostShips = 2;

        internal int Funds => _funds;
        internal int PricePerCell => _pricePerCell;
        internal int YardFee => _yardFee;
        internal int MostShips => _mostShips;
    }
}
