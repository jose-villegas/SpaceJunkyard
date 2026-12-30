using System;
using System.Numerics;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.Presentation.Labels;

namespace SpaceJunkyard.Tests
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
        public void ALabelTurnsTheOtherWayRoundOrFadesOver(int hz)
        {
            const int rounds = 300;
            const int most = 3;
            var random = new Random(5);
            var labels = Labels();
            var ways = new int[3];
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
                        ways[(int)seats[1].Way]++;
                        CheckApart(seats[0], seats[1], $"round {round}, change {change}, frame {i}, {seats[1].Way}");
                        CheckStep(ref last, seats[1], hz);
                    }
                }
            }
            Assert.Greater(ways[(int)LabelWay.Long], 0, "It never took the long way");
            Assert.Greater(ways[(int)LabelWay.Unseen], 0, "It never faded over");
        }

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
