using System;
using System.Numerics;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Labels;

namespace SpaceJunkyard.Tests.Flight
{
    // What a label passes on its way to a new place, and whether the clock is always there.
    public class LabelWayTests
    {
        private const float Focal = 100;
        private const float Corners = 14;
        private const float Slack = 0.01f;
        private static readonly Vector2 Target = new(426, 200);
        private static readonly LabelBox Sky = new(new Vector2(418, 240), new Vector2(836, 480));
        private readonly LabelSeats _places = new(5);

        [SetUp]
        public void Start()
        {
            _places.Reset();
        }

        // The end of a trip, seen from behind the ship: the meeting point comes up to the target.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void AClockOnItsWayToTheTargetNeverCrossesItsLabelAndNeverGoes(int hz)
        {
            const int seconds = 8;
            var ship = new[] { new LabelBox(Target + new Vector2(-3, 6), new Vector2(42)) };
            var labels = Labels();
            var last = default(LabelSeat?);
            var joined = false;
            for (var i = 0; i <= seconds * hz; i++)
            {
                var share = (float)i / (seconds * hz);
                Move(labels, Vector2.Lerp(new Vector2(12, 101), new Vector2(15, 5), share), 115 - (int)(90 * share));
                var seats = _places.Place(View(ship), labels, 4, (double)i / hz, frame: 1f / hz);
                Assert.AreEqual(1, Clocks(seats), $"Clocks {(float)i / hz:F2} s into the trip");
                joined = seats[0].IsClock;
                if (!joined)
                {
                    Assert.AreEqual(1, seats[1].Opacity, "Here it can stay in sight");
                    CheckApart(seats[0], seats[1], $"{(float)i / hz:F2} s into the trip");
                    CheckStep(ref last, seats[1], hz);
                }
            }
            Assert.IsTrue(joined);
        }

        // Panels open and close around it, so it has to leave its place again and again. The label of the target stays.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void PanelsNeverMakeALabelCrossAnother(int hz)
        {
            const int rounds = 40;
            const int most = 3;
            var random = new Random(5);
            var labels = Labels();
            var time = 0.0;
            for (var round = 0; round < rounds; round++)
            {
                _places.Reset();
                var last = default(LabelSeat?);
                Move(labels, new Vector2(random.Next(-60, 60), random.Next(30, 80)), 90);
                var alone = _places.Place(View(), labels, 1, time)[0].Box;
                _places.Reset();
                for (var change = 0; change < most; change++)
                {
                    var panels = Panels(random, alone);
                    for (var i = 0; i < hz; i++, time += 1.0 / hz)
                    {
                        var seats = _places.Place(View(panels, null), labels, 4, time, frame: 1f / hz);
                        if (!_places.Goals[0].Box.Same(alone) || seats.Length < 2)
                        {
                            break;
                        }
                        Assert.IsFalse(RunsBehindItself(_places.Goals[1]), $"round {round}, change {change}");
                        CheckApart(seats[0], seats[1], $"round {round}, change {change}, frame {i}, {seats[1].Way}");
                        CheckStep(ref last, seats[1], hz);
                    }
                }
            }
        }

        // It stands to the right. Then the only place left is on the other side, with the target's label and a panel between.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void WithBothWaysShutALabelFadesOver(int hz)
        {
            var labels = Labels();
            Move(labels, new Vector2(30, 60), 90);
            var last = (LabelSeat?)_places.Place(View(new[] { Panel(0, -60, 50, 50) }, null), labels, 4, 0)[1];
            var start = last.Value.Bead;
            var panels = new[] { Panel(60, 60, 40, 80), Panel(-30, 110, 140, 30) };
            var least = 1f;
            for (var i = 1; i <= hz; i++)
            {
                var seats = _places.Place(View(panels, null), labels, 4, (double)i / hz, frame: 1f / hz);
                CheckApart(seats[0], seats[1], $"frame {i}");
                CheckStep(ref last, seats[1], hz);
                least = Math.Min(least, seats[1].Opacity);
            }
            Assert.Zero(least);
            Assert.AreEqual(1, last.Value.Opacity);
            Assert.Greater(start.X, last.Value.Mark.X);
            Assert.Less(last.Value.Bead.X, last.Value.Mark.X);
            Assert.IsFalse(_places.Moving);
        }

