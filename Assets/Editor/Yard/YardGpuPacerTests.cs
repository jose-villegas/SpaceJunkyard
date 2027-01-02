using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Editor;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests.Yard
{
    // How the bake spares the card, without a card.
    public sealed class YardGpuPacerTests
    {
        private const YardGpuStage Trace = YardGpuStage.Trace;
        private const YardGpuStage Empty = YardGpuStage.Empty;
        private const int Tile = 8192;
        private const double Second = 1000;

        // A card with a clock of its own. Each pixel needs three steps.
        private sealed class Card
        {
            internal readonly YardGpuPacer Pacer;
            // How long work takes: its stage, first pixel, size and the time it starts at.
            internal Func<YardGpuStage, int, int, double, double> Takes = (_, _, _, _) => 4;
            internal double Now;
            internal readonly List<int> Slow = new();
            internal readonly List<double> Pauses = new();
            internal int Largest;

            internal Card() => Pacer = new YardGpuPacer(YardGpuShare.Full, () => Now);

            internal void Work(YardGpuStage stage, int units, int first = 0)
            {
                Assert.IsTrue(Pacer.CanSubmit);
                var time = Takes(stage, first, units, Now);
                Now += time;
                if (stage != Empty && time >= 100)
                {
                    Slow.Add(units);
                }
                var paused = Pacer.Pauses;
                Pacer.Record(stage, units, time, false, first);
                if (Pacer.Pauses > paused)
                {
                    Pauses.Add(Pacer.Pause);
                    Assert.IsFalse(Pacer.CanSubmit);
                }
                Now += Pacer.Pause;
                if (stage != Empty)
                {
                    Calm();
                }
            }

            private void Calm()
            {
                while (Pacer.Asks)
                {
                    Work(Empty, 1);
                }
            }

            internal void Bake(string place, int pixels = Tile)
            {
                Pacer.Enter(place);
                Largest = 0;
                for (var offset = 0; offset < pixels;)
                {
                    var count = Pacer.Units(Trace, pixels - offset);
                    Largest = Math.Max(Largest, count);
                    Chunk(offset, count);
                    offset += count;
                }
            }

            private void Chunk(int offset, int count)
            {
                var left = Enumerable.Repeat(3, count).ToArray();
                var (active, steps) = (true, 0);
                foreach (var (lane, piece, begun) in YardPictureBake.Pieces(Pacer, count, () => active))
                {
                    Assert.AreEqual(steps++ > 0, begun);
                    Assert.IsTrue(begun || piece == count, "The first step begins all paths.");
                    for (var i = lane; i < lane + piece; ++i)
                    {
                        --left[i];
                    }
                    active = Array.Exists(left[lane..(lane + piece)], each => each > 0);
                    Work(Trace, piece, offset + lane);
                }
                Assert.IsFalse(Array.Exists(left, each => each > 0), "No pixel is left out.");
            }

            internal void BakeUntil(double time)
            {
                while (Now < time)
                {
                    Bake("tile");
                }
            }
        }

        // Another program has the card between two times.
        private static Card Shared(double from, double to, double slow = 778) => new()
        {
            Takes = (stage, _, _, now) => now >= from && now < to ? stage == Empty ? 300 : slow : stage == Empty ? 1 : 4
        };

        [Test]
        public void ABusyCardPausesTheBakeUntilItIsCalm()
        {
            // A new place starts with half the size, so this is the whole one here.
            const int Whole = Tile / 2;
            var card = new Card();
            card.BakeUntil(2 * Second);
            Assert.AreEqual(Whole, card.Largest);
            // In the middle of the second step of the next place.
            card.Takes = Shared(card.Now + 6, 30 * Second).Takes;
            LogAssert.Expect(LogType.Log, new Regex(@"^Yard bake pauses for 5 s: the card is busy with other programs, 300\.0 ms for no work\. Yard step at .*: Trace 778\.0 ms for 4096, .*4096 went well there in 4\.0 ms at "));
            card.BakeUntil(40 * Second);
            CollectionAssert.AreEqual(new[] { Whole }, card.Slow, "No work is sent while the card is busy.");
            CollectionAssert.AreEqual(new[] { 5 * Second, 10 * Second, 20 * Second }, card.Pauses);
            StringAssert.EndsWith("; 3 pauses, 35 s in all", card.Pacer.Report);

            card.Bake("small");
            Assert.AreEqual(Whole / 4, card.Largest);
            card.BakeUntil(50 * Second);
            card.Bake("half");
            Assert.AreEqual(Whole / 2, card.Largest, "It grows back in steps.");
            card.BakeUntil(90 * Second);
            card.Bake("whole");
            Assert.AreEqual(Whole, card.Largest);
            Assert.AreEqual(int.MaxValue, card.Pacer.Most);
        }

        [Test]
        public void TenBusyMinutesDoNotEndTheBake()
        {
            var card = Shared(2 * Second, 602 * Second, 1900);
            card.BakeUntil(700 * Second);
            Assert.AreEqual(1, card.Slow.Count);
            Assert.AreEqual(60 * Second, card.Pauses.Max());
            Assert.AreEqual(5 + 10 + 20 + 40 + 60, card.Pauses.Take(5).Sum() / Second);
            Assert.Less(card.Pauses.Count, 15);

            card.Takes = Shared(900 * Second, 901 * Second).Takes;
            card.BakeUntil(950 * Second);
            Assert.AreEqual(5 * Second, card.Pauses[^1], "Pauses are short again after a calm time.");
        }

        [Test]
        public void TheShortRestOfATileDoesNotLiftTheLimit()
        {
            var card = new Card();
            card.Bake("tile 1");
            card.Takes = Shared(0, card.Now + 1).Takes;
            card.Work(Trace, 4096);
            Assert.AreEqual(1024, card.Pacer.Most);
            card.Work(Trace, card.Pacer.Units(Trace, 1124));
            card.Now += 10 * Second;
            card.Work(Trace, card.Pacer.Units(Trace, 100), 1024);
            Assert.AreEqual(1024, card.Pacer.Most);
            card.Work(YardGpuStage.Read, 1);
            Assert.AreEqual(2048, card.Pacer.Most, "Nor does it for the next work.");
            card.Takes = Shared(0, card.Now + 1).Takes;
            card.Work(Trace, card.Pacer.Units(Trace, Tile));
            CollectionAssert.AreEqual(new[] { 5 * Second, 10 * Second }, card.Pauses);
        }

        [Test]
        public void StepsNearTheResetAreForgottenAfterACalmTime()
        {
            var card = new Card();
            card.BakeUntil(2 * Second);
            for (var i = 1; i <= 5; ++i)
            {
                card.Takes = Shared(card.Now + 6, card.Now + Second, 1900).Takes;
                card.BakeUntil(card.Now + 100 * Second);
                Assert.AreEqual(i, card.Slow.Count);
                Assert.AreEqual(int.MaxValue, card.Pacer.Most);
            }
            Assert.AreEqual(5 * Second, card.Pauses.Max());
        }

        [Test]
        public void ShortBurstsNeverEndTheBake()
        {
            var card = new Card();
            var steps = 0;
            // The card is free again before it can be asked.
            card.Takes = (stage, _, _, _) => stage == Empty ? 1 : ++steps % 50 == 0 ? 300 : 4;
            for (var i = 0; i < 100; ++i)
            {
                card.Bake("tile " + i);
            }
            Assert.Greater(card.Slow.Count, 10);
        }

        [Test]
        public void AHeavyPieceOfItsOwnEndsTheBake()
        {
            var card = new Card();
            card.Bake("tile 1", 4 * Tile);
            card.Takes = (stage, first, units, _) => stage == Empty ? 1 : first <= 300 && first + units > 300 ? 150 : 4;
            var end = Assert.Throws<TimeoutException>(() => card.Bake("tile 2"));
            StringAssert.Contains("a small piece was slow twice while the card was free", end.Message);
            Assert.AreEqual(3, card.Slow.Count);
            Assert.Less(card.Slow[2], card.Slow[1]);
            Assert.Less(card.Slow[1], card.Slow[0]);
        }

        [Test]
        public void ADensePlaceOnlyMakesThePiecesSmaller()
        {
            var card = new Card();
            card.Bake("tile 1", 8 * Tile);
            card.Takes = (stage, _, units, _) => stage == Empty ? 1 : units * 0.04;
            card.Bake("tile 2");
            Assert.AreEqual(1, card.Slow.Count);
            Assert.AreEqual(1, card.Pauses.Count);
        }

        [Test]
        public void SmallStepsNearTheResetEndTheBake()
        {
            var card = new Card();
            card.Bake("tile 1", 4 * Tile);
            var asked = 0;
            // Busy when it is asked at once, and free after the pause.
            card.Takes = (stage, _, _, _) => stage == Empty ? ++asked % 2 == 1 ? 300 : 1 : 1000;
            var end = Assert.Throws<TimeoutException>(() => card.Bake("tile 2"));
            StringAssert.Contains("3 steps came near the time after which Windows resets the card", end.Message);
            Assert.AreEqual(3, card.Slow.Count);
        }

        [Test]
        public void OtherStagesPauseToo()
        {
            foreach (var stage in new[] { YardGpuStage.Noise, YardGpuStage.Color, YardGpuStage.Key, YardGpuStage.Read })
            {
                var card = new Card();
                card.Takes = (asked, _, units, _) => asked == Empty ? 1 : units;
                card.Work(stage, 100);
                card.Work(stage, 100);
                card.Work(stage, 1);
                card.Work(stage, 100);
                Assert.AreEqual(3, card.Pauses.Count);
                Assert.Throws<TimeoutException>(() => card.Work(stage, 100), "Twice in a row, and the card was free.");
            }
        }

        [Test]
        public void ALostCardEndsTheBakeAtOnce()
        {
            foreach (YardGpuStage stage in Enum.GetValues(typeof(YardGpuStage)))
            {
                var end = Assert.Throws<InvalidOperationException>(() => new YardGpuPacer(YardGpuShare.Full).Record(stage, 1, 1, true));
                StringAssert.Contains("GPU device lost", end.Message);
            }
        }

        [Test]
        public void TilesAreKeptWhenTheBakeEnds()
        {
            var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                var card = new Card();
                YardTileCheckpoint Tiles() => new(folder, "source", "picture", 1);
                card.Takes = (stage, _, _, _) => stage == Empty || card.Pacer.FinishedPaths < 3 ? 4 : 150;
                Assert.Throws<TimeoutException>(() =>
                {
                    for (var i = 0; i < 5; ++i)
                    {
                        card.Bake("tile " + i);
                        Tiles().Save(false, i, 40, new[] { new YardSavedPixel { Seed = (uint)i + 1 } });
                        card.Pacer.CountPaths(1);
                    }
                });
                CollectionAssert.AreEqual(new uint?[] { 1, 2, 3, null, null },
                    Enumerable.Range(0, 5).Select(i => Tiles().Read(false, i, 40)?[0].Seed));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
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
        public void RestsAsLongAsTheShareSays()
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
            full.Record(YardGpuStage.Warm, 1, 3000, false);
            Assert.IsFalse(full.Asks, "Compiling is no slow step.");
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
