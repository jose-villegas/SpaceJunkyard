using NUnit.Framework;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard.Checks
{
    // Too deep, a part waits where it last fitted, and the hand feels that once.
    public class HandStayTests
    {
        [Test]
        public void ItWaitsWhereItLastFittedAndNotWhereItBegan()
        {
            var stay = Taken(Fits(0));
            Assert.AreEqual((0f, false), Follow(stay, Fits(0)));
            Assert.AreEqual((1f, false), Follow(stay, Fits(1)));
            Assert.AreEqual((1f, true), Follow(stay, Deep(2)));
            Assert.AreEqual((1f, true), Follow(stay, Deep(3)));
            Assert.AreEqual((4f, false), Follow(stay, Air(4)), "Beside the ship it goes with the finger");
            Assert.AreEqual((1f, true), Follow(stay, Deep(5)), "It did not fit there");
            Assert.AreEqual((6f, false), Follow(stay, Fits(6)));
        }

        [Test]
        public void OneThatNeverFittedWaitsWhereItWasTaken()
        {
            var stay = Taken(Deep(0));
            Assert.AreEqual((0f, true), Follow(stay, Deep(1)));
            Assert.AreEqual((2f, false), Follow(stay, Air(2)));
            Assert.AreEqual((0f, true), Follow(stay, Deep(3)));
        }

        [Test]
        public void ANewOneWaitsBesideTheShipUntilItHasFitted()
        {
            var stay = new HandStay();
            stay.TakeNew(Deep(0));
            Assert.IsFalse(stay.Known);
            Assert.AreEqual((1f, false), Follow(stay, Deep(1)), "There is no other place yet");
            Assert.IsFalse(stay.Known);
            Follow(stay, Air(2));
            Assert.IsTrue(stay.Known);
            Assert.AreEqual((2f, true), Follow(stay, Deep(3)));
            Follow(stay, Fits(4));
            Follow(stay, Air(5));
            Assert.AreEqual((4f, true), Follow(stay, Deep(6)));
        }

        [Test]
        public void CopiesWaitTogetherWhereAllOfThemFitted()
        {
            var stay = Taken(Fits(0), Fits(0));
            stay.Follow(Fits(1), Fits(-1));
            stay.Follow(Fits(2), Deep(-2));
            Assert.IsTrue(stay.Waits);
            CollectionAssert.AreEqual(new[] { 1f, -1f }, System.Array.ConvertAll(stay.All, held => held.Pose.position.x));
            stay.Follow(Air(3), Air(-3));
            Assert.IsFalse(stay.Waits, "In the air they go with the finger");
            Assert.AreEqual(3, stay.Shown.Pose.position.x);
        }

        // An engine off the clay burns nothing, whichever way it points.
        [Test]
        public void AnEngineIsStoppedOnlyWhereItStands()
        {
            var held = Fits(0);
            held.Burns = true;
            Assert.IsTrue(held.Blocked);
            held.Check.Apart.Add(0);
            Assert.IsFalse(held.Blocked);
        }

        // One that burns where the finger was allowed to set it may turn away freely, but not sink into the clay.
        [Test]
        public void AHandleStopsWhereItGetsWorse()
        {
            var burning = Fits(0);
            burning.Burns = true;
            Assert.IsTrue(burning.Stops(Fits(0)));
            Assert.IsFalse(burning.Stops(burning));
            Assert.IsTrue(Deep(1).Stops(burning));
            Assert.IsFalse(Deep(1).Stops(Deep(0)));
            var deeper = Deep(1);
            deeper.Deeper = true;
            Assert.IsTrue(deeper.Stops(Deep(0)));
            Assert.IsFalse(Air(1).Stops(Fits(0)));
        }

        [Test]
        public void OneStrokeIntoTheHullIsFeltOnce()
        {
            var (stop, felt) = (new HandStop(), 0);
            for (var at = 0; at < 200; at++)
            {
                felt += stop.Tells(at >= 50, new float3(at, 0, 0)) ? 1 : 0;
            }
            Assert.AreEqual(1, felt);
        }

        [Test]
        public void TremblingAtTheEdgeIsNotFeltAgain()
        {
            var (stop, felt) = (new HandStop(), 0);
            for (var i = 0; i < 200; i++)
            {
                var at = 50 + (HandStop.Again - 2) / 2 * math.sin(1.3f * i);
                felt += stop.Tells(at >= 50, new float3(at, 0, 0)) ? 1 : 0;
            }
            Assert.AreEqual(1, felt);
            Assert.IsFalse(stop.Tells(false, new float3(50 - 2 * HandStop.Again, 0, 0)));
            Assert.IsTrue(stop.Tells(true, new float3(50, 0, 0)), "After it went on properly");
        }

        private static HandStay Taken(params Held[] held)
        {
            var stay = new HandStay();
            stay.Take(held);
            return stay;
        }

        private static (float, bool) Follow(HandStay stay, in Held held)
        {
            stay.Follow(held);
            return (stay.Shown.Pose.position.x, stay.Waits);
        }

        private static Held Fits(float x)
        {
            return new Held { OnClay = true, Pose = new Pose(new Vector3(x, 0, 0), Quaternion.identity) };
        }

        private static Held Deep(float x)
        {
            var held = Fits(x);
            held.Check.TooDeep.Add(0);
            return held;
        }

        private static Held Air(float x)
        {
            var held = Fits(x);
            held.OnClay = false;
            held.Check.Apart.Add(0);
            return held;
        }
    }
}