        // It stands to the right. The label of the target shuts the short way to the left.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void WithTheShortWayShutALabelTurnsTheOtherWayRound(int hz)
        {
            var labels = Labels();
            Move(labels, new Vector2(30, 30), 90);
            var last = (LabelSeat?)_places.Place(View(new[] { Panel(60, 160, 90, 60) }, null), labels, 4, 0)[1];
            Assert.Greater(last.Value.Bead.X, last.Value.Mark.X);
            var panels = new[] { Panel(120, -10, 50, 150), Panel(-150, -40, 120, 70) };
            var turned = false;
            var below = false;
            for (var i = 1; i <= 2 * hz; i++)
            {
                var seats = _places.Place(View(panels, null), labels, 4, (double)i / hz, frame: 1f / hz);
                CheckApart(seats[0], seats[1], $"frame {i}");
                CheckStep(ref last, seats[1], hz);
                Assert.AreEqual(1, seats[1].Opacity);
                turned |= seats[1].Way == LabelWay.Long;
                below |= seats[1].Bead.Y > seats[1].Mark.Y + LabelCircle.Line;
            }
            Assert.IsTrue(turned);
            Assert.IsTrue(below);
            Assert.Less(last.Value.Bead.X, last.Value.Mark.X);
            Assert.IsFalse(_places.Moving);
        }

        // Without the rule it leans towards its point here, with a flat line under its clock.
        [Test]
        public void ALabelWithLittleRoomKeepsItsLineInSight()
        {
            var labels = Labels();
            Move(labels, new Vector2(-50, 60), 90);
            _places.Place(View(new[] { Panel(140, 130, 60, 150) }, null), labels, 4, 0);
            var seats = _places.Place(View(new[] { Panel(-90, 60, 60, 100), Panel(-130, 10, 150, 70) }, null), labels, 4, 0.1);
            Assert.AreEqual(2, seats.Length);
            Assert.IsFalse(RunsBehindItself(_places.Goals[1]));
        }

        private static LabelBox Panel(int x, int y, int width, int height) => new(Target + new Vector2(x, y), new Vector2(width, height));

        // From every side, in and out again.
        [Test]
        public void ThereIsOneClockWhereverTheMeetingPointComesFrom()
        {
            var labels = Labels();
            for (var side = 0; side < 24; side++)
            {
                _places.Reset();
                var changes = 0;
                var joined = false;
                for (var i = 0; i <= 240; i++)
                {
                    var far = Math.Abs(120 - i) / 2f;
                    Move(labels, LabelCircle.Ray(side * MathF.PI / 12) * far, 200);
                    var seats = _places.Place(View(), labels, 4, i / 60.0, frame: 1 / 60f);
                    Assert.AreEqual(1, Clocks(seats), $"From side {side}, {far} away");
                    changes += seats[0].IsClock == joined ? 0 : 1;
                    joined = seats[0].IsClock;
                }
                Assert.AreEqual(2, changes, "It joins once and leaves once");
            }
        }

        [Test]
        public void AMeetingPointThatTremblesAtTheCornersDoesNotMoveTheClockToAndFro()
        {
            var labels = Labels();
            var changes = 0;
            bool? joined = null;
            for (var i = 0; i < 120; i++)
            {
                Move(labels, new Vector2(0, Corners + LabelCircle.Gap + (i % 2 == 0 ? 1 : -1)), 200);
                var now = _places.Place(View(), labels, 4, i / 60.0, frame: 1 / 60f)[0].IsClock;
                changes += joined.HasValue && joined != now ? 1 : 0;
                joined = now;
            }
            Assert.LessOrEqual(changes, 1);
        }

        private static LabelBox[] Panels(Random random, LabelBox free)
        {
            var panels = new LabelBox[3];
            for (var i = 0; i < panels.Length; i++)
            {
                do
                {
                    var offset = new Vector2(random.Next(-150, 150), random.Next(-60, 200));
                    panels[i] = new LabelBox(Target + offset, new Vector2(random.Next(30, 120), random.Next(30, 120)));
                }
                while (panels[i].Overlaps(free, LabelCircle.Gap) || panels[i].Overlaps(new LabelBox(Target, new Vector2(4 * Corners))));
            }
            return panels;
        }

