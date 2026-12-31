using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // The finished colours of one surface, four points at a time, so that each pixel of a face is drawn once. Plain data, so that a
    // job can work with it. Mixed in sRGB, as the look was drawn: every step of a fade is right, not only its end.
    internal struct FacePaint
    {
        // A blurred edge ends this many times its blur to each side.
        private const float Reach = 1.35f;
        // Where a shade that runs through the face has its very colour, as a share of the way.
        private const float Middle = 0.46f;
        // Shadows are blended by the game, in linear light, so they are fitted to what mostly lies behind them.
        private static readonly Color Behind = new(0.24f, 0.27f, 0.42f);

        // One soft edge with its colour of this very face.
        private struct Layer
        {
            internal bool IsRing;
            internal float2 Offset;
            // The blur as a share, one over the points.
            internal float Blur, Sharpness, Spread, Strength;
            // Of a shadow in linear light, with the strength that goes with it.
            internal float3 Colour;

            internal float Furthest(float pixel) => Spread + (IsRing ? pixel : math.length(Offset) + Reach * Blur);
        }

        // The lowest comes first.
        private FixedList512Bytes<Layer> _inside, _outside;
        private readonly bool _through, _roll, _shadeEases;
        private readonly float3 _face, _light, _shade, _end;
        // What a point is multiplied with and what is added, to get the way of the shade and of the broad light over the face.
        private readonly float3 _shadeWay;
        private readonly float3 _lightWay;
        private readonly float _down;
        private readonly float _pixel;

        // How far the light at the edge reaches inwards. Deeper there is only broad light.
        internal readonly float Deepest;
        // How far any shadow reaches.
        internal readonly float Furthest;
        internal readonly bool Corner;
        // As in its kind.
        internal readonly float Round;

        // Without a tone only the skin's own layers show. The size is in points, and so is a pixel.
        internal FacePaint(FaceKind kind, FaceTone? wanted, Color face, Color rim, Vector2 size, float pixel)
        {
            var tone = wanted?.On(face);
            Corner = kind.Name is "corner" or "corner-ghost";
            Round = kind.Round;
            (_pixel, _roll, _through) = (pixel, kind.Roll, kind.Shade == FaceShade.Through);
            _face = Plain(face);
            _light = tone is { } lit ? math.lerp(_face, Plain(lit.Light), kind.Broad) : _face;
            _shade = kind.Shade is FaceShade.Own or FaceShade.Through ? Plain(kind.ShadeOwn) : kind.Shade == FaceShade.Tone && tone is { } dark ? Plain(dark.Shade) : _face;
            _end = Plain(kind.End);
            math.sincos(math.radians(kind.Angle), out var across, out var up);
            var run = new float2(across, -up) / math.dot(size, math.abs(new float2(across, up)));
            // Through the middle of the face it is half way.
            _shadeWay = new float3(run, 0.5f - math.dot(size, run) / 2 - kind.ShadeFrom) / (1 - kind.ShadeFrom);
            _shadeEases = kind.ShadeFrom > 0;
            _lightWay = new float3(1 / (1.05f * size.x), -0.3f / 1.05f, 1 / (0.78f * size.y));
            _down = 1 / size.y;
            (_inside, _outside, Deepest, Furthest) = (default, default, DeepestOf(kind, pixel), 0);
            for (var i = kind.Layers.Length - 1; i >= 0; i--)
            {
                var from = kind.Layers[i];
                var own = from.Colour switch
                {
                    LightColour.Glint => tone?.Glint,
                    LightColour.Low => tone?.Low,
                    LightColour.Rim => rim,
                    _ => from.Own
                };
                if (own is not { } colour)
                {
                    continue;
                }
                var layer = new Layer
                {
                    // A blur is never sharper than a pixel.
                    IsRing = from.Part is LightPart.Ring or LightPart.OutsideRing, Offset = from.Offset, Blur = from.Blur,
                    Sharpness = 1 / math.max(from.Blur, pixel / 2), Spread = from.Spread,
                    Strength = from.Strength, Colour = Plain(colour)
                };
                if (from.Part is LightPart.Inside or LightPart.Ring)
                {
                    _inside.Add(layer);
                }
                else
                {
                    layer.Strength = InLinear(colour, from.Strength);
                    layer.Colour = Plain(colour.linear);
                    _outside.Add(layer);
                    Furthest = math.max(Furthest, layer.Furthest(pixel));
                }
            }
        }

        // Whatever its colours, so that nobody has to work those out to ask for it.
        internal static float DeepestOf(FaceKind kind, float pixel)
        {
            var most = 0f;
            foreach (var layer in kind.Layers)
            {
                if (layer.Part is LightPart.Inside or LightPart.Ring)
                {
                    most = math.max(most, layer.Spread + (layer.Part == LightPart.Ring ? pixel : layer.Offset.magnitude + Reach * layer.Blur));
                }
            }
            return most;
        }

        // The colour at a point, in points from the upper left. Depth is the way to the edge and out the direction straight to it.
        internal Color Inside(Vector2 at, float depth, Vector2 way)
        {
            var (rest, over) = Light(depth, way.x, way.y);
            var colour = Broad(at.x, at.y) * new float4x3(rest, rest, rest) + over;
            return new Color(colour.c0.x, colour.c1.x, colour.c2.x);
        }

        // The shadow at this distance from the edge, in linear light: colour times alpha, and alpha.
        internal Color Outside(float distance, Vector2 way)
        {
            var sum = Outside(distance, way.x, way.y);
            return new Color(sum.c0.x, sum.c1.x, sum.c2.x, sum.c3.x);
        }

        // How far the shadow falls to one side.
        internal float Shadow(Vector2 way)
        {
            var most = 0f;
            for (var i = 0; i < _outside.Length; i++)
            {
                var layer = _outside[i];
                most = math.max(most, layer.Spread + (layer.IsRing ? _pixel : math.dot(layer.Offset, way) + Reach * layer.Blur));
            }
            return most;
        }

        // The face with its broad light and shade. Each column is one part of the colour, each row one of the four points.
        internal readonly float4x3 Broad(float4 x, float4 y)
        {
            var dark = x * _shadeWay.x + (y * _shadeWay.y + _shadeWay.z);
            if (_through)
            {
                dark = math.saturate(dark);
                return Either(Mix(_shade, _face, dark / Middle), Mix(_face, _end, (dark - Middle) / (1 - Middle)), dark < Middle);
            }
            if (_roll)
            {
                var down = y * _down;
                return Mix(Mix(_face, _shade, math.saturate((down - 0.45f) / 0.55f)), _light, math.saturate(1 - down / 0.45f));
            }
            var (right, below) = (x * _lightWay.x + _lightWay.y, y * _lightWay.z);
            return Mix(Mix(_face, _shade, _shadeEases ? Ease(dark) : math.saturate(dark)), _light, Ease(1 - math.sqrt(right * right + below * below) / 0.72f));
        }

        // The light and shade at the edge: how much of the colour below they leave, and what they add to it.
        internal (float4 Kept, float4x3 Over) Light(float4 depth, float4 wayX, float4 wayY)
        {
            var (rest, over) = (new float4(1), float4x3.zero);
            if (math.all(depth >= Deepest))
            {
                return (rest, over);
            }
            for (var i = 0; i < _inside.Length; i++)
            {
                ref var layer = ref _inside.ElementAt(i);
                var share = layer.Strength * Share(layer, depth, wayX, wayY, -1);
                rest *= 1 - share;
                over = Mix(over, layer.Colour, share);
            }
            return (rest, over);
        }

        internal float4x4 Outside(float4 distance, float4 wayX, float4 wayY)
        {
            var sum = float4x4.zero;
            if (math.all(distance >= Furthest))
            {
                return sum;
            }
            for (var i = 0; i < _outside.Length; i++)
            {
                ref var layer = ref _outside.ElementAt(i);
                var alpha = layer.Strength * Share(layer, distance, wayX, wayY, 1);
                var rest = 1 - alpha;
                sum = new float4x4(layer.Colour.x * alpha + sum.c0 * rest, layer.Colour.y * alpha + sum.c1 * rest, layer.Colour.z * alpha + sum.c2 * rest,
                    alpha + sum.c3 * rest);
            }
            return sum;
        }

        internal static float4x3 Mix(in float4x3 from, in float4x3 to, float4 share)
        {
            return new float4x3(math.lerp(from.c0, to.c0, share), math.lerp(from.c1, to.c1, share), math.lerp(from.c2, to.c2, share));
        }

        private static float4x3 Mix(in float4x3 from, float3 to, float4 share) => Mix(from, All(to), share);

        private static float4x3 Mix(float3 from, float3 to, float4 share) => Mix(All(from), All(to), share);

        private static float4x3 All(float3 colour) => new(colour.x, colour.y, colour.z);

        private static float4x3 Either(in float4x3 no, in float4x3 yes, bool4 first)
        {
            return new float4x3(math.select(yes.c0, no.c0, first), math.select(yes.c1, no.c1, first), math.select(yes.c2, no.c2, first));
        }

        private static float3 Plain(Color colour) => new(colour.r, colour.g, colour.b);

        // Where a fade ends it bends softly, or the eye sees an edge.
        private static float4 Ease(float4 share)
        {
            const float soft = 0.3f;
            share = math.saturate(share);
            return math.select(share - soft / 2, share * share / (2 * soft), share < soft) / (1 - soft / 2);
        }

        // How much of a layer there is this far from the edge, inwards for light and outwards for a shadow.
        private readonly float4 Share(in Layer layer, float4 depth, float4 wayX, float4 wayY, float side)
        {
            if (layer.IsRing)
            {
                return math.saturate((layer.Spread - depth) / _pixel + 0.5f);
            }
            var middle = layer.Spread + side * (layer.Offset.x * wayX + layer.Offset.y * wayY);
            var from = (math.max(depth, 0) - middle) * layer.Sharpness;
            return math.select(Step(math.clamp(from, -Reach, Reach)), 0, middle * layer.Sharpness + Reach <= _pixel / 2 * layer.Sharpness | from >= Reach);
        }

        // From 1 to 0 across a blurred edge, as a Gaussian blur has it, to 0.0002 of it.
        private static float4 Step(float4 x)
        {
            var square = x * x;
            return 0.5f - x * ((((0.013579335f * square - 0.092637373f) * square + 0.281208566f) * square - 0.524075744f) * square + 0.802507648f);
        }

        // The strength that looks in linear light as this one does in sRGB.
        private static float InLinear(Color over, float alpha)
        {
            var (from, to, wanted) = (Plain(Behind.linear), Plain(over.linear), Plain(Color.Lerp(Behind, over, alpha).linear));
            var below = math.lengthsq(to - from);
            return below > 0.00001f ? math.saturate(math.dot(wanted - from, to - from) / below) : alpha;
        }
    }
}
