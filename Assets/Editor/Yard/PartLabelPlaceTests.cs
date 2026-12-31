using NUnit.Framework;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.Yard;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard
{
    // Where the name of a part goes, by the sums alone.
    public class PartLabelPlaceTests
    {
        private const float Frame = 1 / 60f;
        private static readonly Vector2 Size = new(82, 25);
        // About the small phone's, at the largest text.
        private static readonly Rect Bench = new(174, 56, 288, 147);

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
                Assert.IsFalse(box.Overlaps(around.Part));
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
            around.Handles = new[] { new YardGizmo.LabelStroke(first + Vector2.left * 25, first + Vector2.right * 25, 36) };
            for (var i = 0; i < 120; i++)
            {
                Assert.IsTrue(tag.Follow(0, mark, Size, 21, around, Frame, out _));
                Assert.LessOrEqual(Vector2.Distance(last, tag.Bead), 8.01f);
                Assert.GreaterOrEqual(Vector2.Distance(mark, tag.Bead), LabelCircle.Line + LabelCircle.Tip);
                last = tag.Bead;
            }
            Assert.Greater(Vector2.Distance(first, last), 20);
        }

        [Test]
        public void TheYardSearchesOncePerChangeAndDoesNotStepAtRest()
        {
            var tag = new PartLabelPlace();
            var mark = Bench.center;
            var around = Around("offset", new Vector2(34, 22), mark);
            Assert.IsTrue(tag.Follow(0, mark, Size, 21, around, Frame, out var first));
            Assert.AreEqual(1, tag.Searches);
            Assert.IsTrue(tag.Follow(0, mark, Size, 21, around, Frame, out var still));
            Assert.IsFalse(tag.Changed);
            Assert.AreEqual(first, still);
            Assert.AreEqual(1, tag.Searches);

            var over = first + Size / 2;
            around.Handles = new[] { new YardGizmo.LabelStroke(over + Vector2.left * 30, over + Vector2.right * 30, 25) };
            Assert.IsTrue(tag.Follow(0, mark, Size, 21, around, Frame, out _));
            Assert.IsTrue(tag.Moving);
            for (var i = 0; i < 120; i++)
            {
                Assert.IsTrue(tag.Follow(0, mark, Size, 21, around, Frame, out _));
                Assert.AreEqual(2, tag.Searches);
            }
            Assert.IsFalse(tag.Moving);
            Assert.IsFalse(tag.Changed);

            // The gizmo can change a stroke in place without replacing its list.
            var strokes = (YardGizmo.LabelStroke[])around.Handles;
            strokes[0] = new YardGizmo.LabelStroke(mark, mark + Vector2.left * 50, 8);
            Assert.IsTrue(tag.Follow(0, mark, Size, 21, around, Frame, out _));
            Assert.AreEqual(3, tag.Searches);
        }

        [Test]
        public void ALongPartKeepsItsLineAsTheBeadTurnsAndTheViewZooms()
        {
            var tag = new PartLabelPlace();
            var mark = new Vector2(280, 220);
            var around = new PartLabelPlace.Surroundings
            {
                Bench = new Rect(0, 0, 560, 440),
                Part = new Rect(mark - new Vector2(100, 12), new Vector2(200, 24))
            };
            Assert.IsTrue(tag.Follow(0, mark, Size, 21, around, Frame, out _));
            var first = tag.Bead;
            around.Handles = new[] { new YardGizmo.LabelStroke(new Vector2(82, 104), new Vector2(478, 104), 208) };
            for (var i = 0; i < 80; i++)
            {
                if (i == 3)
                {
                    around.Part = new Rect(mark - new Vector2(135, 37), new Vector2(270, 74));
                }
                Assert.IsTrue(tag.Follow(0, mark, Size, 21, around, Frame, out _));
                var line = Vector2.Distance(tag.Bead, tag.End(around.Part));
                Assert.GreaterOrEqual(line, LabelCircle.Tip + LabelCircle.Line, $"frame {i}");
            }
            Assert.Greater(Vector2.Distance(first, tag.Bead), 40, "The obstacle made the bead turn");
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
                Part = new Rect(spot - part / 2, part), Bench = Bench,
                Handles = handles
            };
        }
    }
}
