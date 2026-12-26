using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal enum LightPart
    {
        Inside,
        Ring,
        Outside,
        OutsideRing
    }

    internal enum LightColour
    {
        // The layer's own: light and dark belong to the skin.
        Own,
        // The lower edge of the element, so every role of a button brings its own shade.
        Lip,
        // The rest of its edge, such as the ring of a chosen tile.
        Rim
    }

    // One soft edge, in points. Offset, blur and spread mean what they do in a box-shadow of CSS.
    [Serializable]
    internal struct LightLayer
    {
        public LightPart Part;
        public Vector2 Offset;
        [Min(0)] public float Blur;
        public float Spread;
        public LightColour Colour;
        public Color Own;
        [Range(0, 1.5f)] public float Strength;
        // Follows --shine of the element, as a bright face needs more light to show it.
        public bool Shines;
    }

    // The form of one kind of surface. A style sheet names it with --kind.
    [Serializable]
    internal sealed class FaceKind
    {
        public string Name;
        // The one on top comes first.
        public LightLayer[] Layers = Array.Empty<LightLayer>();
        [Header("Broad light over the face, and the shade across from it")]
        [Range(0, 1)] public float Broad;
        public bool BroadShines;
        public LightColour ShadeColour;
        public Color ShadeOwn;
        [Range(0, 1)] public float Shade;
        // How far across the face the shade begins.
        [Range(0, 1)] public float ShadeFrom;
        // Clockwise from straight up, the way the light runs, in degrees.
        public float Angle;
        // Light above and dark below, as on a roll.
        public bool Roll;
    }

    // How light falls on every surface of the UI, as data of a skin. The palette names the one that belongs to it. It knows no
    // colour of a value or a button: those come from the element.
    [CreateAssetMenu(menuName = "SpaceJunkyard/Skin light")]
    internal sealed class SkinLight : ScriptableObject
    {
        // 0 draws nothing at all.
        [Range(0, 1)] public float Strength = 1;
        public FaceKind[] Kinds = Array.Empty<FaceKind>();

        private static readonly CustomStyleProperty<SkinLight> Named = new("--light");

        private Dictionary<string, FaceKind> _byName;

        private void OnValidate()
        {
            _byName = null;
        }

        // From the root of a screen, where its palette is. None without a skin that has light.
        internal static SkinLight Of(VisualElement root)
        {
            return root.customStyle.TryGetValue(Named, out var light) ? light : null;
        }

        internal FaceKind Find(string kind)
        {
            if (_byName == null)
            {
                _byName = new Dictionary<string, FaceKind>();
                foreach (var each in Kinds)
                {
                    _byName.Add(each.Name, each);
                }
            }
            return kind != null && _byName.TryGetValue(kind, out var found) ? found : null;
        }
    }
}
