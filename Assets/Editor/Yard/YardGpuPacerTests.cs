using System;
using System.IO;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Editor;

namespace SpaceJunkyard.Tests.Yard
{
    // How the bake spares the card, without a card.
    public sealed class YardGpuPacerTests
    {
        private const YardGpuStage Trace = YardGpuStage.Trace;

        [Test]
        public void SlowestDispatchSizesTheNextWork()
        {
            var pacer = new YardGpuPacer(YardGpuShare.Normal);
            Assert.AreEqual(1, pacer.Units(Trace, 8192), "It starts with one pixel.");
            var units = 1;
            for (var i = 0; i < 20; i++)
            {
                units = pacer.Units(Trace, 8192);
                // A hundredth of a millisecond for each pixel, then a tail with few paths left.
                pacer.Record(Trace, units, units * 0.01, false);
                pacer.Record(Trace, units, 0.01, false);
            }
            Assert.AreEqual(1500, units, 2);
            Assert.LessOrEqual(pacer.Longest, 15.1);

            units = pacer.Units(Trace, 100);
            pacer.Record(Trace, units, 1, false);
            Assert.AreEqual(1500, pacer.Units(Trace, 8192), 2, "The rest of a tile does not shrink the next one.");
            pacer.Record(Trace, 1500, 60, false);
            Assert.AreEqual(375, pacer.Units(Trace, 8192), "Slow work shrinks at once.");
        }

        [Test]
        public void ANewPlaceStartsSmallerAndIsNamed()
        {
            var pacer = new YardGpuPacer(YardGpuShare.Normal);
            pacer.Enter("tile 1");
            pacer.Record(Trace, 800, 15, false);
            pacer.Enter("tile 2");
            Assert.AreEqual(400, pacer.Units(Trace, 8192));
            pacer.Record(Trace, 400, 30, false);
            pacer.Record(YardGpuStage.Read, 1, 40, false);
            Assert.AreEqual("Trace 30.0 ms for 400 at tile 2; Read 40.0 ms for 1 at tile 2", pacer.Report);
        }

        [Test]
        public void PausesAndStops()
        {
            var pacer = new YardGpuPacer(YardGpuShare.Normal);
            pacer.Record(Trace, 1, 20, false);
            Assert.AreEqual(20, pacer.Pause);
            var low = new YardGpuPacer(YardGpuShare.Low);
            low.Record(Trace, 1, 20, false);
            Assert.AreEqual(60, low.Pause);
            var full = new YardGpuPacer(YardGpuShare.Full);
            full.Record(Trace, 1, 20, false);
            Assert.AreEqual(0, full.Pause);
            Assert.IsTrue(full.CanSubmit);
            Assert.Throws<TimeoutException>(() => full.Record(Trace, 1, 100, false));
            Assert.DoesNotThrow(() => pacer.Record(YardGpuStage.Warm, 1, 3000, false));
            Assert.Throws<TimeoutException>(() => pacer.Record(Trace, 1, 100, false));
            Assert.Throws<InvalidOperationException>(() => pacer.Record(YardGpuStage.Warm, 1, 1, true));
        }

        [Test]
        public void EmptyAndDamagedPicturesAreRefused()
        {
            var sky = new[] { 1u, 0xff102030u };
            YardPictureBake.CheckColor(sky);
            CollectionAssert.AreEqual(new[] { 0u, 0xff102030u }, sky);
            Assert.Throws<InvalidOperationException>(() => YardPictureBake.CheckColor(new[] { 0u, 0xff102030u }));
            Assert.Throws<InvalidOperationException>(() => YardPictureBake.CheckColor(new[] { 1u, 1u }));
            Assert.DoesNotThrow(() => YardPictureBake.CheckKey(new[] { 256u, 300u }));
            Assert.Throws<InvalidOperationException>(() => YardPictureBake.CheckKey(new[] { 0u, 300u }));
            Assert.Throws<InvalidOperationException>(() => YardPictureBake.CheckKey(new[] { 256u, 256u }));

            var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                var tiles = new YardTileCheckpoint(folder, "source", "picture", 1);
                tiles.Save(false, 0, 40, new[] { new YardSavedPixel { Seed = 7 } });
                Assert.AreEqual(7, tiles.Read(false, 0, 40)[0].Seed);
                Assert.IsNull(tiles.Read(false, 0, 32), "Other paths.");
                Assert.Throws<InvalidOperationException>(() => tiles.Save(false, 0, 40, new YardSavedPixel[1]));
                var file = Directory.GetFiles(folder, "*.tile", SearchOption.AllDirectories)[0];
                var bytes = File.ReadAllBytes(file);
                bytes[0] ^= 1;
                File.WriteAllBytes(file, bytes);
                Assert.IsNull(tiles.Read(false, 0, 40), "Damaged.");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