        // The target is beyond the edge, and the meeting point passes its arrow and comes back.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void AMeetingPointThatPassesTheArrowOfTheTargetKeepsItsClock(int hz)
        {
            const int seconds = 6;
            var sky = new LabelBox(new Vector2(418, 206), new Vector2(836, 412));
            var view = new LabelView(sky, sky.Center, Focal, 10, default, default, default);
            var labels = Labels();
            labels[0].Point = In(new Vector2(400, -40));
            var joined = false;
            var last = default(LabelSeat?);
            for (var i = 0; i <= seconds * hz; i++)
            {
                var share = 1 - Math.Abs(1 - 2f * i / (seconds * hz));
                labels[1].Point = labels[2].Point = In(Vector2.Lerp(new Vector2(400, 90), new Vector2(400, 4), share));
                labels[1].Number = 200;
                var seats = _places.Place(view, labels, 4, (double)i / hz, frame: 1f / hz);
                Assert.IsTrue(seats[0].Arrow);
                Assert.AreEqual(1, Clocks(seats), $"Clocks {(float)i / hz:F2} s into the trip");
                joined |= seats[0].IsClock;
                CheckStep(ref last, seats[0], hz);
            }
            Assert.IsTrue(joined);
            Assert.IsFalse(last.Value.IsClock, "It leaves the arrow again");

            Vector3 In(Vector2 screen) => new((screen - sky.Center) * (10 / Focal), 10);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void AFlameThatTakesTheLettersEndsAtTheirDot(int high)
        {
            var sign = high == 1 ? LabelSign.Ap : LabelSign.Pe;
            var at = new Vector2(250, 300);
            var labels = new[]
            {
                new LabelCandidate { Key = 2, Rank = 2, Sign = LabelSign.Flame, Point = At(at), Radius = 20, Number = 9, Outward = Vector2.UnitX },
                new LabelCandidate { Key = 3 + high, Rank = 3 + high, Sign = sign, Point = At(at + new Vector2(5, 6)), Radius = LabelSeat.DotEdge, Outward = Vector2.UnitX }
            };
            var seats = _places.Place(View(), labels, 4, 0);
            Assert.AreEqual(1, seats.Length);
            Assert.AreEqual((sign, LabelSign.Flame), (seats[0].First, seats[0].Second));
            var joined = seats[0].LineEnd(false, 1, out var dot);
            Assert.AreEqual(LabelSeat.DotEdge, Vector2.Distance(joined, at + new Vector2(5, 6)), Slack);
            Assert.Zero(dot, "The letters have a dot already");
            // In an open ring, or on the ship, the line ends at the edge.
            var open = seats[0];
            open.Stop = 20;
            Assert.AreEqual(open.Stop, Vector2.Distance(open.LineEnd(false, 1, out dot), at), Slack);
            Assert.Zero(dot);

            // When the letters go, the end glides back to the place of the flame.
            labels[1].Point = At(at + new Vector2(200, 0));
            var last = joined;
            var before = 0f;
            for (var i = 1; i <= 60; i++)
            {
                var seat = _places.Place(View(), labels, 4, i / 60.0, frame: 1 / 60f)[0];
                Assert.AreEqual(LabelSign.Flame, seat.First);
                var end = seat.LineEnd(false, 1, out dot);
                Assert.GreaterOrEqual(dot, before);
                Assert.Less(dot - before, 0.3f, $"Frame {i}");
                before = dot;
                Assert.Less(Vector2.Distance(last, end), 5, $"Frame {i}");
                last = end;
            }
            Assert.AreEqual(0, Vector2.Distance(last, at), Slack);
            Assert.AreEqual(1, before);
            Assert.IsFalse(_places.Moving);

            // The letters alone.
            var alone = _places.Place(View(), new[] { labels[1] }, 4, 2)[0];
            Assert.AreEqual(LabelSeat.DotEdge, Vector2.Distance(alone.LineEnd(false, 1, out dot), alone.Mark), Slack);
            Assert.Zero(dot);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ANumberThatKeepsItsSideStaysThereWhileItsSignTurns(bool keep)
        {
            var label = new[] { new LabelCandidate { Key = 2, Sign = LabelSign.Flame, Point = At(new Vector2(400, 300)), Radius = 20, Number = 68, KeepSide = keep } };
            var flips = 0;
            bool? left = null;
            for (var i = 0; i <= 180; i++)
            {
                // From above and a little to the right over to the left.
                label[0].Outward = 40 * LabelCircle.Ray(-1.3f - 1.2f * i / 180);
                var seat = _places.Place(View(), label, 4, i / 60.0, frame: 1 / 60f)[0];
                flips += left.HasValue && left != seat.Left ? 1 : 0;
                left = seat.Left;
            }
            Assert.AreEqual(keep ? 0 : 1, flips);
        }

        [Test]
        public void PeStaysOffARingThatAFlameHasLeft()
        {
            var sky = new LabelBox(new Vector2(400, 300), new Vector2(800, 600));
            var at = new Vector2(250, 300);
            var ring = new LabelBox(at + new Vector2(28, 0), new Vector2(2 * MeetingRing.Edge));
            // The ship covers every near place, so without the ring it would rest to the right, as it wishes.
            var ship = new LabelBox(at, new Vector2(200));
            var label = new[] { new LabelCandidate { Key = 3, Sign = LabelSign.Pe, Point = new Vector3((at - sky.Center) * (10 / Focal), 10), Radius = LabelSeat.DotEdge, Number = 260, Outward = 40 * Vector2.UnitX } };
            Assert.IsTrue(Seat(new[] { ship }).Box.Overlaps(ring));
            Assert.IsFalse(Seat(new[] { ship, ring }).Box.Overlaps(ring));

            LabelSeat Seat(LabelBox[] inWay)
            {
                _places.Reset();
                return _places.Place(new LabelView(sky, sky.Center, Focal, 10, default, inWay, default), label, 4, 0)[0];
            }
        }

        private static int Clocks(ReadOnlySpan<LabelSeat> seats)
        {
            var count = 0;
            foreach (var seat in seats)
            {
                count += seat.IsClock ? 1 : 0;
            }
            return count;
        }

        private static void CheckApart(LabelSeat target, LabelSeat clock, string when)
        {
            if (clock.Opacity > 0)
            {
                Assert.IsFalse(clock.Box.Overlaps(target.Box), $"One label covers the other, {when}");
                Assert.IsFalse(target.Box.Crosses(clock.Bead, clock.LeaderEnd(false), 0), $"The line crosses the target's label, {when}");
            }
        }

        // Whether the line passes under what stands beside the first sign.
        internal static bool RunsBehindItself(LabelSeat seat)
        {
            var head = LabelSeat.BeadWidth(seat.First) * seat.Scale;
            var width = seat.Box.Half.X * 2 - head;
            var side = seat.Left ? -1 : 1;
            var tail = new LabelBox(new Vector2(seat.Bead.X + side * (head + width) / 2, seat.Bead.Y), new Vector2(width, seat.Box.Half.Y * 2));
            return tail.Crosses(seat.Bead, seat.Mark, 0);
        }

        // Around its own point, and only while it can be seen.
        private static void CheckStep(ref LabelSeat? last, LabelSeat seat, int hz)
        {
            if (last is { } old && old.Opacity > 0 && seat.Opacity > 0)
            {
                Assert.LessOrEqual(Vector2.Distance(old.Bead - old.Mark, seat.Bead - seat.Mark), LabelCircle.Travel(1f / hz) + Slack);
            }
            last = seat;
        }

        private static LabelCandidate[] Labels()
        {
            return new[]
            {
                new LabelCandidate { Key = 0, Rank = 0, Sign = LabelSign.Magnet, Point = At(Target), Outward = new Vector2(40, -4), Radius = Corners, MayPoint = true },
                new LabelCandidate { Key = 1, Rank = 1, Sign = LabelSign.Timer, Radius = MeetingRing.Edge, Outward = Vector2.UnitX },
                new LabelCandidate { Key = 4, Rank = 4, Sign = LabelSign.Ap, Radius = 2, Outward = Vector2.UnitX }
            };
        }

        private static void Move(LabelCandidate[] labels, Vector2 fromTarget, int seconds)
        {
            labels[1].Point = labels[2].Point = At(Target + fromTarget);
            labels[1].Number = seconds;
        }

        private static Vector3 At(Vector2 screen) => new((screen - Sky.Center) * (10 / Focal), 10);

        private static LabelView View(LabelBox[] ship = null) => View(Array.Empty<LabelBox>(), ship);

        private static LabelView View(LabelBox[] panels, LabelBox[] ship) => new(Sky, Sky.Center, Focal, 10, panels, ship, default);
    }
}
