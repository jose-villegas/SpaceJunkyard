using System;
using System.Linq;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering.Denoising;

namespace SpaceJunkyard.Presentation.Editor
{
    // As Lit in YardFinish.hlsl: the light, the key's part of it and that of the light from above.
    [StructLayout(LayoutKind.Sequential)]
    internal struct YardLitPixel
    {
        internal float3 Light;
        internal float Key, Over;
    }

    // Takes the grain out of a finished picture on the processor, with the Open Image Denoise that comes with Unity. It sees the
    // paint and where surfaces face, so edges and patterns stay. The pictures lie in rows.
    internal sealed class YardDenoiser : IDisposable
    {
        private const string ColorLayer = "color";
        private const string NormalLayer = "normal";
        private const string PaintLayer = "albedo";
        private const string Failed = "Unity's denoiser failed. The raw yard picture is kept.";
        private readonly Vector2Int _size;
        private readonly NativeArray<Vector4> _light, _key, _over, _paint, _faces;

        internal YardDenoiser(Vector2Int size, bool withKey, bool withOver = false)
        {
            _size = size;
            (_light, _paint, _faces) = (Layer(true), Layer(true), Layer(true));
            (_key, _over) = (Layer(withKey), Layer(withOver));
        }

        internal void Put(int place, in YardSavedPixel pixel)
        {
            Set(_light, place, pixel.Light.xyz - pixel.Emission);
            Set(_paint, place, pixel.Paint);
            Set(_faces, place, pixel.Face);
            if (_key.Length > 0)
            {
                Set(_key, place, pixel.Key);
            }
            if (_over.Length > 0)
            {
                Set(_over, place, pixel.Over);
            }
        }

        internal void Clean()
        {
            Clean(_light);
            if (_key.Length > 0)
            {
                Clean(_key);
            }
            if (_over.Length > 0)
            {
                Clean(_over);
            }
        }

        internal YardLitPixel Take(int place)
        {
            return new YardLitPixel
            {
                Light = ((float4)_light[place]).xyz, Key = _key.Length > 0 ? _key[place].x : 0, Over = _over.Length > 0 ? _over[place].x : 0
            };
        }

        public void Dispose()
        {
            _light.Dispose();
            _key.Dispose();
            _over.Dispose();
            _paint.Dispose();
            _faces.Dispose();
        }

        private void Clean(NativeArray<Vector4> layer)
        {
            var denoiser = new Denoiser();
            try
            {
                var good = denoiser.Init(DenoiserType.OpenImageDenoise, _size.x, _size.y) == DenoiserBase.State.Success &&
                    denoiser.DenoiseRequest(ColorLayer, layer) == DenoiserBase.State.Success &&
                    denoiser.DenoiseRequest(NormalLayer, _faces) == DenoiserBase.State.Success &&
                    denoiser.DenoiseRequest(PaintLayer, _paint) == DenoiserBase.State.Success &&
                    denoiser.GetResults(layer) == DenoiserBase.State.Success;
                if (!good || !layer.All(light => math.all(math.isfinite((float4)light))))
                {
                    throw new InvalidOperationException(Failed);
                }
            }
            finally
            {
                denoiser.DisposeDenoiser();
            }
        }

        private NativeArray<Vector4> Layer(bool used) => new(used ? _size.x * _size.y : 0, Allocator.Persistent);

        private static void Set(NativeArray<Vector4> layer, int place, float3 value) => layer[place] = new float4(value, 1);
    }
}
