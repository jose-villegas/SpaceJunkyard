using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard.Checks;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        // The dots on Launch run as a wave while a design is checked, in step with any others and in real time. They rest
        // when nothing shows them, and stand still for players who want less motion.
        [UnityTest]
        public IEnumerator WaitingDotsMoveOnlyWhileSomeoneSeesThem()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            yield return Within(10, () => !_yard.Checking);
            var dots = _root.Q<WaitingDots>("launch-checking");
            var mark = _root.Q("launch-mark");
            var other = new WaitingDots { style = { position = Position.Absolute, width = 60, height = 60 } };
            var yard = _root.Q("yard");
            try
            {
                Assert.IsFalse(dots.Moving, "Nothing to wait for");
                Judge(new ShipInspection { Checking = true });
                yield return null;
                Assert.IsTrue(dots.Moving, "Launch waits");
                // Later than the first ones, and while the game runs fast.
                yield return Seconds(0.4f);
                Assert.AreEqual((1f, 0f), (dots.resolvedStyle.opacity, mark.resolvedStyle.opacity), "Only the dots");
                yard.Add(other);
                other.Waiting = true;
                Time.timeScale = 20;
                yield return null;
                yield return null;
                var highest = new float[3];
                // At least one whole round, and more when long frames miss a dot at its highest.
                var round = Time.realtimeSinceStartup + 1.4f;
                var end = round + 10;
                while (Time.realtimeSinceStartup < round || (highest.Min() <= 0.12f && Time.realtimeSinceStartup < end))
                {
                    yield return null;
                    for (var i = 0; i < 3; i++)
                    {
                        var lift = Raised(dots, i);
                        Assert.AreEqual(lift, Raised(other, i), 0.001f, $"Dot {i} is out of step");
                        Assert.That(lift, NUnit.Framework.Is.InRange(-0.001f, 1 / 6f + 0.001f));
                        highest[i] = Mathf.Max(highest[i], lift);
                    }
                }
                Time.timeScale = 1;
                Assert.That(highest, NUnit.Framework.Is.All.GreaterThan(0.12f), "Every dot goes up");

                // Out of sight with whatever holds them.
                yard.style.display = DisplayStyle.None;
                yield return null;
                yield return null;
                Assert.IsFalse(dots.Moving || other.Moving, "Nobody sees them");
                yard.style.display = DisplayStyle.Flex;
                yield return null;
                yield return null;
                Assert.IsTrue(dots.Moving && other.Moving, "Seen again");

                UiMotion.Reduced = true;
                yield return null;
                yield return null;
                Assert.IsFalse(dots.Moving, "Less motion");
                Assert.AreEqual((0f, 0f, 0f), (Raised(dots, 0), Raised(dots, 1), Raised(dots, 2)), "In a row");
                Assert.AreEqual(1, dots.resolvedStyle.opacity, "And still there");
                UiMotion.Reduced = false;

                Judge(new ShipInspection());
                yield return Seconds(0.4f);
                Assert.IsFalse(dots.Moving, "The answer is there");
                Assert.AreEqual((0f, 1f), (dots.resolvedStyle.opacity, mark.resolvedStyle.opacity), "Only the sign");
            }
            finally
            {
                Time.timeScale = 1;
                UiMotion.Reduced = false;
            }
        }

        private static float Raised(WaitingDots dots, int dot)
        {
            return -dots[dot].resolvedStyle.translate.y / dots.layout.height;
        }

        private static IEnumerator Seconds(float seconds)
        {
            var end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
            }
        }
    }
}
