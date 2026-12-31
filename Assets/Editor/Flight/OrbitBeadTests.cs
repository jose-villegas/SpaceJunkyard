using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests.Flight
{
    public class OrbitBeadTests
    {
        private const double Mass = 59721.68;

        // The panel, its plot, the largest orbit in it, a bead and three digits with a tenth, as in the sheet.
        [TestCase(206, 44, 15, 24, 18, 30)]
        [TestCase(236, 68, 27, 26, 19, 34)]
        [TestCase(236, 82, 33, 26, 19, 34)]
        [TestCase(276, 152, 53, 28, 21, 36)]
        public void EveryDirectionKeepsBeadAndNumberOffTheOrbitAndInThePanel(int width, int height, float extent, int beadWidth,
            int beadHeight, int digits)
        {
            var half = new float2(beadWidth, beadHeight) / 2;
            for (var i = 0; i < 360; i++)
            {
                var pe = new MapApsis();
                var ap = new MapApsis();
                math.sincos(math.radians(i), out var x, out var y);
                var axis = new float2(x, y);
                pe.Place(axis * (extent * 0.6f), height / 2f, extent, half, halfWidth: width / 2f, tail: 5 + digits);
                ap.Place(-axis * extent, height / 2f, extent, half, pe.Side, halfWidth: width / 2f, tail: 5 + digits);
                Check(pe);
                Check(ap);
                Assert.GreaterOrEqual(Gap(pe.Seat - ap.Seat, 2 * half), 0.01f, "Other bead");
            }

            void Check(MapApsis point)
            {
                Assert.GreaterOrEqual(Gap(point.Seat, half), extent, "Ship or target");
                Assert.LessOrEqual(math.abs(point.Seat.x) + half.x + 5 + digits, width / 2f + 0.01f);
                Assert.LessOrEqual(math.abs(point.Seat.y) + half.y, height / 2f + 0.01f);
                Assert.GreaterOrEqual(math.distance(point.Seat, point.Mark), (LabelCircle.Tip + LabelCircle.Line) * beadHeight / 21 - 0.01f);
            }
        }

        [Test]
        public void ARoundOrbitKeepsTheDirectionButRefitsItsNumbers()
        {
            var pe = new MapApsis();
            pe.Stay(new float2(-1, 0), 76, 53, new float2(14, 10.5f));
            Assert.Less(pe.Seat.x, 0, "Pe at the left if there was none before");
            pe.Place(new float2(23, -35), 76, 53, new float2(14, 10.5f), seconds: 1);
            for (var i = 0; i < 120; i++)
            {
                pe.Stay(new float2(-1, 0), 76, 53, new float2(14, 10.5f), seconds: 1 / 60f);
            }
            var last = pe.Seat;
            var half = new float2(12, 9);
            for (var i = 0; i < 120; i++)
            {
                pe.Stay(new float2(-1, 0), 22, 15, half, seconds: 1 / 60f, halfWidth: 103, tail: 40);
            }
            Assert.Greater(pe.Seat.x, 0, "The last end lay to the right");
            Assert.Greater(math.distance(last, pe.Seat), 1);
            Assert.LessOrEqual(math.abs(pe.Seat.y) + half.y, 22.01f);
            Assert.LessOrEqual(math.abs(pe.Seat.x) + half.x + 40, 103.01f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ARoundOrbitRestoresItsNumbersDuringAFoldOrFade(bool reduced)
        {
            var wasReduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = reduced;
                var point = new MapApsis();
                var half = new float2(12, 9);
                point.Place(new float2(65, 0), 35, 65, half);
                for (var i = 0; i < 120 && point.Opacity == 1 && point.Fold == 1; i++)
                {
                    point.Place(new float2(-65, 0), 35, 65, half, seconds: 1 / 60f);
                }
                Assert.Less(reduced ? point.Opacity : point.Fold, 1, "The number was on its way");
                point.Stay(new float2(1, 0), 35, 65, half);
                Assert.AreEqual(1, point.Opacity);
                Assert.AreEqual(1, point.Fold);
            }
            finally
            {
                UiMotion.Reduced = wasReduced;
            }
        }

        [TestCase(26, 44)]
        [TestCase(44, 26)]
        [TestCase(44, 44)]
        public void TheLowMarkStaysAtTheShortEndThroughoutBothBurns(double from, double to)
        {
            var ship = new Orbiter(from);
            // Start before ignition even for a same-radius trip, which can burn immediately.
            var trip = OrbitTransfer.Plan(ship, new Orbiter(to, 1.48), Mass, preparation: 1);
            trip.Advance(ref ship, Mass, trip.UntilBurn);
            var burns = 0;
            var coast = 0;
            while (trip.Remaining > 0)
            {
                var shape = trip.Shape;
                if (MapApsis.Tenths(shape.Low) != MapApsis.Tenths(shape.High))
                {
                    var (low, high) = MapApsis.Ends(shape);
                    Assert.AreEqual(shape.Low, math.length(low), 0.0001);
                    Assert.AreEqual(shape.High, math.length(high), 0.0001);
                    Assert.Less(math.dot(low, high), 0);
                    burns |= trip.Circularizing ? 2 : trip.Burning ? 1 : 0;
                    coast += trip.Burning ? 0 : 1;
                }
                trip.Advance(ref ship, Mass, 0.25);
            }
            Assert.AreEqual(3, burns);
            Assert.Greater(coast, 0);
        }

        [Test]
        public void ABeadDoesNotJumpWhenItsDesiredSideChanges()
        {
            var point = new MapApsis();
            var half = new float2(12, 9);
            point.Place(new float2(0, -15), 22, 15, half);
            var offset = point.Seat - point.Mark;
            point.Place(new float2(-15, 0), 22, 15, half, seconds: 1 / 60f);
            Assert.LessOrEqual(math.distance(point.Seat - point.Mark, offset), 8.01f);
        }

        [Test]
        public void OnlyTheDisplayedTenthsDecideWhetherTheOrbitIsRound()
        {
            var round = new MapEnds(143.96, 144.04);
            Assert.AreEqual(1440, round.Low);
            Assert.AreEqual(1440, round.High);
            Assert.IsFalse(round.MarkLow || round.MarkHigh);
            Assert.AreNotEqual(MapApsis.Tenths(143.949), MapApsis.Tenths(143.951));
            Assert.AreEqual((0, "144", "0"), LabelDigits.Split(MapApsis.Tenths(143.96), LabelNumber.Tenths));
            Assert.AreEqual((0, "132", "05"), LabelDigits.Split(7925, LabelNumber.Seconds));
            Assert.AreEqual((0, "0", "09"), LabelDigits.Split(9, LabelNumber.Seconds));
            Assert.AreEqual((0, "1", "00"), LabelDigits.Split(60, LabelNumber.Seconds));
            Assert.AreEqual((0, "0", "59"), LabelDigits.Split(59, LabelNumber.Seconds));
        }

        [TestCase(92.0, null, true, false)]
        [TestCase(92.0, double.PositiveInfinity, true, false)]
        [TestCase(92.0, double.NaN, true, false)]
        [TestCase(92.0, double.MaxValue, true, false)]
        [TestCase(-1.0, 138.0, false, true)]
        [TestCase(double.NegativeInfinity, 138.0, false, true)]
        [TestCase(null, 138.0, false, true)]
        [TestCase(92.0, 138.0, true, true)]
        [TestCase(null, null, false, false)]
        public void EachEndHasItsOwnValueAndMark(double? low, double? high, bool pe, bool ap)
        {
            var ends = new MapEnds(low, high);
            Assert.AreEqual(pe, ends.Low.HasValue);
            Assert.AreEqual(ap, ends.High.HasValue);
            Assert.AreEqual(pe, ends.MarkLow);
            Assert.AreEqual(ap, ends.MarkHigh);
        }

        [Test]
        public void LongTripsKeepZeroesBetweenTheLeadingPlacesAndTheSeconds()
        {
            Assert.AreEqual((0, "200", "04"), LabelDigits.Split(12004, LabelNumber.Seconds));
            Assert.AreEqual((0, "999", "59"), LabelDigits.Split(59999, LabelNumber.Seconds));
            Assert.AreEqual((1, "000", "00"), LabelDigits.Split(60000, LabelNumber.Seconds));
            Assert.AreEqual((1000, "007", "05"), LabelDigits.Split(60000425, LabelNumber.Seconds));
            Assert.AreEqual("001", LabelDigits.Group(1001));
            Assert.AreEqual("010", LabelDigits.Group(2010));
        }

        [Test]
        public void ColumnsGrowOnlyWhenTheLeadingDigitNeedsAnotherPlace()
        {
            var places = 0;
            foreach (var (seconds, expected) in new[]
                { (450, 1), (3599, 2), (6000, 3), (5999, 3), (60000, 4), (59999, 4), (60000425, 7), (59, 7) })
            {
                var parts = LabelDigits.Split(seconds, LabelNumber.Seconds);
                places = LabelDigits.Reserve(places, parts.Thousands, parts.Whole);
                Assert.AreEqual(expected, places);
            }
            places = 0;
            foreach (var (tenths, expected) in new[] { (440, 2), (999, 2), (1000, 3), (999, 3) })
            {
                var parts = LabelDigits.Split(tenths, LabelNumber.Tenths);
                places = LabelDigits.Reserve(places, parts.Thousands, parts.Whole);
                Assert.AreEqual(expected, places);
            }
        }

        [Test]
        public void PositionAndRunningFiguresMakeNoGarbage()
        {
            var seat = new MapApsis();
            Update(ref seat, 0);
            NoGarbage.InFrames(600, frame => Update(ref seat, frame));
        }

        private static float Gap(float2 centre, float2 half)
        {
            return math.length(math.max(0, math.abs(centre) - half));
        }

        private static void Update(ref MapApsis seat, int frame)
        {
            var shape = new OrbitShape(120, 0.2, frame * 0.01);
            seat.Place(MapApsis.Ends(shape).Low * (15f / 144), 28, 15, new float2(12, 9));
            LabelDigits.Split(59999 - 2 * frame, LabelNumber.Seconds);
            var parts = LabelDigits.Split(60001200 - 2 * frame, LabelNumber.Seconds);
            LabelDigits.Reserve(7, parts.Thousands, parts.Whole);
            LabelDigits.Group(1000 - frame);
            LabelDigits.Split(1440 - frame, LabelNumber.Tenths);
        }
    }
}
