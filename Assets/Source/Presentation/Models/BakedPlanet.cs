using UnityEngine;

namespace SpaceJunkyard.Presentation.Models
{
    // A planet definition worked out to what is drawn. The meshes count in diameters of the ball at sea level, as the scene
    // scales them.
    internal sealed class BakedPlanet : ScriptableObject
    {
        // At sea level, in the units of the world.
        public float Radius;
        // How far its highest mountain or cloud is from the middle.
        public float Highest;
        // Its colours are roots of what is drawn without the map. Alpha is how open a corner is to the sky.
        public Mesh Ground;
        public Mesh Clouds;
        // Looked up by the direction from the middle: the finished colours, water included, see PlanetPaint. Alpha is how much of
        // the clay is not glazed.
        public Cubemap Map;
        public Material GroundMaterial;
        public Material CloudsMaterial;
    }
}
