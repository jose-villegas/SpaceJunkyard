using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Where the name of a part goes, by the sums alone.
    public class YardTagTests
    {
        private const float Frame = 1 / 60f;
        private static readonly Vector2 Size = new(82, 25);
        // About the small phone's, at the largest text, with what can be done with the part at the left.
        private static readonly Rect Bench = new(174, 56, 288, 147);
        private static readonly Rect Actions = new(180, 5, 51, 105);

        // To and fro over every limit where a new choice would change sides.
        [Test]
        public void ANameChangesSidesOnceAtMost([Values("place", "offset", "turn")] string tool, [Values(true, false)] bool across)
        {
            var limits = 0;
            foreach (var part in new[] { new Vector2(37, 30), new Vector2(66, 42), new Vector2(107, 131), new Vector2(130, 60) })
            {
                for (var line = 0; line <= 8; line++)
                {
                    var before = Around(tool, part, Spot(across, line, 0));
                    for (var at = 0.5f; at <= (across ? Bench.width : Bench.height); at += 0.5f)
                    {
                        var after = Around(tool, part, Spot(across, line, at));
                        if (YardTag.Choose(Size, before, -1, out _) != YardTag.Choose(Size, after, -1, out _))
                        {
                            limits++;
                            var spot = YardTag.Choose(Size, before, -1, out _);
                            var changes = 0;
                            for (var i = 0; i < 20; i++)
                            {
                                var next = YardTag.Choose(Size, i % 2 == 0 ? after : before, spot, out _);
                                changes += next == spot ? 0 : 1;
                                spot = next;
                            }
                            Assert.LessOrEqual(changes, 1, $"part {part}, line {line}, at {at}");
                        }
                        before = after;
                    }
                }
            }
            Assert.Greater(limits, 0, "There are limits to cross");
        }

        // However it came there, it covers hardly more than a new choice would.
        [Test]
        public void ANameThatStaysCoversLittleMore([Values("place", "offset", "turn")] string tool)
        {
            var spot = -1;
            for (var i = 0; i < 4000; i++)
            {
                var way = new Vector2(0.5f + 0.5f * Mathf.Sin(i * 0.013f), 0.5f + 0.5f * Mathf.Sin(i * 0.0071f));
                var around = Around(tool, new Vector2(66, 42), Bench.min + Bench.size * way);
                YardTag.Choose(Size, around, -1, out var best);
                spot = YardTag.Choose(Size, around, spot, out var place);
                Assert.LessOrEqual(Cover(place, around), Cover(best, around) + 0.1f * Size.x * Size.y + 0.1f, $"step {i}");
            }
        }

        [Test]
        public void AWidePartAtTheTopEdgeLeavesTheNameRoomBesideTheArrow()
        {
            var around = Around("offset", new Vector2(130, 60), new Vector2(Bench.center.x, Bench.yMin));
            YardTag.Choose(Size, around, -1, out var place);
            Assert.AreEqual(0, Cover(place, around));
        }

        [Test]
        public void RoundingGivesANameNoNewSize()
        {
            var tag = new YardTag();
            var limit = 0f;
            var part = new Vector2(66, 42);
            for (var at = 1f; limit == 0; at++)
            {
                var (one, two) = (Around("place", part, Spot(true, 0, at - 1)), Around("place", part, Spot(true, 0, at)));
                limit = YardTag.Choose(Size, one, -1, out _) == YardTag.Choose(Size, two, -1, out _) ? 0 : at;
            }
            var (before, after) = (Around("place", part, Spot(true, 0, limit - 1)), Around("place", part, Spot(true, 0, limit)));
            var last = tag.Follow(1, 0, Size, before, Frame);
            var leaps = 0;
            try
            {
                // Without the glide, which would hide a leap that is taken back at once.
                UiMotion.Reduced = true;
                for (var i = 0; i < 20; i++)
                {
                    var next = tag.Follow(1, 0, Size + Vector2.one * (i % 3 * 0.2f), i % 2 == 0 ? after : before, Frame);
                    leaps += Vector2.Distance(last, next) > 3 ? 1 : 0;
                    last = next;
                }
            }
            finally
            {
                UiMotion.Reduced = false;
            }
            Assert.LessOrEqual(leaps, 1);
        }

        [Test]
        public void ANameGlidesToItsNewSpotFromWhereItIsSeen()
        {
            var tag = new YardTag();
            var middle = Around("place", new Vector2(37, 30), Bench.center);
            var top = Around("place", new Vector2(37, 30), new Vector2(Bench.center.x, Bench.yMin + 20));
            YardTag.Choose(Size, middle, -1, out var first);
            Assert.AreEqual(first, tag.Follow(1, 0, Size, middle, Frame), "None on first showing");
            YardTag.Choose(Size, top, -1, out var second);
            Assert.Greater(Vector2.Distance(first, second), 20);
            var seen = new List<Vector2> { first };
            // Back again halfway.
            for (var i = 0; i < 30; i++)
            {
                seen.Add(tag.Follow(1, i < 5 ? 1 : 2, Size, i < 5 ? top : middle, Frame));
            }
            for (var i = 1; i < seen.Count; i++)
            {
                Assert.Less(Vector2.Distance(seen[i - 1], seen[i]), 0.2f * Vector2.Distance(first, second), $"frame {i}: no leap");
            }
            Assert.Greater(Vector2.Distance(first, seen[5]), 5, "On its way");
            Assert.AreEqual(first, seen[17], "There within 0.2 s");
            Assert.AreEqual(first, seen[30]);

            Assert.AreEqual(second, tag.Follow(2, 2, Size, top, Frame), "Another part has its name at once");
            YardTag.Choose(Size * 1.5f, top, -1, out var wider);
            Assert.AreEqual(wider, tag.Follow(2, 2, Size * 1.5f, top, 0), "Also when its size comes later in the frame");
            tag.Leave();
            Assert.AreEqual(first, tag.Follow(2, 2, Size, middle, Frame), "Nor does it glide after it was gone");
            try
            {
                UiMotion.Reduced = true;
                Assert.AreEqual(second, tag.Follow(2, 3, Size, top, Frame), "Less motion");
            }
            finally
            {
                UiMotion.Reduced = false;
            }
        }

        private static Vector2 Spot(bool across, int line, float at)
        {
            return Bench.min + (across ? new Vector2(at, Bench.height * line / 8) : new Vector2(Bench.width * line / 8, at));
        }

        [Test]
        public void ItKeepsOffAnotherPartButStaysBesideItsOwn()
        {
            var size = new Vector2(60, 24);
            var around = new YardTag.Surroundings { Part = new Rect(180, 130, 60, 40), Bench = new Rect(0, 0, 400, 300) };
            YardTag.Choose(size, around, -1, out var above);
            Assert.Less(above.y, 130);
            around.Others = new[] { new Rect(150, 60, 100, 70) };
            YardTag.Choose(size, around, -1, out var beside);
            Assert.Greater(beside.x, 240);
            around.Others = new[] { new Rect(0, 0, 400, 300) };
            YardTag.Choose(size, around, -1, out var crowded);
            Assert.AreEqual(above, crowded, "Never away in a corner for that");
            // At the top of the bench it would reach into its own part by a little.
            around.Part = new Rect(180, 28, 60, 40);
            YardTag.Choose(size, around, -1, out var level);
            Assert.AreEqual(0, YardTag.Covered(new Rect(level - size / 2, size), around), "Nor on its own part");
        }

        private static float Cover(Vector2 place, in YardTag.Surroundings around)
        {
            return YardTag.Covered(new Rect(place - Size / 2, Size), around);
        }

        // As YardGizmo does it, the handles shrink and stay inside.
        private static YardTag.Surroundings Around(string tool, Vector2 part, Vector2 spot)
        {
            var reach = tool == "turn" ? 106 : 126;
            var scale = Mathf.Min(1, Bench.height / (2 * reach));
            var margin = reach * scale;
            return new YardTag.Surroundings
            {
                Part = new Rect(spot - part / 2, part), Bench = Bench, Actions = Actions,
                Handles = new Vector2(Mathf.Clamp(spot.x, Bench.xMin + margin, Bench.xMax - margin), Bench.center.y),
                Arrow = tool == "offset" ? 20 * scale : 0, Ring = tool == "turn" ? 106 * scale : 0
            };
        }
    }
}
