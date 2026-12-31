using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;

namespace SpaceJunkyard.Tests.Flight
{
    // How large the words in the hollow are, without a screen.
    public class PanelHeadTests
    {
        [TestCase(5, 13, 153, 13, TestName = "Short words keep their size")]
        [TestCase(12, 13, 153, 12.5f, TestName = "Longer ones lose half a point at a time")]
        [TestCase(30, 13, 153, 11, TestName = "None gets smaller than 11")]
        [TestCase(30, 11, 105, 11, TestName = "Small ones stay as they are")]
        [TestCase(10, 12, 108, 11, 9, 9.7f, TestName = "Small ones on a tab stand closer together")]
        [TestCase(11, 12, 90, 9, 9, 10.7f, TestName = "On the tab of the smallest screens none gets smaller than 9")]
        public void WordsShrinkBeforeTheyAreCut(float width, float usual, float room, float size, float least = PanelHead.LeastSize, float small = 0)
        {
            Assert.AreEqual(size, PanelHead.Size(width, usual, room, least, small));
        }
    }
}
