using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // A station that lends its yard: it builds ships for the player and charges for that.
    internal struct ShipBuilder : IComponentData
    {
        // On top of the parts.
        public int Fee;
        // Zero as long as it is not the player's own.
        public int Owner;
    }

    [RequireComponent(typeof(CargoBuyerAuthoring))]
    internal sealed class ShipBuilderAuthoring : MonoBehaviour
    {
        [SerializeField] private Economy _economy;

        private sealed class Baker : Baker<ShipBuilderAuthoring>
        {
            public override void Bake(ShipBuilderAuthoring authoring)
            {
                var economy = DependsOn(authoring._economy);
                if (economy != null)
                {
                    AddComponent(GetEntity(TransformUsageFlags.Dynamic), new ShipBuilder { Fee = economy.YardFee });
                }
            }
        }
    }
}
