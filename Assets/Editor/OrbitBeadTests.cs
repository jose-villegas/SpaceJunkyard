using System;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests
{
    public class OrbitBeadTests
    {
        private const double Mass = 59721.68;

        [TestCase(206, 56, 24, 18)]
        [TestCase(236, 80, 26, 19)]
        [TestCase(236, 92, 26, 19)]
        [TestCase(276, 202, 28, 21)]
        public void EveryDirectionClearsBothRowsTheButtonAndTheLargestMovingMark(int width, int height, int beadWidth, int beadHeight)
        {
            var half = new float2(beadWidth, beadHeight) / 2;
            var extent = height / 2f - 13;
            var button = new float2(width / 2f - 24, -height / 2f - 18);
            var pe = new MapApsis();
            var ap = new MapApsis();
            for (var i = 0; i < 3600; i++)
            {
                math.sincos(math.radians(i * 0.1f), out var x, out var y);
                var axis = new float2(x, y);
                pe.Place(axis * (extent * 0.6f), height / 2f, extent, half);
                ap.Place(-axis * extent, height / 2f, extent, half);
                Assert.GreaterOrEqual(Gap(pe.Seat, half), extent + 7.999f, "Ship or target");
                Assert.GreaterOrEqual(Gap(button - pe.Seat, half), 26, "Map button");
                Assert.GreaterOrEqual(Gap(pe.Seat - ap.Seat, 2 * half), 20, "Other bead");
                Assert.Less(math.abs(pe.Seat.x) + half.x, width / 2f);
                Assert.GreaterOrEqual(pe.Seat.y - half.y, -height / 2f - 4, "Clock");
                Assert.LessOrEqual(pe.Seat.y + half.y, height / 2f - 2, "Figures");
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

        [TestCase(-1)]
        [TestCase(1)]
        public void ABeadHoldsItsSideAcrossTheVertical(int side)
        {
            var point = new MapApsis();
            foreach (var degrees in new[] { 20, 1, 0, -1, 2, -9, -11 })
            {
                math.sincos(math.radians(degrees), out var x, out var y);
                point.Place(new float2(x * side, y) * 15, 28, 15, new float2(12, 9));
                Assert.AreEqual(degrees < -10 ? -side : side, math.sign(point.Seat.x));
            }
        }

        [Test]
        public void OnlyTheDisplayedTenthsDecideWhetherTheOrbitIsRound()
        {
            Assert.AreEqual(MapApsis.Tenths(143.96), MapApsis.Tenths(144.04));
            Assert.AreNotEqual(MapApsis.Tenths(143.949), MapApsis.Tenths(143.951));
            Assert.AreEqual(("144", "0"), LabelDigits.Split(MapApsis.Tenths(143.96), false));
            Assert.AreEqual(("132", "05"), LabelDigits.Split(7925, true));
            Assert.AreEqual(("0", "09"), LabelDigits.Split(9, true));
            Assert.AreEqual(("1", "00"), LabelDigits.Split(60, true));
            Assert.AreEqual(("0", "59"), LabelDigits.Split(59, true));
        }

        [Test]
        public void PositionAndRunningFiguresMakeNoGarbage()
        {
            var seat = new MapApsis();
            Update(ref seat, 0);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < 600; frame++)
            {
                Update(ref seat, frame);
            }
            var made = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, made);
        }

        private static float Gap(float2 centre, float2 half)
        {
            return math.length(math.max(0, math.abs(centre) - half));
        }

        private static void Update(ref MapApsis seat, int frame)
        {
            var shape = new OrbitShape(120, 0.2, frame * 0.01);
            seat.Place(MapApsis.Ends(shape).Low * (15f / 144), 28, 15, new float2(12, 9));
            LabelDigits.Split(7925 - 2 * frame, true);
            LabelDigits.Split(1440 - frame, false);
        }
    }
}
