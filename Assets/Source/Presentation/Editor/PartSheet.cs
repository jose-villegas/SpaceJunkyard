using System;
using System.IO;
using System.Linq;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.Editor
{
    // Every part with its pivot, ends and axes in one picture, to look over by eye when a part changes. Nothing compares it, and
    // it stays out of the repository. Without a window, but never with -nographics: Unity.exe -batchmode -quit -projectPath .
    // -executeMethod SpaceJunkyard.Presentation.Editor.PartSheet.Draw
    internal static class PartSheet
    {
        internal const string Target = "Temp/PartSheet.png";
        // One picture. Each part has two of them side by side, and its words below.
        internal const int Side = 512;
        internal const int Words = 96;
        internal const int Columns = 2;
        // Of the words, for a square ten units wide.
        private const float LetterSize = 2.6f;
        private static readonly Color Night = new(0.09f, 0.11f, 0.2f);

        [MenuItem("SpaceJunkyard/Draw part sheet")]
        internal static void Draw()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("Leave Play Mode before drawing the part sheet.");
            }
            var ids = Ids();
            var sheet = new Texture2D(Columns * 2 * Side, (ids.Length + Columns - 1) / Columns * (Side + Words), TextureFormat.RGB24, false);
            try
            {
                sheet.SetPixels(Enumerable.Repeat(Night, sheet.width * sheet.height).ToArray());
                using var stage = new PartStage();
                for (var i = 0; i < ids.Length; i++)
                {
                    // Rows of a picture count from the bottom.
                    Draw(stage, sheet, ids[i], i % Columns * 2 * Side, sheet.height - (i / Columns + 1) * (Side + Words));
                }
                sheet.Apply();
                File.WriteAllBytes(Target, sheet.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(sheet);
            }
            Debug.Log($"Drew {ids.Length} parts into {Path.GetFullPath(Target)}.");
        }

        internal static string[] Ids()
        {
            return Resources.LoadAll<BakedPart>("Parts").Where(part => !part.Hull).Select(part => part.name)
                .OrderBy(id => id, StringComparer.Ordinal).ToArray();
        }

        private static void Draw(PartStage stage, Texture2D sheet, string id, int x, int y)
        {
            Lay(sheet, Take(stage.Alone(id, "", Vector2.zero, Side)), x, y + Words, Side);
            Lay(sheet, Take(stage.OnShip(id, "", PartStage.Spot.Side, Vector2.zero, Side, out var sits)), x + Side, y + Words, Side);
            PartLibrary.TryFindStand(id, out var stand);
            var words = stage.Write($"{id}   {sits}\n{string.Join("   ", PartStage.Numbers(stand))}", 2 * Side, LetterSize);
            Lay(sheet, words.Skip(2 * Side * (2 * Side - Words)).Select(CutOut.Straight).ToArray(), x, y, 2 * Side);
        }

        private static Color[] Take(Texture2D picture)
        {
            var colors = picture.GetPixels();
            Object.DestroyImmediate(picture);
            return colors;
        }

        private static void Lay(Texture2D sheet, Color[] picture, int x, int y, int width)
        {
            var under = sheet.GetPixels(x, y, width, picture.Length / width);
            for (var i = 0; i < picture.Length; i++)
            {
                under[i] = Color.Lerp(under[i], picture[i], picture[i].a);
            }
            sheet.SetPixels(x, y, width, picture.Length / width, under);
        }
    }
}
