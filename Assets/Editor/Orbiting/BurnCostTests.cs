using NUnit.Framework;
using SpaceJunkyard.World.Dynamics.Orbiting;

namespace SpaceJunkyard.Tests.Orbiting
{
    public class BurnCostTests
    {
        private const double Exhaust = 0.73;

        [TestCase(9.6, 0.0374231)]
        [TestCase(299.8, 0.0374231)]
        [TestCase(299.8, 1.1)]
        public void SplittingABurnIntoAnyStepsCostsTheSame(double weight, double deltaV)
        {
            var whole = BurnCost.Spent(weight, deltaV, Exhaust);
            foreach (var steps in new[] { 2, 7, 960, 20000 })
            {
                var left = weight;
                for (var i = 0; i < steps; i++)
                {
                    left -= BurnCost.Spent(left, deltaV / steps, Exhaust);
                }
                Assert.AreEqual(whole, weight - left, 1e-11 * weight, $"{steps} steps");
            }
        }

        [Test]
        public void ATripPlannedBackwardsEndsWithExactlyItsReserve()
        {
            const double dry = 7.6;
            const double hold = 2.4;
            const double reserve = 0.25;
            // Out empty, on with a full hold.
            var loaded = reserve + BurnCost.Needed(dry + hold + reserve, 0.0303, Exhaust);
            var fuel = loaded + BurnCost.Needed(dry + loaded, 0.0374231, Exhaust);
            var arrived = fuel - BurnCost.Spent(dry + fuel, 0.0374231, Exhaust);
            Assert.AreEqual(loaded, arrived, 1e-12);
            Assert.AreEqual(reserve, arrived - BurnCost.Spent(dry + hold + arrived, 0.0303, Exhaust), 1e-12);
        }

        [Test]
        public void CargoMakesTheSameTripDearer()
        {
            Assert.Greater(BurnCost.Spent(12, 0.03, Exhaust), BurnCost.Spent(9.6, 0.03, Exhaust));
            Assert.Greater(BurnCost.Needed(10, 0.03, Exhaust), BurnCost.Needed(7.6, 0.03, Exhaust));
        }

        [Test]
        public void EachFurtherTankAddsLessRange()
        {
            var last = double.MaxValue;
            for (var tanks = 1; tanks <= 117; tanks++)
            {
                var gain = Tanks(tanks) - Tanks(tanks - 1);
                Assert.Greater(gain, 0);
                Assert.Less(gain, last);
                last = gain;
            }
        }

        [Test]
        public void RangeIsWhatTheFuelIsSpentOn()
        {
            var range = BurnCost.Range(12, 2, Exhaust);
            Assert.AreEqual(2, BurnCost.Spent(12, range, Exhaust), 1e-12);
            Assert.AreEqual(0, BurnCost.Range(10, 0, Exhaust));
        }

        [Test]
        public void BrakingCostsAsMuchAsAcceleratingAndNoChangeCostsNothing()
        {
            Assert.AreEqual(BurnCost.Spent(10, 0.02, Exhaust), BurnCost.Spent(10, -0.02, Exhaust));
            Assert.AreEqual(BurnCost.Needed(10, 0.02, Exhaust), BurnCost.Needed(10, -0.02, Exhaust));
            Assert.AreEqual(0, BurnCost.Spent(10, 0, Exhaust));
            Assert.AreEqual(0, BurnCost.Needed(10, 0, Exhaust));
        }

        [Test]
        public void JoinedShipsBurnAsMuchAsBothAlone()
        {
            var both = BurnCost.Spent(9.6 + 31, 0.03, Exhaust);
            Assert.AreEqual(BurnCost.Spent(9.6, 0.03, Exhaust) + BurnCost.Spent(31, 0.03, Exhaust), both, 1e-12);
        }

        [Test]
        public void ThrustersAtHalfTheExhaustSpeedNeedAboutTwiceTheFuelForSmallMoves()
        {
            var main = BurnCost.Spent(9.6, 0.0011, Exhaust);
            Assert.AreEqual(2 * main, BurnCost.Spent(9.6, 0.0011, Exhaust / 2), 0.01 * main);
        }

        [Test]
        public void BurnTimeFollowsWeightOverEngines()
        {
            Assert.AreEqual(8, BurnCost.Seconds(9.6, 8, 9.6), 1e-12);
            Assert.AreEqual(16, BurnCost.Seconds(19.2, 8, 9.6), 1e-12);
            Assert.AreEqual(8, BurnCost.Seconds(19.2, 4, 9.6), 1e-12);
        }

        private static double Tanks(int count)
        {
            return BurnCost.Range(7.2 + 2.4 * count, 2.0 * count, Exhaust);
        }
    }
}
