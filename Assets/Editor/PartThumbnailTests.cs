using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.Presentation.Editor;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class PartThumbnailTests
    {
        [Test]
        public void EveryPartHasAFreshPicture()
        {
            var pictures = PartThumbnails.Load();
            Assert.IsNotNull(pictures, PartThumbnailBake.HowToRebake);
            var sources = PartThumbnailBake.CurrentSources();
            CollectionAssert.AreEquivalent(sources.Keys, pictures.Pictures.Select(item => item.Id),
                $"Every module needs exactly one picture. {PartThumbnailBake.HowToRebake}");
            foreach (var (id, source) in sources)
            {
                var picture = pictures.Pictures.Single(item => item.Id == id);
                Assert.AreEqual(1, picture.Size, id);
                Assert.AreEqual(source, picture.Source, $"The picture of {id} is stale: its shape, paint, material or the " +
                    $"light of the yard changed since it was baked. {PartThumbnailBake.HowToRebake}");
                Assert.AreEqual(PartThumbnailBake.Pixels, picture.Picture.texture.width, id);
                Assert.AreEqual(PartThumbnailBake.Pixels, picture.Picture.texture.height, id);
            }
        }

        [Test]
        public void PicturesShowThePartAloneOnATransparentSquare()
        {
            foreach (var file in Directory.GetFiles(PartThumbnailBake.Folder, "*.png"))
            {
                var image = new Texture2D(2, 2);
                try
                {
                    Assert.IsTrue(image.LoadImage(File.ReadAllBytes(file)), file);
                    var pixels = image.GetPixels32();
                    var last = PartThumbnailBake.Pixels - 1;
                    foreach (var (x, y) in new[] { (0, 0), (last, 0), (0, last), (last, last) })
                    {
                        Assert.AreEqual(0, image.GetPixel(x, y).a, $"{file} at {x}, {y}");
                    }
                    var solid = pixels.Count(pixel => pixel.a == 255) / (float)pixels.Length;
                    // The thin wings cover the least.
                    Assert.Greater(solid, 0.05f, $"{file} shows too little of its part");
                    Assert.Less(solid, 0.8f, $"{file} has no room around its part");
                }
                finally
                {
                    Object.DestroyImmediate(image);
                }
            }
        }

        [Test]
        public void AnyChangeToWhatAPictureShowsMakesItStale()
        {
            using var studio = new ThumbnailStudio();
            var fill = PartThumbnailBake.Fills(studio).Single(item => item.Id == "hold.standard").Fill;
            var before = PartThumbnailBake.Source("hold.standard", studio, fill);
            Assert.AreEqual(before, PartThumbnailBake.Source("hold.standard", studio, fill), "Repeatable");
            Assert.AreNotEqual(before, PartThumbnailBake.Source("hold.large", studio, fill), "Another shape");
            Assert.AreNotEqual(before, PartThumbnailBake.Source("hold.standard", studio, fill * 1.05f), "Other framing");
            studio.SetLight(1);
            Assert.AreNotEqual(before, PartThumbnailBake.Source("hold.standard", studio, fill), "Another light");
        }
    }
}
