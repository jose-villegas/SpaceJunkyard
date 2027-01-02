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
        private const double Slow = 244.8;
        private string _folder;

        [SetUp]
        public void MakeAFolder() => _folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        [TearDown]
        public void RemoveTheFolder()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        // A pacer that has just finished 8192 pixels of a tile well.
        private YardGpuPacer Going(YardSlowStep record, double good = 12)
        {
            var pacer = new YardGpuPacer(YardGpuShare.Full);
            if (record != null)
            {
                pacer.Remember(record);
            }
            pacer.Enter("tile 42");
            pacer.Units(Trace, 8192);
            pacer.Record(Trace, 8192, good, false);
            return pacer;
        }

        private YardSlowStep Record() => new(_folder, "source");

        [Test]
        public void OneSlowStepIsForgivenAndItsPixelsGoOnInPieces()
        {
            var record = Record();
            var pacer = Going(record);
            pacer.Record(Trace, 8192, Slow, false, 100);
            Assert.IsTrue(pacer.InDoubt);
            Assert.AreEqual(5000, pacer.Pause);
            Assert.IsFalse(pacer.CanSubmit);
            Assert.IsTrue(record.Used, "Written down before anything goes on.");
            Assert.AreEqual(8192, record.Units);
            var note = File.ReadAllText(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories)[0]);
            StringAssert.Contains("Trace 244.8 ms for 8192, number 100 to 8291, at tile 42; 8192 went well there in 12.0 ms at ", note);

            pacer.Record(YardGpuStage.Empty, 1, 19.9, false);
            for (var i = 0; i < 4; ++i)
            {
                Assert.AreEqual(2048, pacer.Units(Trace, 8192), "The pieces do not grow.");
                pacer.Record(Trace, 2048, 1, false);
            }
            pacer.Record(Trace, 2048, 49.9, false);
            pacer.Trust();
            Assert.IsFalse(pacer.InDoubt);
            for (var i = 0; i < 20; ++i)
            {
                pacer.Record(Trace, pacer.Units(Trace, 32768), 1, false);
            }
            Assert.AreEqual(4096, pacer.Units(Trace, 32768), "Never more than half of it again.");
            Assert.Throws<TimeoutException>(() => pacer.Record(Trace, 4096, 50, false), "The limit stays at half.");
        }

        [Test]
        public void ASlowPieceOrABusyCardEndsTheBake()
        {
            var pacer = Going(Record());
            pacer.Record(Trace, 8192, Slow, false);
            Assert.Throws<TimeoutException>(() => pacer.Record(YardGpuStage.Empty, 1, 20, false));
            Assert.Throws<TimeoutException>(() => pacer.Record(Trace, 2048, 50, false));
        }

        [Test]
        public void ABakeStartedAgainGetsNoOtherException()
        {
            Going(Record()).Record(Trace, 8192, Slow, false);
            var again = Going(Record());
            Assert.Throws<TimeoutException>(() => again.Record(Trace, 8192, Slow, false));
            Assert.Throws<TimeoutException>(() => again.Record(Trace, 4096, 50, false));
            for (var i = 0; i < 20; ++i)
            {
                again.Record(Trace, again.Units(Trace, 32768), 1, false);
            }
            Assert.AreEqual(4096, again.Units(Trace, 32768));

            var damaged = Directory.GetFiles(_folder, "*", SearchOption.AllDirectories)[0];
            File.WriteAllBytes(damaged, Array.Empty<byte>());
            Assert.Throws<TimeoutException>(() => Going(Record()).Record(Trace, 8192, Slow, false), "A damaged record counts.");

            Assert.DoesNotThrow(() => Going(new YardSlowStep(_folder, "other source")).Record(Trace, 8192, Slow, false));
            Record().Clear();
            Assert.DoesNotThrow(() => Going(Record()).Record(Trace, 8192, Slow, false), "A finished bake clears it.");
        }

        [Test]
        public void OtherSlowStepsEndTheBake()
        {
            Assert.Throws<TimeoutException>(() => Going(null).Record(Trace, 8192, Slow, false), "Nowhere to write it down.");
            Assert.Throws<TimeoutException>(() => Going(Record()).Record(Trace, 8192, 300.1, false), "Too slow.");
            Assert.Throws<TimeoutException>(() => Going(Record()).Record(Trace, 8193, Slow, false), "Larger than what went well.");
            Assert.Throws<TimeoutException>(() => Going(Record(), 15.1).Record(Trace, 8192, Slow, false), "It did not go well before.");
            Assert.Throws<TimeoutException>(() => Going(Record()).Record(Trace, 3, Slow, false), "Too small for pieces.");
            Assert.Throws<TimeoutException>(() => Going(Record()).Record(YardGpuStage.Color, 1, Slow, false));
            Assert.Throws<TimeoutException>(() => Going(Record()).Record(YardGpuStage.Read, 1, Slow, false));
            Assert.Throws<InvalidOperationException>(() => Going(Record()).Record(Trace, 8192, Slow, true), "A lost card.");
            var elsewhere = Going(Record());
            elsewhere.Enter("tile 43");
            Assert.Throws<TimeoutException>(() => elsewhere.Record(Trace, 8192, Slow, false), "Another tile.");
            var tail = Going(Record(), 40);
            tail.Record(Trace, 8192, 1, false);
            Assert.Throws<TimeoutException>(() => tail.Record(Trace, 8192, Slow, false), "Only the last few paths went well.");
            Assert.IsFalse(Record().Used);
        }

        [Test]
        public void ALoopThatDoesNotAskWaitsAllTheSame()
        {
            var pacer = new YardGpuPacer(YardGpuShare.Normal);
            pacer.Record(Trace, 1, 60, false);
            Assert.IsFalse(pacer.CanSubmit);
            pacer.AwaitTurn();
            Assert.IsTrue(pacer.CanSubmit);
        }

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
            Assert.DoesNotThrow(() => YardPictureBake.CheckKey(new[] { 0x10000u, 0x1002cu }));
            Assert.Throws<InvalidOperationException>(() => YardPictureBake.CheckKey(new[] { 0u, 0x1002cu }));
            Assert.Throws<InvalidOperationException>(() => YardPictureBake.CheckKey(new[] { 0x10000u, 0x1ff00u }));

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
