using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests.Clay
{
    // The clay repeats this picture, so an edge that does not meet the opposite one is a straight line across every ship.
    public class ImpressionsTests
    {
        private const string Impressions = "Assets/Art/Clay/Impressions.png";
        // Neighbours at the edge may differ this many times as much as neighbours inside do on average.
        private const float Most = 1.5f;

        [Test]
        public void OppositeEdgesMeetLikeNeighboursInside()
        {
            var (pixels, wide, high) = Read();
            AssertMeets("Left and right", wide, high, (x, y) => pixels[y * wide + x]);
            AssertMeets("Top and bottom", high, wide, (y, x) => pixels[y * wide + x]);
        }

        // The shaders take the middle as level clay of the plain colour. Another average leans or tints every ship.
        [Test]
        public void OnAverageTheClayIsLevelAndKeepsItsColour([Values(0, 1, 2)] int channel)
        {
            var (pixels, _, _) = Read();
            Assert.AreEqual(byte.MaxValue / 2f, pixels.Average(pixel => pixel[channel]), 1);
        }

        private static (Color32[] Pixels, int Wide, int High) Read()
        {
            var picture = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(picture.LoadImage(File.ReadAllBytes(Impressions)));
                return (picture.GetPixels32(), picture.width, picture.height);
            }
            finally
            {
                Object.DestroyImmediate(picture);
            }
        }

        private static void AssertMeets(string edges, int length, int lines, Func<int, int, Color32> at)
        {
            // Red and green are slopes, blue is the height.
            for (var channel = 0; channel < 3; channel++)
            {
                var (inside, across) = (0L, 0L);
                for (var line = 0; line < lines; line++)
                {
                    int before = at(length - 1, line)[channel];
                    for (var i = 0; i < length; i++)
                    {
                        int now = at(i, line)[channel];
                        if (i == 0)
                        {
                            across += Math.Abs(now - before);
                        }
                        else
                        {
                            inside += Math.Abs(now - before);
                        }
                        before = now;
                    }
                }
                var usual = inside / (float)(lines * (length - 1));
                Assert.Less(across / (float)lines, Most * usual, $"{edges}, channel {channel}: {usual:F1} inside");
            }
        }
    }
}
