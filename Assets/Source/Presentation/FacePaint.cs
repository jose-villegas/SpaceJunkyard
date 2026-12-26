using System;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // The finished colours of one surface, point by point. Whoever draws it, as a mesh or as a picture, takes them from here, so that
    // each pixel of a face is drawn once. Mixed in sRGB, as the look was drawn: every step of a fade is right, not only its end.
    internal readonly struct FacePaint
    {
        // A blurred edge ends this many times its blur to each side.
        private const float Reach = 1.35f;
        // Where a shade that runs through the face has its very colour, as a share of the way.
        private const float Middle = 0.46f;
        // Shadows are blended by the game, in linear light, so they are fitted to what mostly lies behind them.
        private static readonly Color Behind = new(0.24f, 0.27f, 0.42f);

        private readonly FaceKind _kind;
        private readonly FaceTone? _tone;
        private readonly Color _face, _rim, _light, _shade;
        private readonly Vector2 _size;
        private readonly float _pixel;

        // Without a tone only the skin's own layers show. The size is in points, and so is a pixel.
        internal FacePaint(FaceKind kind, FaceTone? tone, Color face, Color rim, Vector2 size, float pixel)
        {
            (_kind, _tone, _face, _rim, _size, _pixel) = (kind, tone?.On(face), face, rim, size, pixel);
            _light = _tone is { } lit ? Color.Lerp(face, lit.Light, kind.Broad) : face;
            _shade = kind.Shade == FaceShade.Own ? kind.ShadeOwn : kind.Shade == FaceShade.Tone && _tone is { } dark ? dark.Shade : face;
        }

        // The colour at a point, in points from the upper left. Depth is the way to the edge and out the direction straight to it.
        internal Color Inside(Vector2 at, float depth, Vector2 way)
        {
            var (bright, dark) = Broad(at);
            var color = _kind.Shade == FaceShade.Through
                ? dark < Middle ? Color.Lerp(_kind.ShadeOwn, _face, dark / Middle) : Color.Lerp(_face, _kind.End, (dark - Middle) / (1 - Middle))
                : Color.Lerp(Color.Lerp(_face, _shade, dark), _light, bright);
            for (var i = _kind.Layers.Length - 1; i >= 0; i--)
            {
                var layer = _kind.Layers[i];
                if (layer.Part is LightPart.Inside or LightPart.Ring && Colour(layer) is { } over)
                {
                    color = Color.Lerp(color, over, layer.Strength * Share(layer, depth, way));
                }
            }
            color.a = 1;
            return color;
        }

        // The shadow at this distance from the edge, in linear light: colour times alpha, and alpha.
        internal Color Outside(float distance, Vector2 way)
        {
            var sum = Color.clear;
            for (var i = _kind.Layers.Length - 1; i >= 0; i--)
            {
                var layer = _kind.Layers[i];
                if (layer.Part is LightPart.Outside or LightPart.OutsideRing && Colour(layer) is { } over)
                {
                    var alpha = InLinear(over, layer.Strength) * Share(layer, distance, way);
                    var shadow = over.linear * alpha;
                    shadow.a = alpha;
                    sum = shadow + sum * (1 - alpha);
                }
            }
            return sum;
        }

        // How far the light at the edge reaches inwards. Deeper there is only broad light.
        internal float Deepest()
        {
            var most = 0f;
            foreach (var layer in _kind.Layers)
            {
                if (layer.Part is LightPart.Inside or LightPart.Ring)
                {
                    most = Mathf.Max(most, layer.Spread + (layer.Part == LightPart.Ring ? _pixel : layer.Offset.magnitude + Reach * layer.Blur));
                }
            }
            return most;
        }

        // How far the shadow falls to one side.
        internal float Shadow(Vector2 way)
        {
            var most = 0f;
            foreach (var layer in _kind.Layers)
            {
                if (layer.Part is LightPart.Outside or LightPart.OutsideRing)
                {
                    most = Mathf.Max(most, layer.Spread + (layer.Part == LightPart.OutsideRing ? _pixel : Vector2.Dot(layer.Offset, way) + Reach * layer.Blur));
                }
            }
            return most;
        }

        private Color? Colour(in LightLayer layer)
        {
            return layer.Colour switch
            {
                LightColour.Glint => _tone?.Glint,
                LightColour.Low => _tone?.Low,
                LightColour.Rim => _rim,
                _ => layer.Own
            };
        }

        // How much of the light and of the shade falls on a point.
        private (float Bright, float Dark) Broad(Vector2 at)
        {
            if (_kind.Roll)
            {
                var down = at.y / _size.y;
                return (Mathf.Clamp01(1 - down / 0.45f), Mathf.Clamp01((down - 0.45f) / 0.55f));
            }
            var away = new Vector2((at.x - 0.3f * _size.x) / (1.05f * _size.x), at.y / (0.78f * _size.y)).magnitude;
            var angle = _kind.Angle * Mathf.Deg2Rad;
            var run = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
            var along = 0.5f + Vector2.Dot(at - _size / 2, run) / (_size.x * Mathf.Abs(run.x) + _size.y * Mathf.Abs(run.y));
            return (Ease(1 - away / 0.72f), _kind.ShadeFrom > 0 ? Ease((along - _kind.ShadeFrom) / (1 - _kind.ShadeFrom)) : Mathf.Clamp01(along));
        }

        // Where a fade ends it bends softly, or the eye sees an edge.
        private static float Ease(float share)
        {
            const float soft = 0.3f;
            share = Mathf.Clamp01(share);
            return (share < soft ? share * share / (2 * soft) : share - soft / 2) / (1 - soft / 2);
        }

        // How much of a layer there is this far from the edge, inwards for light and outwards for a shadow.
        private float Share(in LightLayer layer, float depth, Vector2 way)
        {
            if (layer.Part is LightPart.Ring or LightPart.OutsideRing)
            {
                return Mathf.Clamp01((layer.Spread - depth) / _pixel + 0.5f);
            }
            var along = Vector2.Dot(layer.Offset, way);
            var middle = layer.Spread + (layer.Part == LightPart.Inside ? -along : along);
            // A blur is never sharper than a pixel.
            var blur = Mathf.Max(layer.Blur, _pixel / 2);
            if (middle + Reach * blur <= _pixel / 2 || depth >= middle + Reach * blur)
            {
                return 0;
            }
            var none = Step(Reach);
            return Mathf.Clamp01((Step(Mathf.Clamp((Mathf.Max(depth, 0) - middle) / blur, -Reach, Reach)) - none) / (Step(-Reach) - none));
        }

        // From 1 to 0 across a blurred edge.
        private static float Step(float x)
        {
            var z = Mathf.Abs(x) / 0.7071f;
            var t = 1 / (1 + 0.3275911f * z);
            var rest = ((((1.061405429f * t - 1.453152027f) * t + 1.421413741f) * t - 0.284496736f) * t + 0.254829592f) * t * Mathf.Exp(-z * z);
            return 0.5f - 0.5f * Math.Sign(x) * (1 - rest);
        }

        // The strength that looks in linear light as this one does in sRGB.
        private static float InLinear(Color over, float alpha)
        {
            var (from, to, wanted) = (Behind.linear, over.linear, Color.Lerp(Behind, over, alpha).linear);
            var (above, below) = (0f, 0f);
            for (var i = 0; i < 3; i++)
            {
                above += (wanted[i] - from[i]) * (to[i] - from[i]);
                below += (to[i] - from[i]) * (to[i] - from[i]);
            }
            return below > 0.00001f ? Mathf.Clamp01(above / below) : alpha;
        }
    }
}
