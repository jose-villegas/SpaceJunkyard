using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Where each piece sits and how it is turned, one column per piece. A clay vertex only names its piece, and the
    // shader finds the vertex in that piece's paint from here.
    internal static class ClayBrushes
    {
        private const int Rows = 3;
        internal static readonly int Property = Shader.PropertyToID("_ClayBrushes");

        internal static Texture2D Create()
        {
            return new Texture2D(ClayField.MaxPieces, Rows, TextureFormat.RGBAFloat, false, true)
            {
                name = "Clay brushes", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
        }

        // The first row holds the centre and whether the piece wears booster paint, the second its rotation and the third its
        // shape, which chooses the rest of its paint.
        internal static void Write(Texture2D brushes, in ClayField field)
        {
            var texels = new NativeArray<float4>(Rows * ClayField.MaxPieces, Allocator.Temp);
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                var piece = field.Pieces[i];
                texels[i] = new float4(piece.Center, piece.Shape == ClayShape.Booster ? 1 : -1);
                texels[ClayField.MaxPieces + i] = piece.Rotation.value;
                texels[2 * ClayField.MaxPieces + i] = new float4((float)piece.Shape, 0, 0, 0);
            }
            brushes.SetPixelData(texels, 0);
            brushes.Apply(false, false);
            texels.Dispose();
        }
    }
}
