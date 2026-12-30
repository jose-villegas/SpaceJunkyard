using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.Presentation.Labels;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Where the name of a part goes, by the sums alone.
    public class PartLabelPlaceTests
    {
        private const float Frame = 1 / 60f;
        private static readonly Vector2 Size = new(82, 25);
        // About the small phone's, at the largest text, with what can be done with the part at the left.
        private static readonly Rect Bench = new(174, 56, 288, 147);
        private static readonly Rect Actions = new(180, 5, 51, 105);

        [TestCase("place")]
        [TestCase("offset")]
        [TestCase("turn")]
        public void APartNameStaysClearOfTheControlsAndKeepsAPieceOfLine(string tool)
        {
            var tag = new PartLabelPlace();
            foreach (var mark in new[] { Bench.center, Bench.min + new Vector2(70, 24), Bench.max - new Vector2(28, 30) })
            {
                var around = Around(tool, new Vector2(45, 28), mark);
                tag.Leave();
                Assert.IsTrue(tag.Follow(1, mark, Size, 21, around, Frame, out var at));
                var box = new Rect(at, Size);
                Assert.IsTrue(Bench.Contains(box.min) && Bench.Contains(box.max));
                Assert.IsFalse(box.Overlaps(Actions) || box.Overlaps(around.Part));
                Assert.AreEqual(mark, tag.Mark);
                Assert.GreaterOrEqual(Vector2.Distance(tag.Bead, tag.Mark), LabelCircle.Tip + LabelCircle.Line);
            }
        }

        [Test]
        public void WhenAnObstacleMovesTheBeadTravelsAroundItsOwnPart()
        {
            var tag = new PartLabelPlace();
            var mark = Bench.center;
            var around = Around("place", new Vector2(34, 22), mark);
            Assert.IsTrue(tag.Follow(0, mark, Size, 21, around, Frame, out _));
            var first = tag.Bead;
            var last = first;
            around.Actions = new Rect(first - new Vector2(35, 18), new Vector2(70, 36));
            for (var i = 0; i < 120; i++)
            {
                Assert.IsTrue(tag.Follow(0, mark, Size, 21, around, Frame, out _));
                Assert.LessOrEqual(Vector2.Distance(last, tag.Bead), 8.01f);
                Assert.GreaterOrEqual(Vector2.Distance(mark, tag.Bead), LabelCircle.Line + LabelCircle.Tip);
                last = tag.Bead;
            }
            Assert.Greater(Vector2.Distance(first, last), 20);
        }

        // As YardGizmo does it, the handles shrink and stay inside.
        private static PartLabelPlace.Surroundings Around(string tool, Vector2 part, Vector2 spot)
        {
            var handles = tool switch
            {
                "offset" => new[] { new YardGizmo.LabelStroke(Bench.center, Bench.center + Vector2.up * 50, 8) },
                "turn" => new[] { new YardGizmo.LabelStroke(Bench.center + new Vector2(-30, 30),
                    Bench.center + new Vector2(30, 30), 8) },
                _ => null
            };
            return new PartLabelPlace.Surroundings
            {
                Part = new Rect(spot - part / 2, part), Bench = Bench, Actions = Actions,
                Handles = handles
            };
        }
    }
}
