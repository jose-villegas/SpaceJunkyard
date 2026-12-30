using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    internal struct ShipDrive : IComponentData
    {
        internal float3 Forward;
        internal CentreOfMass Mass;
    }

    [InternalBufferCapacity(2)]
    internal struct ShipEngine : IBufferElementData
    {
        internal int Part;
        internal float3 Place;
        // Of the push, which may lean away from the part's own line.
        internal float3 Direction;
        // Full thrust in inverse rated burn seconds. The solver scales all engines by the same factor.
        internal float FullPush;
        // The present throttle setting. OrbitTransfer decides when the engines are lit.
        internal float Throttle;
    }

    // Carries a finished design between the yard or loading worker and the entity that wears it.
    internal readonly struct DriveSetup
    {
        internal readonly ShipDrive Drive;
        internal readonly ShipEngine[] Engines;
        internal readonly ShipBalance Balance;

        internal DriveSetup(ShipDrive drive, ShipEngine[] engines, ShipBalance balance)
        {
            Drive = drive;
            Engines = engines;
            Balance = balance;
        }
    }
}
