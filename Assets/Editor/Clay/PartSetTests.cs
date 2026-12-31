using System;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;

namespace SpaceJunkyard.Tests.Clay
{
    // A set of part places keeps every place apart, across the words it is stored in and at both of its ends.
    public class PartSetTests
    {
        [TestCase(31, 32)]
        [TestCase(63, 64)]
        [TestCase(127, 128)]
        [TestCase(191, 192)]
        [TestCase(254, 255)]
        public void PlacesOnEitherSideOfAWordStayApart(int low, int high)
        {
            foreach (var (place, other) in new[] { (low, high), (high, low) })
            {
                var set = new PartSet();
                set.Add(place);
                Assert.IsTrue(set.Contains(place), $"{place}");
                Assert.IsFalse(set.Contains(other), $"{other} beside {place}");
                Assert.AreEqual(1, set.Count);
                Assert.AreEqual(place, set.Next(-1));
                Assert.AreEqual(PartSet.Capacity, set.Next(place));
            }
            var both = new PartSet();
            both.Add(low);
            both.Add(high);
            Assert.AreEqual(2, both.Count);
            Assert.AreEqual(high, both.Next(low));
        }

        // Past the last place nothing is set, so 256 never lands on 192 or anywhere else.
        [TestCase(256)]
        [TestCase(320)]
        [TestCase(-1)]
        [TestCase(int.MinValue)]
        public void PlacesOutsideTheSetAreRefused(int place)
        {
            var set = new PartSet();
            set.Add(191);
            set.Add(255);
            Assert.Throws<ArgumentOutOfRangeException>(() => set.Add(place));
            Assert.Throws<ArgumentOutOfRangeException>(() => set.Contains(place));
            Assert.AreEqual("{191, 255}", set.ToString(), "Nothing else was set, 192 least of all");
            Assert.AreEqual(2, set.Count);
        }

        [Test]
        public void TheMaskHoldsTheFirstThirtyTwoPlacesOnly()
        {
            var set = new PartSet();
            set.Add(0);
            set.Add(31);
            Assert.AreEqual(1u | 1u << 31, set.Mask);
            Assert.AreEqual(set, PartSet.Of(set.Mask));
            foreach (var place in new[] { 32, 63, 64, 127, 128, 191, 192, 255 })
            {
                var wider = set;
                wider.Add(place);
                Assert.Throws<InvalidOperationException>(() => _ = wider.Mask, $"{place}");
            }
        }

        [Test]
        public void PickingFromASetGoesByTheOrderOfItsPlaces()
        {
            var set = new PartSet();
            foreach (var place in new[] { 3, 63, 64, 200 })
            {
                set.Add(place);
            }
            var order = new PartSet();
            order.Add(0);
            order.Add(2);
            order.Add(3);
            Assert.AreEqual("{3, 64, 200}", set.Pick(order).ToString());
            Assert.IsTrue(set.Pick(new PartSet()).IsEmpty);
            Assert.AreEqual(set, set.Pick(~new PartSet()));
        }

        [Test]
        public void SetsCombineWordByWord()
        {
            var a = new PartSet();
            var b = new PartSet();
            foreach (var place in new[] { 0, 64, 130, 255 })
            {
                a.Add(place);
            }
            foreach (var place in new[] { 64, 129, 255 })
            {
                b.Add(place);
            }
            Assert.AreEqual("{0, 64, 129, 130, 255}", (a | b).ToString());
            Assert.AreEqual("{64, 255}", (a & b).ToString());
            Assert.AreEqual("{0, 130}", (a & ~b).ToString());
            Assert.AreEqual(PartSet.Capacity - 3, (~b).Count);
        }
    }
}
