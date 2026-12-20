using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Where each piece sits and how it is turned, one column per piece. A clay vertex only names its piece, and the
    // shader finds the vertex in that piece's paint from here.
    internal static class ClayBrushes
    {
        internal static readonly int Property = Shader.PropertyToID("_ClayBrushes");

        internal static Texture2D Create()
        {
            return new Texture2D(ClayField.MaxPieces, 2, TextureFormat.RGBAFloat, false, true)
            {
                name = "Clay brushes", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
        }

        // The first row holds the centre and whether the piece wears booster paint, the second its rotation.
        internal static void Write(Texture2D brushes, in ClayField field)
        {
            var texels = new NativeArray<float4>(2 * ClayField.MaxPieces, Allocator.Temp);
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                var piece = field.Pieces[i];
                texels[i] = new float4(piece.Center, piece.Shape == ClayShape.Booster ? 1 : -1);
                texels[ClayField.MaxPieces + i] = piece.Rotation.value;
            }
            brushes.SetPixelData(texels, 0);
            brushes.Apply(false, false);
            texels.Dispose();
        }
    }
}
