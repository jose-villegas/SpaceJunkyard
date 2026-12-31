using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Editor;
using TMPro;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests.Clay
{
    // What the inspector of a part and the part sheet show.
    public class PartStageTests
    {
        private const int Pixels = 128;

        [Test]
        public void EveryPartIsShownWithItsMarksWhereItsFileSays()
        {
            var level = QualitySettings.GetQualityLevel();
            using var stage = new PartStage();
            Assert.IsNotEmpty(PartSheet.Ids());
            foreach (var id in PartSheet.Ids())
            {
                Assert.IsTrue(PartLibrary.TryFindStand(id, out var stand), id);
                Assert.Greater(Covered(stage.Alone(id, "", Vector2.zero, Pixels)), 0.02f, id);
                Assert.Less(math.distance(stand.Pivot, stage.Pivot.position), 1e-5f, id);
                Assert.Less(math.distance(stand.Out, stage.Out), 1e-5f, id);
                Assert.Less(math.distance(stand.Front, stage.Front), 1e-5f, id);
                for (var i = 0; i < 2; i++)
                {
                    Assert.AreEqual(stand.Ends[i] != 0, stage.Ends[i].gameObject.activeSelf, id);
                    Assert.Less(math.distance(stand.End(i), stage.Ends[i].position), 1e-5f, id);
                }
                foreach (PartStage.Spot spot in Enum.GetValues(typeof(PartStage.Spot)))
                {
                    Assert.Greater(Covered(stage.OnShip(id, "", spot, Vector2.zero, Pixels, out var words)), 0.05f, $"{id} {spot}");
                    // On top the two thickest would leave the build area.
                    var refused = id is ShipClay.Booster or "hold.large" && spot == PartStage.Spot.Top;
                    Assert.AreEqual(refused, words.StartsWith("No place here: outside"), $"{id} {spot}: {words}");
                    Assert.AreEqual(refused, words.StartsWith("No place"), $"{id} {spot}: {words}");
                    var gap = float.MaxValue;
                    foreach (var foot in stand.Feet())
                    {
                        float3 place = stage.Pivot.parent.TransformPoint(foot);
                        gap = math.min(gap, math.min(ShipSolid.Hull.Distance(place), math.min(ShipSolid.Deck.Distance(place), ShipSolid.Fin.Distance(place))));
                    }
                    Assert.IsTrue(refused || math.abs(gap) < 0.01f, $"{id} {spot}: the marks go along to the ship, {gap}");
                    Assert.IsTrue(refused || !words.StartsWith("-"), $"{id} {spot}: {words}");
                }
            }
            Assert.AreEqual(level, QualitySettings.GetQualityLevel(), "An open stage leaves the editor's quality level alone");
        }

        // Or any later save would rewrite its file.
        [Test]
        public void TheFontOfTheProjectStaysAsItIs()
        {
            var font = TMP_Settings.defaultFontAsset;
            var before = (EditorUtility.GetDirtyCount(font), EditorUtility.GetDirtyCount(font.material));
            using var stage = new PartStage();
            stage.Write("Pivot", Pixels, 1);
            Assert.AreEqual(before, (EditorUtility.GetDirtyCount(font), EditorUtility.GetDirtyCount(font.material)));
        }

        [Test]
        public void APartCanBeTurnedAndTurnedBack()
        {
            using var stage = new PartStage();
            var before = Take(stage.Alone(ShipClay.Tank, "", Vector2.zero, Pixels));
            CollectionAssert.AreNotEqual(before, Take(stage.Alone(ShipClay.Tank, "", new Vector2(40, 10), Pixels)));
            CollectionAssert.AreEqual(before, Take(stage.Alone(ShipClay.Tank, "", Vector2.zero, Pixels)));
        }

        [Test]
        public void TheSheetHoldsEveryPartAndItsWords()
        {
            File.Delete(PartSheet.Target);
            PartSheet.Draw();
            var sheet = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(sheet.LoadImage(File.ReadAllBytes(PartSheet.Target)));
                var count = PartSheet.Ids().Length;
                var rows = (count + PartSheet.Columns - 1) / PartSheet.Columns;
                Assert.AreEqual((PartSheet.Columns * 2 * PartSheet.Side, rows * (PartSheet.Side + PartSheet.Words)), (sheet.width, sheet.height));
                for (var i = 0; i < count; i++)
                {
                    var x = i % PartSheet.Columns * 2 * PartSheet.Side;
                    var y = sheet.height - (i / PartSheet.Columns + 1) * (PartSheet.Side + PartSheet.Words);
                    var words = sheet.GetPixels(x, y, 2 * PartSheet.Side, PartSheet.Words);
                    Assert.Greater(words.Count(color => color.grayscale > 0.5f), 500, $"The words of part {i}");
                }
            }
            finally
            {
                Object.DestroyImmediate(sheet);
            }
        }

        private static float Covered(Texture2D picture)
        {
            return Take(picture).Count(pixel => pixel.a == 255) / (float)(Pixels * Pixels);
        }

        private static Color32[] Take(Texture2D picture)
        {
            var pixels = picture.GetPixels32();
            Object.DestroyImmediate(picture);
            return pixels;
        }
    }
}
