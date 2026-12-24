using SpaceJunkyard.World.Dynamics.Orbiting;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // Every number that decides how fast a player gets on, in one place to tune. What the parts cost and weigh is in the
    // ShipCatalog.
    [CreateAssetMenu(menuName = "Space Junkyard/Economy")]
    internal sealed class Economy : ScriptableObject
    {
        [SerializeField, Min(0), Tooltip("What a new game starts with.")] private int _funds = 1000;
        [SerializeField, Min(1), Tooltip("What a habitat pays for a cell.")] private int _pricePerCell = 10;
        [SerializeField, Min(0), Tooltip("What a station charges for building a ship, on top of its parts.")] private int _yardFee;
        [SerializeField, Min(1), Tooltip("Ships a player can have at once.")] private int _mostShips = 2;
        [Header("Weight, in tonnes. What the parts weigh is in the ShipCatalog.")]
        [SerializeField, Min(0)] private float _cellWeight = 0.1f;
        [SerializeField, Min(0.001f), Tooltip("One unit of fuel. A standard tank holds 0.15.")] private float _fuelWeight = 13.333333f;
        [SerializeField, Min(0.001f), Tooltip("Higher makes every tank last longer.")] private float _exhaustSpeed = 0.73f;
        [SerializeField, Min(0.001f), Tooltip("Ships of this weight burn for as long as the ShipCatalog says.")] private float _ratedWeight = 9.6f;
        [Header("Energy")]
        [SerializeField, Min(0), Tooltip("For each burn, and a trip has two. The hull's battery holds 180.")] private float _ignitionEnergy = 10;

        internal int Funds => _funds;
        internal int PricePerCell => _pricePerCell;
        internal int YardFee => _yardFee;
        internal int MostShips => _mostShips;
        internal float IgnitionEnergy => _ignitionEnergy;
        // For a ship without parts.
        internal ShipWeight Weight => new()
        {
            PerCell = _cellWeight, PerFuel = _fuelWeight, Exhaust = _exhaustSpeed, Rated = _ratedWeight
        };
    }
}
