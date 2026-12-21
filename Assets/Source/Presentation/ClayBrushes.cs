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

        // The first row holds the centre and the paint: 1 for a booster's, -2 for a beam's and -1 for the rest. The
        // second row holds the rotation.
        internal static void Write(Texture2D brushes, in ClayField field)
        {
            var texels = new NativeArray<float4>(2 * ClayField.MaxPieces, Allocator.Temp);
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                var piece = field.Pieces[i];
                var paint = piece.Shape switch
                {
                    ClayShape.Booster => 1,
                    ClayShape.Beam => -2,
                    _ => -1
                };
                texels[i] = new float4(piece.Center, paint);
                texels[ClayField.MaxPieces + i] = piece.Rotation.value;
            }
            brushes.SetPixelData(texels, 0);
            brushes.Apply(false, false);
            texels.Dispose();
        }
    }
}
