using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Clay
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

        // The number that WorkshopPaint.hlsl knows the look of a part by, until paint comes from the definition too. A part it
        // does not know wears the tank's.
        internal static int Paint(string id)
        {
            return id switch
            {
                ShipClay.Booster => 0, "collector.scoop" => 2, "hold.standard" => 3, "hold.large" => 4, "frame.beam" => 5,
                ShipClay.Wing => 6, _ => 1
            };
        }

        // The first row holds the centre and whether the piece wears booster paint, the second its rotation and the third the
        // number of its paint.
        internal static void Write(Texture2D brushes, in ClayField field)
        {
            var texels = new NativeArray<float4>(Rows * ClayField.MaxPieces, Allocator.Temp);
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                var piece = field.Pieces[i];
                var paint = PartTable.Row(piece.Part).Paint;
                texels[i] = new float4(piece.Center, paint == 0 ? 1 : -1);
                texels[ClayField.MaxPieces + i] = piece.Rotation.value;
                texels[2 * ClayField.MaxPieces + i] = new float4(paint, 0, 0, 0);
            }
            brushes.SetPixelData(texels, 0);
            brushes.Apply(false, false);
            texels.Dispose();
        }
    }
}
