using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Spacing
{
    public struct GarbagePatch : IOrbitalPatch
    {
        public OrbitableAreaType OrbitableAreaType => OrbitableAreaType.Gargabe;
        public Entity Body { get; }
        public GarbagePatchesSpawnerConfiguration SpawnConfiguration { get; }
        public float PatchSize { get; }
        public bool IsActive { get; set; }
        public PatchedOrbitAreaConfigurationEntry PatchedOrbitConfiguration { get; }
        public int PatchIndex { get; }
        public bool IsOccupied { get; set; }
        // The station leads its debris by two fifths of the reserved arc.
        public double PocketAngle => -0.4 * PatchedOrbitConfiguration.PerPatchOccupation *
            (2 * math.PI_DBL / PatchedOrbitConfiguration.PatchCount);
        public float3 PocketCenter => new float3((float)math.sin(PocketAngle), 0,
            (float)math.cos(PocketAngle) - 1) * PatchedOrbitConfiguration.CenterHeight;

        public GarbagePatch(Entity body, GarbagePatchesSpawnerConfiguration spawn,
            PatchedOrbitAreaConfigurationEntry patchedConfiguration, float patchSize,
            int patchIndex)
        {
            Body = body;
            SpawnConfiguration = spawn;
            PatchSize = patchSize;
            IsActive = false;
            IsOccupied = false;
            PatchIndex = patchIndex;
            PatchedOrbitConfiguration = patchedConfiguration;
        }

        internal Orbiter PocketOrbit(Orbiter station)
        {
            return station.Offset(PocketAngle);
        }
    }
}
