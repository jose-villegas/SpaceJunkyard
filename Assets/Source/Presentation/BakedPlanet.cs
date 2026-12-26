using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // A planet definition worked out to what is drawn. The meshes count in diameters of the ball at sea level, as the scene
    // scales them.
    internal sealed class BakedPlanet : ScriptableObject
    {
        // At sea level, in the units of the world.
        public float Radius;
        // How far its highest mountain or cloud is from the middle.
        public float Highest;
        // Red of the colours is how open a corner is to the sky.
        public Mesh Ground;
        public Mesh Clouds;
        // Looked up by the direction from the middle. Red is the way to the coast, positive on land. Green is the way to the
        // edge of a wood where positive, of dry land where negative. Blue is the way to the edge of the ice, positive on it.
        // They are packed, see PlanetBake.Pack. Alpha is how high a mountain rises above the land, 1 for two units.
        public Cubemap Map;
        public Material GroundMaterial;
        public Material CloudsMaterial;
    }
}
