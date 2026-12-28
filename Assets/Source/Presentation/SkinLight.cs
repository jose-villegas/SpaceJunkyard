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
        // The narrow light and the lower edge of the tone that the element names, so every role of a button brings its own.
        Glint,
        Low,
        // The edge of the element itself, such as the ring of a chosen tile.
        Rim
    }

    internal enum FaceShade
    {
        None,
        Tone,
        Own,
        // From one colour through the face to another, as on what is pushed in.
        Through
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
        [Range(0, 1)] public float Strength;
    }

    // The form of one kind of surface. A style sheet names it with --kind.
    [Serializable]
    internal sealed class FaceKind
    {
        public string Name;
        // The one on top comes first.
        public LightLayer[] Layers = Array.Empty<LightLayer>();
        // How much of the broad light of the tone it takes.
        [Range(0, 1)] public float Broad;
        public FaceShade Shade;
        public Color ShadeOwn;
        // How far across the face the shade begins.
        [Range(0, 1)] public float ShadeFrom;
        // Clockwise from straight up, the way the light runs, in degrees.
        public float Angle;
        // Light above and dark below, as on a roll.
        public bool Roll;
        // Where the way through the face ends.
        public Color End;

        // Of a roll bent to a full circle: the radius to its middle and half its width, in points. A dot has no radius.
        [NonSerialized] internal Vector2 Round;

        // A bent roll takes the bead's light and shadow, brought closer to its narrow edge.
        internal FaceKind Bent(string name, Vector2 round, bool ghost)
        {
            var layers = (LightLayer[])Layers.Clone();
            for (var i = 0; i < layers.Length; i++)
            {
                ref var layer = ref layers[i];
                var drop = layer.Part == LightPart.Outside;
                if (drop && ghost)
                {
                    // A thin contour keeps the darker clay visible over any ground without casting a shadow.
                    layer = new LightLayer { Part = LightPart.OutsideRing, Own = layer.Own, Spread = 1.15f, Strength = 1 };
                    continue;
                }
                layer.Offset *= drop ? 0.28f : 0.72f;
                layer.Blur *= drop ? 0.44f : 0.72f;
                if (drop)
                {
                    layer.Spread += 1.65f;
                }
            }
            return new FaceKind { Name = ghost ? $"{name}-ghost" : name, Layers = layers, Round = round };
        }
    }

    // Clay of one colour in the light. A style sheet names it with --tone, by what the face is for: two roles may share a face and
    // differ in their shade. Light and shade are finished colours, never laid over the face again, so nothing turns grey.
    [Serializable]
    internal struct FaceTone
    {
        public string Name;
        // The face that the rest was chosen for.
        public Color Face;
        public Color Light;
        public Color Shade;
        // Laid over at the strength of their layers.
        public Color Glint;
        public Color Low;

        // The same light on another face, as under the mouse or in another palette: as much lighter and darker as here.
        internal FaceTone On(Color face)
        {
            Color32 now = face, chosen = Face;
            if ((now.r, now.g, now.b) == (chosen.r, chosen.g, chosen.b))
            {
                return this;
            }
            var way = Oklab.From(face) - Oklab.From(Face);
            var tone = this;
            tone.Face = face;
            tone.Light = Oklab.To(Oklab.From(Light) + way);
            tone.Shade = Oklab.To(Oklab.From(Shade) + way);
            return tone;
        }
    }

    // How light falls on every surface of the UI, as data of a skin. The palette names the one that belongs to it.
    [CreateAssetMenu(menuName = "SpaceJunkyard/Skin light")]
    internal sealed class SkinLight : ScriptableObject
    {
        public FaceKind[] Kinds = Array.Empty<FaceKind>();
        public FaceTone[] Tones = Array.Empty<FaceTone>();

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
                if (_byName.TryGetValue("bead", out var bead))
                {
                    Bend("corner", default);
                    Bend("ring", new Vector2(FaceRows.RingRadius, FaceRows.RingWidth));
                    Bend("dot", new Vector2(0, FaceRows.DotRadius));

                    void Bend(string name, Vector2 round)
                    {
                        _byName.TryAdd(name, bead.Bent(name, round, false));
                        _byName.TryAdd($"{name}-ghost", bead.Bent(name, round, true));
                    }
                }
            }
            return kind != null && _byName.TryGetValue(kind, out var found) ? found : null;
        }

        internal FaceTone? Tone(string tone)
        {
            var at = Array.FindIndex(Tones, each => each.Name == tone);
            return at < 0 ? null : Tones[at];
        }
    }
}
